# Phase 4 実装計画（改訂版）

## ?? 作成日
2025年1月

## ?? Phase 4の目標
「読み取り」と「書き出し」を分離し、並列処理を実現する。
**WAVエンコーダーでパイプライン基盤を確立する。**

---

## ?? 実装スコープの明確化

### Phase 4で実装するもの ?
1. **パイプライン基盤** (System.Threading.Channels)
2. **WAVエンコーダー** (標準ライブラリのみ)
3. **進捗報告の統合**
4. **単体・統合テスト**

### Phase 4で実装しないもの ?
1. **FLAC/MP3/AACエンコーダー** → Phase 7で実装
2. **マルチコーデック同時エンコード** → Phase 7で実装
3. **エンコード設定プロファイル** → Phase 7で実装

**理由:**
- Phase 4の目標は「パイプライン設計の確立」
- WAVで設計を検証し、他コーデックは後から追加
- MVP(Phase 5)達成を優先

---

## ?? Phase 4 ステップ詳細

### ? **Step 4.1: パイプライン基盤の設計** (完了)

**実装内容:**
- AudioFormat型
- EncodingProgress型
- PipelineStage列挙型
- PipelineProgress型
- IEncoderインターフェース
- IRippingPipelineインターフェース
- 非ジェネリックResult型

**テスト:** 21テスト成功

---

### ? **Step 4.2: System.Threading.Channels統合**

**目標:** Producer-Consumerパターンでリッピングとエンコードを分離

#### 実装ファイル

```
ArchiveOne.Application/Services/
└── RippingPipeline.cs
```

#### 実装内容

```csharp
// ArchiveOne.Application/Services/RippingPipeline.cs
public sealed class RippingPipeline : IRippingPipeline
{
    private readonly ISecureRipperService _ripper;
    private readonly ILogger<RippingPipeline> _logger;

    public async Task<Result> RipAndEncodeTrackAsync(
        Track track,
        IReadOnlyDictionary<IEncoder, string> outputPaths,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // 1. Channel作成（バッファ容量: 10チャンク）
        var channel = Channel.CreateBounded<ReadOnlyMemory<byte>>(
            new BoundedChannelOptions(10)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false, // 複数エンコーダー
                SingleWriter = true   // 1つのリッパー
            }
        );

        // 2. エンコーダーストリーム開始
        var encoderStreams = await StartEncodersAsync(...);

        // 3. Producer: リッピングタスク
        var producerTask = ProduceAsync(track, channel.Writer, ...);

        // 4. Consumer: エンコードタスク（複数並列）
        var consumerTasks = encoderStreams.Select(stream =>
            ConsumeAsync(stream, channel.Reader, ...)
        ).ToArray();

        // 5. 全タスク完了待機
        await Task.WhenAll(producerTask);
        await Task.WhenAll(consumerTasks);

        // 6. エンコーダーストリーム完了
        await CompleteEncodersAsync(encoderStreams);
    }

    private async Task ProduceAsync(
        Track track,
        ChannelWriter<ReadOnlyMemory<byte>> writer,
        IProgress<RippingProgress>? progress,
        CancellationToken cancellationToken)
    {
        // SecureRipperServiceでリッピング
        // チャンク単位でChannelに書き込み
    }

    private async Task ConsumeAsync(
        IEncoderStream encoderStream,
        ChannelReader<ReadOnlyMemory<byte>> reader,
        IProgress<EncodingProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Channelから読み取り
        // エンコーダーストリームに書き込み
    }
}
```

#### 設計ポイント

1. **チャンクサイズ**: 26セクター (61,152 bytes) ※ EAC互換
2. **バッファ容量**: 10チャンク (約600KB)
3. **並列度**: エンコーダー数に依存（Phase 4では1つ）
4. **エラーハンドリング**: 
   - Producerエラー → 全Consumer中止
   - Consumerエラー → 該当エンコーダーのみ失敗、他は継続

#### テスト項目
- [ ] 正常系: リッピング→エンコード完了
- [ ] 異常系: リッピング中エラー
- [ ] 異常系: エンコード中エラー
- [ ] キャンセル処理

**推定時間:** 2日

---

### ? **Step 4.3: WAVエンコーダー実装**

**目標:** WAVファイルへの書き込み実装

#### 実装ファイル

```
ArchiveOne.Infrastructure/Encoders/
└── WavEncoder.cs
```

#### 実装内容

```csharp
// ArchiveOne.Infrastructure/Encoders/WavEncoder.cs
public sealed class WavEncoder : IEncoder
{
    public string EncoderName => "WAV";
    public string FileExtension => ".wav";

    public Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // 一括エンコード実装
        // WAVヘッダー + PCMデータ
    }

    public async Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default)
    {
        // ストリーミングエンコード用
        var stream = new WavEncoderStream(outputPath, format, totalBytes);
        await stream.InitializeAsync(cancellationToken);
        return Result<IEncoderStream>.Success(stream);
    }
}

// WavEncoderStream.cs
internal sealed class WavEncoderStream : IEncoderStream
{
    private FileStream? _fileStream;
    private long _totalBytes;
    private long _writtenBytes;

    public async Task<Result> WriteAsync(
        ReadOnlyMemory<byte> audioData,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // PCMデータ書き込み
        await _fileStream!.WriteAsync(audioData, cancellationToken);
        _writtenBytes += audioData.Length;
        
        // 進捗報告
        progress?.Report(new EncodingProgress { ... });
    }

    public async Task<Result> CompleteAsync(
        CancellationToken cancellationToken = default)
    {
        // ファイルサイズ確定後、ヘッダー修正
        await UpdateHeaderAsync(cancellationToken);
    }
}
```

#### WAVヘッダー仕様

```
Offset | Size | Field
-------|------|------------------
0      | 4    | "RIFF"
4      | 4    | FileSize - 8
8      | 4    | "WAVE"
12     | 4    | "fmt "
16     | 4    | 16 (fmt chunk size)
20     | 2    | 1 (PCM)
22     | 2    | Channels
24     | 4    | SampleRate
28     | 4    | ByteRate
32     | 2    | BlockAlign
34     | 2    | BitsPerSample
36     | 4    | "data"
40     | 4    | DataSize
44     | --   | PCM Data
```

#### テスト項目
- [ ] 正常系: WAVファイル生成
- [ ] ヘッダー検証: バイナリ正確性
- [ ] ストリーミング: チャンク書き込み
- [ ] 進捗報告: 正確性

**推定時間:** 1.5日

---

### ? **Step 4.4: 進捗報告の統合**

**目標:** リッピングとエンコードの進捗を統合

#### 実装内容

```csharp
// ArchiveOne.Application/Services/ProgressAggregator.cs
public sealed class ProgressAggregator
{
    private RippingProgress _rippingProgress;
    private Dictionary<string, EncodingProgress> _encodingProgress;
    private IProgress<PipelineProgress>? _progress;

    public void UpdateRippingProgress(RippingProgress progress)
    {
        _rippingProgress = progress;
        ReportOverallProgress();
    }

    public void UpdateEncodingProgress(string encoderName, EncodingProgress progress)
    {
        _encodingProgress[encoderName] = progress;
        ReportOverallProgress();
    }

    private void ReportOverallProgress()
    {
        _progress?.Report(new PipelineProgress
        {
            CurrentStage = DetermineStage(),
            RippingProgress = _rippingProgress,
            EncodingProgress = _encodingProgress.Values.ToList()
        });
    }
}
```

#### テスト項目
- [ ] 進捗集約: 正確性
- [ ] 複数エンコーダー: 平均計算
- [ ] ステージ遷移: 正確性

**推定時間:** 0.5日

---

### ? **Step 4.5: 単体テスト作成**

**テスト対象:**
- RippingPipeline
- WavEncoder
- WavEncoderStream
- ProgressAggregator

**推定テスト数:** 15-20テスト

**推定時間:** 1.5日

---

### ? **Step 4.6: 統合テスト作成**

**テスト内容:**
1. エンドツーエンド: リッピング → WAV生成
2. キャンセル処理の検証
3. エラーハンドリングの検証
4. 実デバイステスト（手動）

**推定テスト数:** 5-8テスト

**推定時間:** 1日

---

## ?? Phase 4 タイムライン

| ステップ | タスク | 推定時間 | 完了 |
|---------|--------|---------|------|
| 4.1 | パイプライン基盤設計 | 0.5日 | ? |
| 4.2 | Channels統合 | 2日 | ? |
| 4.3 | WAVエンコーダー | 1.5日 | ? |
| 4.4 | 進捗報告統合 | 0.5日 | ? |
| 4.5 | 単体テスト | 1.5日 | ? |
| 4.6 | 統合テスト | 1日 | ? |

**合計推定時間:** 7日

---

## ?? Phase 4 成功基準

### 機能要件
- [x] IEncoderインターフェース定義
- [x] IRippingPipelineインターフェース定義
- [ ] RippingPipeline実装
- [ ] WavEncoder実装
- [ ] ストリーミングエンコード対応
- [ ] 進捗報告の統合

### テスト要件
- [ ] 単体テスト: 15-20テスト成功
- [ ] 統合テスト: 5-8テスト成功
- [ ] 実機テスト: 1トラックのリッピング→WAV生成成功

### 非機能要件
- [ ] ビルドエラーなし
- [ ] コード品質維持（Clean Architecture準拠）
- [ ] ドキュメント完備

---

## ?? Phase 5以降の展望

### Phase 5: WinUI 3 統合 (MVP)
- MainViewModel実装
- ドライブ選択UI
- トラックリストUI
- 進捗バー表示（PipelineProgress使用）

### Phase 6: メタデータとUUID永続化
- MusicBrainz API統合
- UUIDアンカーシステム

### Phase 7: マルチコーデック拡張 ? 新規
- FlacEncoder実装 (NAudio.Flac)
- Mp3Encoder実装 (NAudio.Lame)
- 複数コーデック同時エンコード
- エンコード設定プロファイル

### Phase 8: AccurateRip統合
- AccurateRip検証サービス

---

## ? 確認事項

### 実装スコープ
- ? Phase 4はWAVエンコーダーのみ
- ? FLAC/MP3はPhase 7で実装
- ? パイプライン設計の検証がPhase 4の主目的

### ライブラリ依存
- ? Phase 4: 外部依存なし（標準ライブラリのみ）
- ? Phase 7: NAudio.Flac, NAudio.Lame追加

### 開発計画
- ? Phase 4推定時間: 7日
- ? Phase 7推定時間: 3日
- ? MVPはPhase 5で達成（WAVのみ）

---

**Phase 4.2 (System.Threading.Channels統合) の実装準備完了**
