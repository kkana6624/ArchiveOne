# Phase 3 実装計画: セキュアリッピング機能（詳細版）

## 目標
Windows IOCTL APIを使用して、EAC（Exact Audio Copy）相当の高精度なセキュアリッピング機能を実現する。

---

## Phase 3の概要

### ?? 達成目標
1. **音声データの正確な読み取り**: Bit-perfect品質
2. **C2エラー検知**: ハードウェアレベルのエラー検出
3. **自動リトライ**: エラー箇所の再読み込み
4. **AccurateRip照合**: 世界標準との一致確認
5. **ドライブオフセット補正**: ドライブ固有のズレ補正

### ?? 実装スコープ
| 機能 | 優先度 | 複雑度 | 見積時間 |
|------|--------|--------|----------|
| 音声データ読み取り | Must | 中 | 3h |
| C2エラー検知 | Must | 高 | 5h |
| セクター再読み込み | Must | 中 | 4h |
| AccurateRip照合 | Should | 中 | 4h |
| オフセット補正 | Should | 低 | 2h |
| **合計** | | | **18h** |

---

## ステップ分割戦略

### 原則
1. **TDD（テスト駆動開発）**: 各ステップでテストを先に作成
2. **段階的実装**: 単純→複雑の順で実装
3. **実機検証**: 各ステップで動作確認
4. **後方互換性**: Phase 2の機能を壊さない

### 依存関係
```
Step 3.1 (音声読み取り)
    ↓
Step 3.2 (C2検知) ← Step 3.3 (リトライ)の前提
    ↓
Step 3.3 (リトライ) ← Application層の統合
    ↓
Step 3.4 (AccurateRip) ← 独立して実装可能
    ↓
Step 3.5 (オフセット) ← 独立して実装可能
```

---

## Step 3.1: 音声データ読み取り機能（基礎）

### ?? 目標
`IOCTL_CDROM_READ_CD`を使用して、CD-DAの生の音声データを読み取る。

### ?? タスク

#### Task 3.1.1: RAW_READ_INFO構造体の定義
**所要時間**: 30分

**実装内容:**
```csharp
// CdromTocStructures.cs に追加
[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO
{
    public long DiskOffset;      // セクター位置（バイト単位）
    public uint SectorCount;     // 読み取るセクター数
    public byte TrackMode;       // 0x01 = CDDA (Audio)
}
```

**テスト:**
- 構造体サイズの確認
- フィールドオフセットの確認

#### Task 3.1.2: IOCTL_CDROM_READ_CDの定義
**所要時間**: 15分

**実装内容:**
```csharp
// NativeMethods.cs に追加
internal const uint IOCTL_CDROM_READ_CD = 0x0002403E;
```

#### Task 3.1.3: ReadSectorsAsyncの実装
**所要時間**: 2時間

**実装内容:**
```csharp
// WindowsCdDriveAdapter.cs に追加
public async Task<Result<byte[]>> ReadSectorsAsync(
    int startSector, 
    int sectorCount,
    CancellationToken ct = default)
{
    // 1セクター = 2352バイト（CD-DA）
    const int bytesPerSector = 2352;
    var buffer = new byte[sectorCount * bytesPerSector];
    
    return await Task.Run(() =>
    {
        try
        {
            using var handle = OpenDrive();
            if (handle.IsInvalid)
            {
                return Result<byte[]>.Failure(
                    new Error(ErrorCodes.DriveNotReady, $"Cannot open drive {DriveLetter}")
                );
            }
            
            // RAW read の設定
            var readInfo = new RAW_READ_INFO
            {
                DiskOffset = startSector * 2048, // データセクターサイズ
                SectorCount = (uint)sectorCount,
                TrackMode = 0x01 // CDDA
            };
            
            IntPtr readInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<RAW_READ_INFO>());
            try
            {
                Marshal.StructureToPtr(readInfo, readInfoPtr, false);
                
                bool success = NativeMethods.DeviceIoControl(
                    handle.DangerousGetHandle(),
                    NativeMethods.IOCTL_CDROM_READ_CD,
                    readInfoPtr,
                    (uint)Marshal.SizeOf<RAW_READ_INFO>(),
                    buffer,
                    (uint)buffer.Length,
                    out uint bytesReturned,
                    IntPtr.Zero
                );
                
                if (!success || bytesReturned == 0)
                {
                    int error = Marshal.GetLastWin32Error();
                    return Result<byte[]>.Failure(
                        new Error(ErrorCodes.ReadError, $"Failed to read sectors (Win32: {error})")
                    );
                }
                
                return Result<byte[]>.Success(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(readInfoPtr);
            }
        }
        catch (Exception ex)
        {
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.ReadError, $"Error reading sectors: {ex.Message}")
            );
        }
    }, ct);
}
```

#### Task 3.1.4: 単体テストの作成
**所要時間**: 30分

**テスト内容:**
```csharp
// ReadSectorsTests.cs
[Fact(Skip = "Manual test - requires CD")]
public async Task ReadSectorsAsync_ShouldReadAudioData()
{
    // Arrange
    using var adapter = new WindowsCdDriveAdapter("E:");
    
    // Act - Read first sector of first track
    var result = await adapter.ReadSectorsAsync(150, 1);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    result.Value.Length.Should().Be(2352); // 1 sector
    result.Value.Should().NotBeEmpty();
}
```

### ? 完了条件
- [ ] RAW_READ_INFO構造体が定義されている
- [ ] IOCTL_CDROM_READ_CDが定義されている
- [ ] ReadSectorsAsyncが実装されている
- [ ] 単体テストが作成されている
- [ ] 実機で1セクター読み取りが成功する

---

## Step 3.2: C2エラー検知機能

### ?? 目標
C2エラーポインタを使用して、ハードウェアレベルのエラー検出を実現する。

### ?? タスク

#### Task 3.2.1: C2関連構造体の定義
**所要時間**: 30分

**実装内容:**
```csharp
// SectorReadResult.cs (新規)
namespace ArchiveOne.Domain.Entities;

public readonly record struct SectorReadResult
{
    public required byte[] AudioData { get; init; }
    public required C2ErrorInfo[] C2Errors { get; init; }
    public required bool HasErrors { get; init; }
}

public readonly record struct C2ErrorInfo
{
    public required int ByteOffset { get; init; }
    public required int BitPosition { get; init; }
}
```

#### Task 3.2.2: RAW_READ_INFO_WITH_C2構造体
**所要時間**: 15分

**実装内容:**
```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO_WITH_C2
{
    public long DiskOffset;
    public uint SectorCount;
    public byte TrackMode;
    public byte C2ErrorFlag;     // 0x02 = C2有効化
}
```

#### Task 3.2.3: ReadSectorsWithC2Asyncの実装
**所要時間**: 3時間

**実装内容:**
```csharp
public async Task<Result<SectorReadResult>> ReadSectorsWithC2Async(
    int startSector, 
    int sectorCount,
    CancellationToken ct = default)
{
    const int bytesPerSector = 2352;
    const int c2BytesPerSector = 296; // C2エラービットマップ
    
    var totalBytes = sectorCount * (bytesPerSector + c2BytesPerSector);
    var buffer = new byte[totalBytes];
    
    return await Task.Run(() =>
    {
        try
        {
            using var handle = OpenDrive();
            if (handle.IsInvalid)
            {
                return Result<SectorReadResult>.Failure(
                    new Error(ErrorCodes.DriveNotReady, $"Cannot open drive {DriveLetter}")
                );
            }
            
            var readInfo = new RAW_READ_INFO_WITH_C2
            {
                DiskOffset = startSector * 2048,
                SectorCount = (uint)sectorCount,
                TrackMode = 0x01,
                C2ErrorFlag = 0x02  // C2有効化
            };
            
            IntPtr readInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<RAW_READ_INFO_WITH_C2>());
            try
            {
                Marshal.StructureToPtr(readInfo, readInfoPtr, false);
                
                bool success = NativeMethods.DeviceIoControl(
                    handle.DangerousGetHandle(),
                    NativeMethods.IOCTL_CDROM_READ_CD,
                    readInfoPtr,
                    (uint)Marshal.SizeOf<RAW_READ_INFO_WITH_C2>(),
                    buffer,
                    (uint)buffer.Length,
                    out uint bytesReturned,
                    IntPtr.Zero
                );
                
                if (!success)
                {
                    // C2非対応の可能性
                    int error = Marshal.GetLastWin32Error();
                    return Result<SectorReadResult>.Failure(
                        new Error(ErrorCodes.ReadError, $"C2 read failed (Win32: {error}). Drive may not support C2.")
                    );
                }
                
                // データとC2エラー情報を分離
                var audioData = buffer[..(sectorCount * bytesPerSector)];
                var c2Data = buffer[(sectorCount * bytesPerSector)..];
                
                var c2Errors = ParseC2Errors(c2Data);
                
                var result = new SectorReadResult
                {
                    AudioData = audioData,
                    C2Errors = c2Errors,
                    HasErrors = c2Errors.Length > 0
                };
                
                return Result<SectorReadResult>.Success(result);
            }
            finally
            {
                Marshal.FreeHGlobal(readInfoPtr);
            }
        }
        catch (Exception ex)
        {
            return Result<SectorReadResult>.Failure(
                new Error(ErrorCodes.ReadError, $"Error reading with C2: {ex.Message}")
            );
        }
    }, ct);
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

#### Task 3.2.4: C2サポート検出の実装
**所要時間**: 1時間

**実装内容:**
```csharp
public async Task<bool> SupportsC2Async(CancellationToken ct = default)
{
    // テスト読み取りでC2対応を確認
    var result = await ReadSectorsWithC2Async(0, 1, ct);
    return result.IsSuccess;
}
```

#### Task 3.2.5: テストの作成
**所要時間**: 30分

**テスト内容:**
```csharp
[Fact(Skip = "Manual test - requires C2-capable drive")]
public async Task ReadSectorsWithC2Async_ShouldDetectErrors()
{
    // Arrange
    using var adapter = new WindowsCdDriveAdapter("E:");
    
    // Act
    var result = await adapter.ReadSectorsWithC2Async(150, 1);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    result.Value.AudioData.Length.Should().Be(2352);
    // C2Errorsの存在確認（ディスクの状態依存）
}

[Fact(Skip = "Manual test")]
public async Task SupportsC2Async_ShouldDetectCapability()
{
    // Arrange
    using var adapter = new WindowsCdDriveAdapter("E:");
    
    // Act
    var supportsC2 = await adapter.SupportsC2Async();
    
    // Assert
    _output.WriteLine($"Drive supports C2: {supportsC2}");
}
```

### ? 完了条件
- [ ] SectorReadResult型が定義されている
- [ ] C2ErrorInfo型が定義されている
- [ ] ReadSectorsWithC2Asyncが実装されている
- [ ] ParseC2Errorsが正常動作する
- [ ] SupportsC2Asyncが実装されている
- [ ] 実機でC2対応を確認できる

---

## Step 3.3: セクター再読み込みロジック（Application層）

### ?? 目標
C2エラー検知と組み合わせて、エラーセクターを自動的に再読み込みする。

### ?? タスク

#### Task 3.3.1: SecureRipperServiceの設計
**所要時間**: 30分

**インターフェース定義:**
```csharp
// ISecureRipperService.cs
namespace ArchiveOne.Application.Interfaces;

public interface ISecureRipperService
{
    Task<Result<byte[]>> ReadTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken ct = default
    );
}

public readonly record struct RippingProgress
{
    public required int CurrentSector { get; init; }
    public required int TotalSectors { get; init; }
    public required int ErrorCount { get; init; }
    public required int RetryCount { get; init; }
}
```

#### Task 3.3.2: SecureRipperServiceの実装
**所要時間**: 2.5時間

**実装内容:**
```csharp
// SecureRipperService.cs
namespace ArchiveOne.Application.Services;

public sealed class SecureRipperService : ISecureRipperService
{
    private readonly ICdDrive _drive;
    private readonly ILogger<SecureRipperService> _logger;
    
    private const int MaxRetries = 10;
    private const int RetryDelay = 100; // ms
    private const int BulkSectorCount = 128; // 一括読み取りセクター数
    
    public SecureRipperService(ICdDrive drive, ILogger<SecureRipperService> logger)
    {
        _drive = drive;
        _logger = logger;
    }
    
    public async Task<Result<byte[]>> ReadTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken ct = default)
    {
        var startSector = track.StartFrame;
        var endSector = track.EndFrame;
        var totalSectors = endSector - startSector;
        
        var audioData = new List<byte>();
        int errorCount = 0;
        int retryCount = 0;
        
        // C2サポート確認
        bool supportsC2 = await _drive.SupportsC2Async(ct);
        _logger.LogInformation($"Drive supports C2: {supportsC2}");
        
        for (int sector = startSector; sector < endSector; sector += BulkSectorCount)
        {
            ct.ThrowIfCancellationRequested();
            
            int remainingSectors = Math.Min(BulkSectorCount, endSector - sector);
            
            Result<byte[]> result;
            
            if (supportsC2)
            {
                // C2対応: エラー検知付き読み取り
                result = await ReadWithC2AndRetryAsync(sector, remainingSectors, ct);
            }
            else
            {
                // C2非対応: 多数決方式
                result = await ReadWithMultipleAttemptsAsync(sector, remainingSectors, ct);
            }
            
            if (result.IsFailure)
            {
                return Result<byte[]>.Failure(result.Error!.Value);
            }
            
            audioData.AddRange(result.Value);
            
            // 進捗報告
            progress?.Report(new RippingProgress
            {
                CurrentSector = sector - startSector + remainingSectors,
                TotalSectors = totalSectors,
                ErrorCount = errorCount,
                RetryCount = retryCount
            });
        }
        
        return Result<byte[]>.Success(audioData.ToArray());
    }
    
    private async Task<Result<byte[]>> ReadWithC2AndRetryAsync(
        int sector,
        int count,
        CancellationToken ct)
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            var result = await _drive.ReadSectorsWithC2Async(sector, count, ct);
            
            if (result.IsSuccess && !result.Value.HasErrors)
            {
                // エラーなし → 成功
                return Result<byte[]>.Success(result.Value.AudioData);
            }
            
            if (result.IsFailure)
            {
                _logger.LogWarning($"Read failed at sector {sector}, attempt {attempt + 1}");
            }
            else
            {
                _logger.LogWarning($"C2 errors at sector {sector}, retry {attempt + 1}/{MaxRetries}");
            }
            
            await Task.Delay(RetryDelay, ct);
        }
        
        return Result<byte[]>.Failure(
            new Error(ErrorCodes.ReadError, $"Failed to read sector {sector} after {MaxRetries} attempts")
        );
    }
    
    private async Task<Result<byte[]>> ReadWithMultipleAttemptsAsync(
        int sector,
        int count,
        CancellationToken ct)
    {
        const int attempts = 3;
        var reads = new List<byte[]>();
        
        for (int i = 0; i < attempts; i++)
        {
            var result = await _drive.ReadSectorsAsync(sector, count, ct);
            if (result.IsSuccess)
            {
                reads.Add(result.Value);
            }
        }
        
        if (reads.Count == 0)
        {
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.ReadError, $"All read attempts failed at sector {sector}")
            );
        }
        
        // 多数決で最も一致するデータを採用
        var bestMatch = SelectMostCommonData(reads);
        return Result<byte[]>.Success(bestMatch);
    }
    
    private byte[] SelectMostCommonData(List<byte[]> reads)
    {
        // 簡易実装: 最初のデータを返す
        // TODO: バイト単位での多数決実装
        return reads[0];
    }
}
```

#### Task 3.3.3: テストの作成
**所要時間**: 1時間

**テスト内容:**
```csharp
[Fact]
public async Task ReadTrackSecurelyAsync_ShouldUseC2WhenSupported()
{
    // Arrange
    var mockDrive = Substitute.For<ICdDrive>();
    mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(true);
    mockDrive.ReadSectorsWithC2Async(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
        .Returns(Result<SectorReadResult>.Success(new SectorReadResult
        {
            AudioData = new byte[2352],
            C2Errors = Array.Empty<C2ErrorInfo>(),
            HasErrors = false
        }));
    
    var logger = Substitute.For<ILogger<SecureRipperService>>();
    var service = new SecureRipperService(mockDrive, logger);
    var track = new Track(1, 150, 150 + 128, TrackType.Audio);
    
    // Act
    var result = await service.ReadTrackSecurelyAsync(track);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    await mockDrive.Received().SupportsC2Async(Arg.Any<CancellationToken>());
}
```

### ? 完了条件
- [ ] ISecureRipperServiceが定義されている
- [ ] SecureRipperServiceが実装されている
- [ ] C2対応/非対応の分岐が動作する
- [ ] リトライロジックが動作する
- [ ] 進捗報告が実装されている
- [ ] 単体テストが作成されている

---

## Step 3.4: AccurateRip照合機能

### ?? 目標
読み取った音声データをAccurateRip DBと照合し、正確性を検証する。

### ?? タスク

#### Task 3.4.1: AccurateRip関連型の定義
**所要時間**: 30分

**実装内容:**
```csharp
// AccurateRipResult.cs
namespace ArchiveOne.Domain.Entities;

public readonly record struct AccurateRipResult
{
    public required bool IsAccurate { get; init; }
    public required int Confidence { get; init; }
    public required uint LocalChecksum { get; init; }
    public required uint[] DatabaseChecksums { get; init; }
}

// AccurateRipDiscId.cs
public readonly record struct AccurateRipDiscId
{
    public required string Category { get; init; }
    public required string Id1 { get; init; }
    public required string Id2 { get; init; }
    public required string Checksum { get; init; }
}
```

#### Task 3.4.2: IAccurateRipServiceの定義
**所要時間**: 15分

**実装内容:**
```csharp
// IAccurateRipService.cs
namespace ArchiveOne.Application.Interfaces;

public interface IAccurateRipService
{
    Task<Result<AccurateRipResult>> VerifyDiscAsync(
        Disc disc,
        byte[] audioData,
        CancellationToken ct = default
    );
}
```

#### Task 3.4.3: AccurateRipServiceの実装
**所要時間**: 3時間

**実装内容:**
```csharp
// AccurateRipService.cs
namespace ArchiveOne.Infrastructure.Services;

public sealed class AccurateRipService : IAccurateRipService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<AccurateRipService> _logger;
    private const string AccurateRipUrl = "http://www.accuraterip.com/accuraterip/";
    
    public AccurateRipService(HttpClient httpClient, ILogger<AccurateRipService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }
    
    public async Task<Result<AccurateRipResult>> VerifyDiscAsync(
        Disc disc,
        byte[] audioData,
        CancellationToken ct = default)
    {
        // 1. DiscIDの計算
        var discId = CalculateDiscId(disc);
        _logger.LogInformation($"Calculated DiscID: {discId.Id1}-{discId.Id2}-{discId.Checksum}");
        
        // 2. AccurateRip DBからチェックサムをダウンロード
        var url = $"{AccurateRipUrl}{discId.Category}/{discId.Id1}-{discId.Id2}-{discId.Checksum}.bin";
        
        HttpResponseMessage response;
        try
        {
            response = await _httpClient.GetAsync(url, ct);
        }
        catch (Exception ex)
        {
            return Result<AccurateRipResult>.Failure(
                new Error(ErrorCodes.UnknownError, $"AccurateRip connection failed: {ex.Message}")
            );
        }
        
        if (!response.IsSuccessStatusCode)
        {
            return Result<AccurateRipResult>.Failure(
                new Error("ACCURATERIP_NOT_FOUND", "Disc not found in AccurateRip database")
            );
        }
        
        var dbData = await response.Content.ReadAsByteArrayAsync(ct);
        
        // 3. ローカルチェックサムの計算
        var localChecksum = CalculateAccurateRipChecksum(audioData);
        
        // 4. データベースとの照合
        var (isAccurate, confidence, dbChecksums) = CompareWithDatabase(localChecksum, dbData);
        
        return Result<AccurateRipResult>.Success(new AccurateRipResult
        {
            IsAccurate = isAccurate,
            Confidence = confidence,
            LocalChecksum = localChecksum,
            DatabaseChecksums = dbChecksums
        });
    }
    
    private AccurateRipDiscId CalculateDiscId(Disc disc)
    {
        // AccurateRip DiscID計算アルゴリズム
        // TOC情報から一意のIDを生成
        int trackCount = disc.Tracks.Count;
        int leadOutFrame = disc.Tracks.Last().EndFrame;
        
        uint id1 = 0;
        uint id2 = 0;
        
        for (int i = 0; i < trackCount; i++)
        {
            var track = disc.Tracks[i];
            id1 += (uint)(track.StartFrame + 150); // LBA offset
        }
        
        id2 = (uint)((leadOutFrame + 150) << 8 | trackCount);
        
        uint checksum = id1 + id2;
        
        return new AccurateRipDiscId
        {
            Category = ((checksum >> 24) & 0xFF).ToString("x2"),
            Id1 = id1.ToString("x8"),
            Id2 = id2.ToString("x8"),
            Checksum = checksum.ToString("x8")
        };
    }
    
    private uint CalculateAccurateRipChecksum(byte[] audioData)
    {
        // AccurateRip CRC計算
        // 仕様: http://www.accuraterip.com/3rdparty-access.htm
        uint crc = 0;
        
        for (int i = 0; i < audioData.Length; i += 4)
        {
            if (i + 3 < audioData.Length)
            {
                uint sample = BitConverter.ToUInt32(audioData, i);
                crc += sample * (uint)(i / 4 + 1);
            }
        }
        
        return crc;
    }
    
    private (bool isAccurate, int confidence, uint[] checksums) CompareWithDatabase(
        uint localChecksum,
        byte[] dbData)
    {
        // データベースのチェックサムリストと照合
        var checksums = new List<uint>();
        int matches = 0;
        
        // バイナリデータをパース
        for (int i = 0; i < dbData.Length; i += 4)
        {
            if (i + 3 < dbData.Length)
            {
                uint dbChecksum = BitConverter.ToUInt32(dbData, i);
                checksums.Add(dbChecksum);
                
                if (dbChecksum == localChecksum)
                {
                    matches++;
                }
            }
        }
        
        bool isAccurate = matches > 0;
        int confidence = matches;
        
        return (isAccurate, confidence, checksums.ToArray());
    }
}
```

#### Task 3.4.4: テストの作成
**所要時間**: 30分

**テスト内容:**
```csharp
[Fact]
public void CalculateDiscId_ShouldGenerateConsistentId()
{
    // Arrange
    var tracks = new List<Track>
    {
        new Track(1, 150, 22162, TrackType.Audio),
        new Track(2, 22162, 54196, TrackType.Audio)
    };
    var disc = Disc.Create(tracks).Value;
    
    var service = new AccurateRipService(null!, null!);
    
    // Act - Use reflection to call private method
    var method = typeof(AccurateRipService).GetMethod("CalculateDiscId", 
        BindingFlags.NonPublic | BindingFlags.Instance);
    var discId = (AccurateRipDiscId)method!.Invoke(service, new object[] { disc })!;
    
    // Assert
    discId.Id1.Should().NotBeNullOrEmpty();
    discId.Id2.Should().NotBeNullOrEmpty();
    discId.Checksum.Should().NotBeNullOrEmpty();
}
```

### ? 完了条件
- [ ] AccurateRip関連型が定義されている
- [ ] IAccurateRipServiceが定義されている
- [ ] AccurateRipServiceが実装されている
- [ ] DiscID計算が実装されている
- [ ] チェックサム計算が実装されている
- [ ] HTTP通信が実装されている
- [ ] 単体テストが作成されている

---

## Step 3.5: ドライブオフセット補正

### ?? 目標
ドライブ固有の読み取りオフセットを検出し、補正する。

### ?? タスク

#### Task 3.5.1: IDriveOffsetServiceの定義
**所要時間**: 15分

**実装内容:**
```csharp
// IDriveOffsetService.cs
namespace ArchiveOne.Application.Interfaces;

public interface IDriveOffsetService
{
    Task<int> GetDriveOffsetAsync(string driveModel, CancellationToken ct = default);
    byte[] ApplyOffset(byte[] audioData, int offsetSamples);
}
```

#### Task 3.5.2: DriveOffsetServiceの実装
**所要時間**: 1.5時間

**実装内容:**
```csharp
// DriveOffsetService.cs
namespace ArchiveOne.Infrastructure.Services;

public sealed class DriveOffsetService : IDriveOffsetService
{
    private readonly Dictionary<string, int> _knownOffsets = new()
    {
        // AccurateRipから取得した既知のオフセット
        { "PIONEER DVD-RW DVR-112D", +48 },
        { "PLEXTOR DVDR PX-716A", +30 },
        { "ASUS DRW-24D5MT", +6 },
        { "LITE-ON DVDRW LH-20A1S", +6 },
        { "SONY CD-RW CRX320E", +0 },
        // ... 主要ドライブのオフセット
    };
    
    private readonly HttpClient _httpClient;
    private readonly ILogger<DriveOffsetService> _logger;
    
    public DriveOffsetService(HttpClient httpClient, ILogger<DriveOffsetService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }
    
    public async Task<int> GetDriveOffsetAsync(string driveModel, CancellationToken ct = default)
    {
        // 1. ローカルDBから検索
        if (_knownOffsets.TryGetValue(driveModel, out var offset))
        {
            _logger.LogInformation($"Found offset for {driveModel}: {offset}");
            return offset;
        }
        
        // 2. AccurateRip DBからダウンロード（将来実装）
        _logger.LogWarning($"Unknown drive model: {driveModel}. Using offset 0.");
        return 0;
    }
    
    public byte[] ApplyOffset(byte[] audioData, int offsetSamples)
    {
        // 1サンプル = 4バイト（16bit stereo）
        var offsetBytes = offsetSamples * 4;
        
        if (offsetBytes == 0)
        {
            return audioData;
        }
        
        if (offsetBytes > 0)
        {
            // 正のオフセット: 先頭にゼロ埋め
            var result = new byte[audioData.Length + offsetBytes];
            Array.Fill<byte>(result, 0, 0, offsetBytes);
            Array.Copy(audioData, 0, result, offsetBytes, audioData.Length);
            return result;
        }
        else
        {
            // 負のオフセット: 先頭を削除
            var absOffset = Math.Abs(offsetBytes);
            if (absOffset >= audioData.Length)
            {
                return Array.Empty<byte>();
            }
            
            var result = new byte[audioData.Length - absOffset];
            Array.Copy(audioData, absOffset, result, 0, result.Length);
            return result;
        }
    }
}
```

#### Task 3.5.3: テストの作成
**所要時間**: 30分

**テスト内容:**
```csharp
[Fact]
public void ApplyOffset_ShouldAddPaddingForPositiveOffset()
{
    // Arrange
    var service = new DriveOffsetService(null!, null!);
    var audioData = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }; // 2 samples
    
    // Act - Apply +1 sample offset
    var result = service.ApplyOffset(audioData, 1);
    
    // Assert
    result.Length.Should().Be(12); // 8 + 4
    result[0..4].Should().AllBe(0); // Padding
    result[4..].Should().Equal(audioData);
}

[Fact]
public void ApplyOffset_ShouldRemoveBytesForNegativeOffset()
{
    // Arrange
    var service = new DriveOffsetService(null!, null!);
    var audioData = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }; // 2 samples
    
    // Act - Apply -1 sample offset
    var result = service.ApplyOffset(audioData, -1);
    
    // Assert
    result.Length.Should().Be(4); // 8 - 4
    result.Should().Equal(new byte[] { 5, 6, 7, 8 });
}
```

### ? 完了条件
- [ ] IDriveOffsetServiceが定義されている
- [ ] DriveOffsetServiceが実装されている
- [ ] 既知のオフセットDBが組み込まれている
- [ ] ApplyOffsetが正常動作する
- [ ] 単体テストが作成されている

---

## Phase 3完了基準

### Must（必須）
- [ ] Step 3.1: 音声データ読み取りが実機で動作
- [ ] Step 3.2: C2エラー検知が実装されている
- [ ] Step 3.3: セクター再読み込みが実装されている
- [ ] 全単体テストが成功
- [ ] 実機でトラック全体を読み取り可能

### Should（推奨）
- [ ] Step 3.4: AccurateRip照合が実装されている
- [ ] Step 3.5: オフセット補正が実装されている
- [ ] C2非対応ドライブでのフォールバック動作確認
- [ ] EACとの比較テストでbit-perfect一致

### Nice to Have（オプション）
- [ ] 進捗報告UIへの統合
- [ ] キャッシュ機能（再読み込み回避）
- [ ] 複数ドライブの同時使用

---

## 実装スケジュール

| Step | タスク | 所要時間 | 累計 |
|------|--------|----------|------|
| 3.1 | 音声データ読み取り | 3h | 3h |
| 3.2 | C2エラー検知 | 5h | 8h |
| 3.3 | セクター再読み込み | 4h | 12h |
| 3.4 | AccurateRip照合 | 4h | 16h |
| 3.5 | オフセット補正 | 2h | 18h |
| **合計** | | **18h** | |

**実作業日数**: 2-3日（8時間/日換算）

---

## リスク管理

### リスク1: C2非対応ドライブ
**影響**: C2エラー検知が使えない

**対策**:
- 多数決方式のフォールバック実装
- ドライブの事前チェック機能

### リスク2: AccurateRip DBの接続失敗
**影響**: 正確性の検証ができない

**対策**:
- オフライン動作モード
- ローカルキャッシュ

### リスク3: 実装工数の超過
**影響**: Phase 3が予定通り完了しない

**対策**:
- Step 3.4, 3.5を後回しにする選択肢
- 最小限の実装でPhase 4へ移行

---

## 次のアクション

### 即座に開始可能
1. ? **Step 3.1から実装開始**
2. ? TDDでテストを先に作成
3. ? 実機での動作確認を各ステップで実施

### 準備状況
- ? Phase 2の基盤完成
- ? P/Invoke実装の信頼性保証
- ? TOC読み取り動作確認済み
- ? 実機テスト環境整備済み

---

**Phase 3実装計画: 承認待ち**

この計画でPhase 3の実装を開始しますか？
