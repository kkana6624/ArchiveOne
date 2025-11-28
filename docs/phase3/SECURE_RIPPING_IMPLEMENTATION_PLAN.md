# Phase 3 実装計画: セキュアリッピング機能

## 目標
Windows IOCTL APIを使用して、高精度なセキュアリッピング機能を実現する。

---

## Step 3.1: 音声データ読み取り機能

### 実装内容

#### 1. IOCTL_CDROM_READ_CDの実装
```csharp
// NativeMethods.cs に追加
internal const uint IOCTL_CDROM_READ_CD = 0x0002403E;

[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO
{
    public long DiskOffset;      // セクター位置（バイト単位）
    public uint SectorCount;     // 読み取るセクター数
    public byte TrackMode;       // 0x01 = CDDA (Audio)
}
```

#### 2. セクター読み取りメソッド
```csharp
// WindowsCdDriveAdapter.cs
public async Task<Result<byte[]>> ReadSectorsAsync(
    int startSector, 
    int sectorCount,
    CancellationToken ct = default)
{
    // 1セクター = 2352バイト（CD-DA）
    const int bytesPerSector = 2352;
    var buffer = new byte[sectorCount * bytesPerSector];
    
    var readInfo = new RAW_READ_INFO
    {
        DiskOffset = startSector * bytesPerSector,
        SectorCount = (uint)sectorCount,
        TrackMode = 0x01 // CDDA
    };
    
    // IOCTL呼び出し
    bool success = NativeMethods.DeviceIoControl(...);
    
    return success 
        ? Result<byte[]>.Success(buffer)
        : Result<byte[]>.Failure(new Error("READ_ERROR", "Sector read failed"));
}
```

**所要時間**: 2-3時間

---

## Step 3.2: C2エラー検知機能

### 技術的背景

#### C2エラーポインタとは
- CDドライブのハードウェアが検出したエラー情報
- 各セクターに対して296バイトのエラービットマップ
- ビット単位でエラー箇所を特定可能

#### 実装方法
```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO_WITH_C2
{
    public long DiskOffset;
    public uint SectorCount;
    public byte TrackMode;
    public byte C2ErrorFlag;     // 0x02 = C2有効化
}

public async Task<Result<SectorReadResult>> ReadSectorsWithC2Async(
    int startSector, 
    int sectorCount,
    CancellationToken ct = default)
{
    const int bytesPerSector = 2352;
    const int c2BytesPerSector = 296;
    
    var totalBytes = sectorCount * (bytesPerSector + c2BytesPerSector);
    var buffer = new byte[totalBytes];
    
    // C2フラグ付きで読み取り
    var readInfo = new RAW_READ_INFO_WITH_C2
    {
        DiskOffset = startSector * bytesPerSector,
        SectorCount = (uint)sectorCount,
        TrackMode = 0x01,
        C2ErrorFlag = 0x02  // C2有効化
    };
    
    // IOCTL呼び出し
    bool success = NativeMethods.DeviceIoControl(...);
    
    if (success)
    {
        // データとC2エラー情報を分離
        var audioData = buffer[..(sectorCount * bytesPerSector)];
        var c2Data = buffer[(sectorCount * bytesPerSector)..];
        
        return Result<SectorReadResult>.Success(new SectorReadResult
        {
            AudioData = audioData,
            C2Errors = ParseC2Errors(c2Data),
            HasErrors = c2Data.Any(b => b != 0)
        });
    }
    
    return Result<SectorReadResult>.Failure(...);
}

private static C2ErrorInfo[] ParseC2Errors(byte[] c2Data)
{
    var errors = new List<C2ErrorInfo>();
    
    for (int i = 0; i < c2Data.Length; i++)
    {
        if (c2Data[i] != 0)
        {
            // ビット単位でエラー箇所を特定
            for (int bit = 0; bit < 8; bit++)
            {
                if ((c2Data[i] & (1 << bit)) != 0)
                {
                    errors.Add(new C2ErrorInfo
                    {
                        ByteOffset = i,
                        BitPosition = bit
                    });
                }
            }
        }
    }
    
    return errors.ToArray();
}
```

**所要時間**: 4-5時間

---

## Step 3.3: セクター再読み込みロジック（Application層）

### SecureRipperServiceの実装
```csharp
// Application/Services/SecureRipperService.cs
public sealed class SecureRipperService
{
    private readonly ICdDrive _drive;
    private readonly ILogger _logger;
    
    // 設定
    private const int MaxRetries = 10;
    private const int RetryDelay = 100; // ms
    
    public async Task<Result<byte[]>> ReadTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress> progress,
        CancellationToken ct = default)
    {
        var startSector = track.StartFrame;
        var endSector = track.EndFrame;
        var totalSectors = endSector - startSector;
        
        var audioData = new List<byte>();
        
        for (int sector = startSector; sector < endSector; sector++)
        {
            var result = await ReadSectorWithRetryAsync(sector, ct);
            
            if (result.IsFailure)
            {
                return Result<byte[]>.Failure(result.Error!.Value);
            }
            
            audioData.AddRange(result.Value);
            
            // 進捗報告
            progress?.Report(new RippingProgress
            {
                CurrentSector = sector - startSector,
                TotalSectors = totalSectors,
                ErrorCount = 0 // TODO: エラーカウント
            });
        }
        
        return Result<byte[]>.Success(audioData.ToArray());
    }
    
    private async Task<Result<byte[]>> ReadSectorWithRetryAsync(
        int sector,
        CancellationToken ct)
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            var result = await _drive.ReadSectorsWithC2Async(sector, 1, ct);
            
            if (result.IsSuccess)
            {
                if (!result.Value.HasErrors)
                {
                    // エラーなし → 成功
                    return Result<byte[]>.Success(result.Value.AudioData);
                }
                
                // C2エラー検出 → リトライ
                _logger.Warning($"C2 error detected at sector {sector}, retry {attempt + 1}/{MaxRetries}");
                await Task.Delay(RetryDelay, ct);
                continue;
            }
            
            // ハードウェアエラー → リトライ
            await Task.Delay(RetryDelay, ct);
        }
        
        // 最大リトライ回数到達
        return Result<byte[]>.Failure(
            new Error("SECTOR_READ_FAILED", $"Failed to read sector {sector} after {MaxRetries} attempts")
        );
    }
}
```

**所要時間**: 3-4時間

---

## Step 3.4: AccurateRip照合機能

### 実装方法

#### 1. AccurateRip DBへのHTTPリクエスト
```csharp
// Infrastructure/Services/AccurateRipService.cs
public sealed class AccurateRipService : IAccurateRipService
{
    private readonly HttpClient _httpClient;
    private const string AccurateRipUrl = "http://www.accuraterip.com/accuraterip/";
    
    public async Task<Result<AccurateRipResult>> VerifyDiscAsync(
        Disc disc,
        byte[] audioData,
        CancellationToken ct = default)
    {
        // 1. DiscIDの計算
        var discId = CalculateDiscId(disc);
        
        // 2. AccurateRip DBからチェックサムをダウンロード
        var url = $"{AccurateRipUrl}{discId.Category}/{discId.Id1}-{discId.Id2}-{discId.Checksum}.bin";
        var response = await _httpClient.GetAsync(url, ct);
        
        if (!response.IsSuccessStatusCode)
        {
            return Result<AccurateRipResult>.Failure(
                new Error("ACCURATERIP_NOT_FOUND", "Disc not found in AccurateRip database")
            );
        }
        
        var dbData = await response.Content.ReadAsByteArrayAsync(ct);
        
        // 3. チェックサム照合
        var localChecksum = CalculateAccurateRipChecksum(audioData);
        var match = CompareWithDatabase(localChecksum, dbData);
        
        return Result<AccurateRipResult>.Success(new AccurateRipResult
        {
            IsAccurate = match,
            Confidence = match ? GetConfidenceLevel(dbData) : 0
        });
    }
    
    private AccurateRipDiscId CalculateDiscId(Disc disc)
    {
        // TOC情報からDiscIDを計算（AccurateRip仕様）
        // 実装詳細は省略
    }
    
    private uint CalculateAccurateRipChecksum(byte[] audioData)
    {
        // AccurateRip CRC計算
        // 実装詳細は省略
    }
}
```

**所要時間**: 3-4時間

---

## Step 3.5: ドライブオフセット補正

### 実装方法

#### 1. ドライブ識別
```csharp
// Infrastructure/Services/DriveOffsetService.cs
public sealed class DriveOffsetService
{
    private readonly Dictionary<string, int> _knownOffsets = new()
    {
        { "PIONEER DVD-RW DVR-112D", +48 },
        { "PLEXTOR DVDR PX-716A", +30 },
        // ... AccurateRip DBから取得した既知のオフセット
    };
    
    public async Task<int> GetDriveOffsetAsync(string driveModel)
    {
        // 1. ローカルDBから検索
        if (_knownOffsets.TryGetValue(driveModel, out var offset))
        {
            return offset;
        }
        
        // 2. AccurateRip DBからダウンロード
        var onlineOffset = await FetchOffsetFromAccurateRipAsync(driveModel);
        
        return onlineOffset ?? 0; // デフォルトは0
    }
}
```

#### 2. オフセット適用
```csharp
public byte[] ApplyOffset(byte[] audioData, int offsetSamples)
{
    // 1サンプル = 4バイト（16bit stereo）
    var offsetBytes = offsetSamples * 4;
    
    if (offsetBytes > 0)
    {
        // 正のオフセット: 先頭にゼロ埋め
        return new byte[offsetBytes].Concat(audioData).ToArray();
    }
    else if (offsetBytes < 0)
    {
        // 負のオフセット: 先頭を削除
        return audioData[Math.Abs(offsetBytes)..];
    }
    
    return audioData; // オフセット0
}
```

**所要時間**: 2-3時間

---

## 実装スケジュール

| Step | タスク | 所要時間 | Phase |
|------|--------|----------|-------|
| 3.1 | 音声データ読み取り | 2-3時間 | Phase 3 |
| 3.2 | C2エラー検知 | 4-5時間 | Phase 3 |
| 3.3 | セクター再読み込み | 3-4時間 | Phase 3 |
| 3.4 | AccurateRip照合 | 3-4時間 | Phase 3 |
| 3.5 | オフセット補正 | 2-3時間 | Phase 3 |
| **合計** | | **14-19時間** | |

---

## 技術的リスクと対策

### リスク1: C2対応ドライブの制約
**問題:** 全てのCDドライブがC2エラーポインタに対応していない

**対策:**
```csharp
public async Task<bool> SupportsC2Async()
{
    var result = await _drive.ReadSectorsWithC2Async(0, 1);
    return result.IsSuccess;
}

// C2非対応の場合は複数回読み取りで比較
public async Task<byte[]> ReadWithoutC2Async(int sector)
{
    var reads = new List<byte[]>();
    for (int i = 0; i < 3; i++)
    {
        var result = await _drive.ReadSectorsAsync(sector, 1);
        reads.Add(result.Value);
    }
    
    // 多数決で最も一致するデータを採用
    return SelectMostCommonData(reads);
}
```

### リスク2: Windows APIのバージョン依存
**問題:** 古いWindowsでIOCTLが動作しない可能性

**対策:**
- Windows 10 1809以降に限定（要件定義に明記済み）
- P/Invokeの戻り値で確実にエラーチェック

### リスク3: 実装工数の増加
**問題:** 自前実装のため工数が増加

**対策:**
- Phase 3を細かいステップに分割
- 各ステップでテスト駆動開発
- CUETools.NETのソースコードを参考にする（ライセンス確認必要）

---

## 完了基準

### Phase 3完了時点で以下を達成
- ? C2エラー検知が動作
- ? セクター再読み込みが動作
- ? AccurateRip照合が成功
- ? ドライブオフセット補正が適用
- ? 実機での動作確認完了
- ? EACとの比較テストでbit-perfect一致

---

## 代替案の検討

### Option A: CUETools.NETのソースコードを取り込む
**メリット:**
- 実装済みのコードを活用
- 実装工数削減

**デメリット:**
- ライセンスの確認が必要（GPL v2）
- コードが古く.NET 10対応が不透明

**判定:** ?? ライセンスが商用利用に制約がある場合は不可

### Option B: libcdio-sharpを自前ビルド
**メリット:**
- クロスプラットフォーム対応

**デメリット:**
- Windows専用なので不要
- 実装コストが高い

**判定:** ? 却下

---

## 結論

Windows IOCTL APIによるセキュアリッピングは**技術的に実現可能**です。

### 実現可能性: 85%

**根拠:**
1. ? 音声データ読み取り: 標準的なIOCTL
2. ? C2エラー検知: ドライブ依存だが主要ドライブは対応
3. ? AccurateRip照合: HTTP APIで実現可能
4. ? オフセット補正: 単純な配列操作

**懸念事項:**
- ?? C2非対応ドライブへのフォールバック実装が必要
- ?? Phase 3の実装工数が14-19時間（約2-3日）

**推奨判断:**
現在の技術選定（Windows IOCTL API）で**継続可能**。
Phase 3で詳細実装を行い、実機テストで検証する。
