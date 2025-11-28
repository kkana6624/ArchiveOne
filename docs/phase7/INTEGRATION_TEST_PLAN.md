# Phase 7 統合テスト計画

## ?? 概要
**作成日**: 2025年1月  
**対象フェーズ**: Phase 7 - マルチコーデック拡張  
**目的**: 複数エンコーダーの統合テスト計画

---

## ? Phase 4で削除した統合テスト

Phase 4の統合テストは以下の理由で削除されました:

### 削除理由
1. **非現実的なシナリオ**: 同じエンコーダー型の複数インスタンスをテスト
2. **モックの複雑性**: `SecureRipperService`の完全なモックが困難
3. **実機テストで十分**: コンソールアプリケーションで実際の動作確認済み

### 発生した問題
```csharp
// 問題のあったテストコード
var encoder1 = new WavEncoder(...);  // EncoderName = "WAV"
var encoder2 = new WavEncoder(...);  // EncoderName = "WAV" ← 重複！

// ProgressAggregatorでエラー
// ArgumentException: An item with the same key has already been added. Key: WAV
```

---

## ? Phase 7で実装すべき統合テスト

### テスト戦略

**原則:**
- ? 現実的なシナリオのみテスト
- ? 異なるエンコーダー型の組み合わせ
- ? 実機テストを優先
- ? モックは最小限に

---

## ?? Phase 7 統合テストケース

### 1. マルチエンコーダー統合テスト

#### **Test 1.1: WAV + FLAC 同時エンコード**
```csharp
// TODO: Phase 7で実装
// ArchiveOne.Tests/Integration/MultiEncoderIntegrationTests.cs

[Fact]
public async Task RipAndEncode_WavAndFlac_ShouldCreateBothFiles()
{
    // Arrange
    var track = CreateTestTrack();
    
    var wavEncoder = new WavEncoder(logger);
    var flacEncoder = new FlacEncoder(logger);  // Phase 7で実装
    
    var outputPaths = new Dictionary<IEncoder, string>
    {
        [wavEncoder] = "output.wav",
        [flacEncoder] = "output.flac"  // 異なるエンコーダー型
    };
    
    // Act
    var result = await pipeline.RipAndEncodeTrackAsync(track, outputPaths);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    File.Exists("output.wav").Should().BeTrue();
    File.Exists("output.flac").Should().BeTrue();
}
```

**検証項目:**
- ? 両ファイルが作成される
- ? ファイルサイズが正しい
- ? ヘッダーが正しい
- ? 進捗報告が正しい

---

#### **Test 1.2: WAV + FLAC + MP3 同時エンコード**
```csharp
// TODO: Phase 7で実装

[Fact]
public async Task RipAndEncode_ThreeEncoders_ShouldCreateAllFiles()
{
    // Arrange
    var track = CreateTestTrack();
    
    var wavEncoder = new WavEncoder(logger);
    var flacEncoder = new FlacEncoder(logger);
    var mp3Encoder = new Mp3Encoder(logger);  // Phase 7で実装
    
    var outputPaths = new Dictionary<IEncoder, string>
    {
        [wavEncoder] = "output.wav",
        [flacEncoder] = "output.flac",
        [mp3Encoder] = "output.mp3"
    };
    
    // Act
    var result = await pipeline.RipAndEncodeTrackAsync(track, outputPaths);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    File.Exists("output.wav").Should().BeTrue();
    File.Exists("output.flac").Should().BeTrue();
    File.Exists("output.mp3").Should().BeTrue();
}
```

**検証項目:**
- ? 3つのファイルが作成される
- ? "Read Once, Encode Many" の実証
- ? 並列処理の動作確認
- ? 進捗報告の集約

---

### 2. エンコーダー設定の統合テスト

#### **Test 2.1: FLAC圧縮レベルの検証**
```csharp
// TODO: Phase 7で実装

[Fact]
public async Task FlacEncoder_CompressionLevel_ShouldAffectFileSize()
{
    // Arrange
    var track = CreateTestTrack();
    
    var flacEncoderFast = new FlacEncoder(logger, compressionLevel: 0);
    var flacEncoderBest = new FlacEncoder(logger, compressionLevel: 8);
    
    // Act
    var resultFast = await EncodeTrack(track, flacEncoderFast, "fast.flac");
    var resultBest = await EncodeTrack(track, flacEncoderBest, "best.flac");
    
    // Assert
    var sizeFast = new FileInfo("fast.flac").Length;
    var sizeBest = new FileInfo("best.flac").Length;
    sizeBest.Should().BeLessThan(sizeFast);
}
```

---

#### **Test 2.2: MP3ビットレートの検証**
```csharp
// TODO: Phase 7で実装

[Fact]
public async Task Mp3Encoder_Bitrate_ShouldAffectFileSize()
{
    // Arrange
    var track = CreateTestTrack();
    
    var mp3Encoder128 = new Mp3Encoder(logger, bitrate: 128);
    var mp3Encoder320 = new Mp3Encoder(logger, bitrate: 320);
    
    // Act
    var result128 = await EncodeTrack(track, mp3Encoder128, "128.mp3");
    var result320 = await EncodeTrack(track, mp3Encoder320, "320.mp3");
    
    // Assert
    var size128 = new FileInfo("128.mp3").Length;
    var size320 = new FileInfo("320.mp3").Length;
    size320.Should().BeGreaterThan(size128);
}
```

---

### 3. エラーハンドリングの統合テスト

#### **Test 3.1: 1つのエンコーダーが失敗しても他は継続**
```csharp
// TODO: Phase 7で実装

[Fact]
public async Task RipAndEncode_OneEncoderFails_OthersShouldContinue()
{
    // 現在の実装では1つ失敗すると全体が停止する
    // Phase 7で「ベストエフォート」モードを実装する場合のテスト
    
    // Arrange
    var track = CreateTestTrack();
    
    var wavEncoder = new WavEncoder(logger);
    var flacEncoder = CreateFailingEncoder();  // 常に失敗するモック
    
    var outputPaths = new Dictionary<IEncoder, string>
    {
        [wavEncoder] = "output.wav",
        [flacEncoder] = "output.flac"
    };
    
    // Act
    var result = await pipeline.RipAndEncodeTrackAsync(
        track, 
        outputPaths,
        failureMode: FailureMode.BestEffort  // Phase 7で実装予定
    );
    
    // Assert
    result.IsSuccess.Should().BeFalse();  // 全体としては失敗
    File.Exists("output.wav").Should().BeTrue();  // WAVは成功
    File.Exists("output.flac").Should().BeFalse();  // FLACは失敗
}
```

---

### 4. パフォーマンステスト

#### **Test 4.1: 大きなトラックの処理**
```csharp
// TODO: Phase 7で実装

[Fact]
public async Task RipAndEncode_LargeTrack_ShouldCompleteWithinTimeout()
{
    // Arrange
    var largeTrack = new Track
    {
        Number = 1,
        StartFrame = 0,
        EndFrame = 20000,  // 約5分のトラック
        Type = TrackType.Audio
    };
    
    var wavEncoder = new WavEncoder(logger);
    var flacEncoder = new FlacEncoder(logger);
    
    var outputPaths = new Dictionary<IEncoder, string>
    {
        [wavEncoder] = "large.wav",
        [flacEncoder] = "large.flac"
    };
    
    // Act
    var result = await pipeline.RipAndEncodeTrackAsync(largeTrack, outputPaths)
        .WaitAsync(TimeSpan.FromMinutes(10));  // タイムアウト設定
    
    // Assert
    result.IsSuccess.Should().BeTrue();
}
```

---

## ?? 実装ガイドライン

### Phase 7での実装時の注意点

#### **1. テストデータの準備**
```csharp
// 実際のCDから小さなトラックを読み取ってテストデータとして保存
// または、合成音声データを生成

private static byte[] CreateTestAudioData(int sectors)
{
    // CD-DA形式の音声データを生成
    var data = new byte[sectors * 2352];
    
    // サイン波を生成（テスト用）
    for (int i = 0; i < data.Length / 2; i++)
    {
        short sample = (short)(Math.Sin(i / 100.0) * 32767);
        data[i * 2] = (byte)(sample & 0xFF);
        data[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
    }
    
    return data;
}
```

#### **2. モックの使用**
```csharp
// CDドライブのモックは最小限に
// 可能な限り実際のコンポーネントを使用

// OK: リッピング部分のみモック
var mockDrive = Substitute.For<ICdDrive>();
mockDrive.ReadSectorsAsync(...)
    .Returns(testAudioData);

var ripper = new SecureRipperService(mockDrive, logger);

// NG: エンコーダーをモックしない（実際のエンコーダーを使用）
var encoder = new WavEncoder(logger);  // 実物を使用
```

#### **3. ファイル検証**
```csharp
// エンコードされたファイルを検証

private static void VerifyWavFile(string path)
{
    var bytes = File.ReadAllBytes(path);
    
    // RIFFヘッダー検証
    Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("RIFF");
    Encoding.ASCII.GetString(bytes, 8, 4).Should().Be("WAVE");
    
    // データサイズ検証
    var dataSize = BitConverter.ToInt32(bytes, 40);
    dataSize.Should().BeGreaterThan(0);
}

private static void VerifyFlacFile(string path)
{
    var bytes = File.ReadAllBytes(path);
    
    // fLaCマーカー検証
    Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("fLaC");
}
```

---

## ?? テストカバレッジ目標

| カテゴリ | Phase 4 | Phase 7目標 |
|---------|---------|------------|
| 単体テスト | 105テスト | 150テスト |
| 統合テスト | 0テスト | 10-15テスト |
| 実機テスト | 1テスト | 1テスト |
| **合計** | **106テスト** | **160-165テスト** |

---

## ?? Phase 7実装チェックリスト

### 統合テスト実装前
- [ ] FlacEncoder実装完了
- [ ] Mp3Encoder実装完了
- [ ] 各エンコーダーの単体テスト完了

### 統合テスト実装
- [ ] テストデータ生成ユーティリティ作成
- [ ] マルチエンコーダー統合テスト (3-5テスト)
- [ ] エンコーダー設定テスト (2-3テスト)
- [ ] エラーハンドリングテスト (2-3テスト)
- [ ] パフォーマンステスト (2-3テスト)

### 検証
- [ ] 全テスト成功
- [ ] 実機テスト成功
- [ ] ドキュメント更新

---

## ?? まとめ

**Phase 4の決定:**
- ? 非現実的な統合テストは削除
- ? 単体テスト105個で十分なカバレッジ
- ? 実機テスト（コンソールアプリ）で動作確認

**Phase 7の計画:**
- ? 現実的なシナリオのみテスト
- ? 異なるエンコーダー型の組み合わせ
- ? 実際のエンコーダーを使用
- ? 10-15の統合テスト追加

**実装準備完了！** ??
