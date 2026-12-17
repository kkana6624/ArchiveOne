# ArchiveOne Architecture & Design Guidelines

**最終更新:** 2026年12月（現状との照合。実装状況の一覧は[STATUS.md](STATUS.md)）

---

## 1. アーキテクチャ概要 (Architectural Overview)
本プロジェクトは **Clean Architecture** を採用し、ドメインロジックの純粋性とテスト容易性を最優先します。
また、C# の最新機能を活かした **Functional Core, Imperative Shell**（関数型の核と、命令型の殻）のスタイルを取り入れます。

### 依存性のルール (The Dependency Rule)
依存の矢印は常に **外側から内側** へ向かいます。内側のレイヤー（Domain）は、外側のレイヤー（Infrastructure, Presentation）のことを一切知りません。

```mermaid
graph TD
    subgraph "Infrastructure Layer (Details)"
        Repo["Drive Adapter / Repositories"]
        Encoders["Encoder Implementations"]
    end

    subgraph "Presentation Layer (UI)"
        WinUI["WinUI 3 Views"]
        VM["ViewModels"]
    end

    subgraph "Application Layer (Use Cases)"
        Services["Services (SecureRipper, Pipeline)"]
        Interfaces["Interfaces (Ports)"]
    end

    subgraph "Domain Layer (Core)"
        Entities["Entities & Value Objects"]
        Logic["Pure Domain Logic"]
    end

    %% Dependencies point INWARD
    Repo --> Interfaces
    Encoders --> Interfaces
    WinUI --> VM
    VM --> Services
    Services --> Interfaces
    Services --> Entities
    Interfaces --> Entities
```

---

## 2. プロジェクト構成と責務 (Project Structure)

| Project | Layer | Role | Dependencies | 実装状況 |
| :--- | :--- | :--- | :--- | :--- |
| **ArchiveOne.Domain** | Core | ビジネスエンティティ、純粋なロジック。**状態変異を避ける (Immutable)。** | None | ✅ 完成 |
| **ArchiveOne.Application** | Application | ユースケースの実装。ドメインとインフラの仲介。インターフェース定義。 | Domain | ✅ 完成 |
| **ArchiveOne.Infrastructure** | Infrastructure | 外部システム（CDドライブ、ファイルシステム、エンコーダー）への具体的なアクセス実装。 | Application, Domain | ✅ 完成 |
| **ArchiveOne.Presentation** | UI | 画面表示、ユーザー入力。MVVMパターン。 | Application, Infrastructure, Domain | ✅ 完成 |
| **ArchiveOne.ConsoleApp** | Console | PoC・デバッグ用コンソールアプリ（実機WAV取り込み確認。存続は判断待ち） | All | ⏸ |
| **ArchiveOne.Tests** | Tests | xUnit単体テスト | All | ✅ 継続中 |

---

## 3. 主要な設計パターン (Key Design Patterns)

### 3.1. Result Pattern (Functional Error Handling) ✅ 実装済み
例外 (`try-catch`) を制御フローに使用しません。全てのメソッドは成功または失敗を表す `Result<T>` 型を返します。

* **Rule:** 予期しないシステム障害（メモリ不足等）以外で例外をスローしてはならない。
* **Usage:**
    ```csharp
    // Good ✅
    public Result<Disc> LoadDisc() { ... }
    
    // Bad ❌
    public Disc LoadDisc() { throw new DriveNotFoundException(); }
    ```

**実装詳細:**
```csharp
// Domain/Common/Result.cs
public readonly struct Result<T>
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public T Value { get; }
    public Error? Error { get; }
    
    public static Result<T> Success(T value);
    public static Result<T> Failure(Error error);
}

public readonly record struct Error(string Code, string Message);
```

### 3.2. Ripping Pipeline (Producer-Consumer) ✅ 実装済み
「読み取り」と「エンコード」を分離するため、非同期処理とストリームを使用します。

```mermaid
sequenceDiagram
    participant Ripper as SecureRipperService
    participant Pipeline as RippingPipeline
    participant Encoder1 as WavEncoderStream
    participant Encoder2 as ExternalProcessEncoderStream (FLAC)
    participant Encoder3 as ExternalProcessEncoderStream (MP3)

    Ripper->>Ripper: Read Sector (Secure)
    Ripper->>Pipeline: Stream PCM Data
    par Parallel Encoding
        Pipeline->>Encoder1: Write WAV
        Pipeline->>Encoder2: Write FLAC
        Pipeline->>Encoder3: Write MP3
    end
```

**実装クラス:**
- `SecureRipperService`: `StreamTrackSecurelyAsync`でトラックをチャンク単位に読み、`MultiReadRippingStrategy`で一致読み・再試行・cache回避を行う
- `RippingPipeline`: エンコーダーごとのChannelへ並列ストリーム配信。どの段の失敗でも全体を取り消し、全段の終了を待ってからstreamを破棄する
- `PipelineProgress`: 進捗報告用データ構造

### 3.3. Hardware Abstraction (TDD Enabler) ✅ 実装済み
物理デバイスへの依存を排除するため、必ずインターフェースを介してアクセスします。

* **Interface:** `ICdDrive` (Application層)
* **Implementation:** `WindowsCdDriveAdapter` (Infrastructure層)
* **Native Layer:** P/Invoke経由でWindows CD-ROM API (IOCTL) を直接呼び出し
* **Testing:** テスト時は `Substitute.For<ICdDrive>()` を使用し、読み取りエラーなどの異常系をシミュレートします。

#### **実装詳細**
```
Infrastructure/
├── Hardware/
│   ├── WindowsCdDriveAdapter.cs           # ICdDrive実装 ✅
│   ├── WindowsDriveDetectionService.cs    # ドライブ検出 ✅
│   ├── SafeDriveHandle.cs                 # リソース管理 ✅
│   └── Native/
│       ├── NativeMethods.cs               # P/Invoke宣言 ✅
│       └── CdromTocStructures.cs          # TOC構造体 ✅
```

**技術選定の背景:**
- CUETools.NETが公式NuGetに存在しないため、Windows標準APIを直接利用
- .NET 10の`LibraryImport`属性（ソースジェネレーター）を活用
- ゼロ外部依存で長期保守性を確保

---

## 4. ドメインモデル設計指針 (Domain Modeling)

### 4.1. 不変オブジェクト (Immutability) ✅ 実装済み
* **Record Types:** エンティティには `record` を使用し、基本的に不変（Immutable）とします。値を変更する場合は `with` 式を使用して新しいインスタンスを生成します。

**実装例:**
```csharp
// Domain/Entities/Track.cs
public readonly record struct Track
{
    public int Number { get; init; }
    public int StartFrame { get; init; }
    public int EndFrame { get; init; }
    public TrackType Type { get; init; }

    public TimeSpan Duration => FramesToTimeSpan(EndFrame - StartFrame);
    public bool IsAudioTrack => Type == TrackType.Audio;

    public static Result<Track> Create(int number, int startFrame, int endFrame, TrackType type = TrackType.Audio);
}

// Domain/Entities/Disc.cs
public readonly record struct Disc
{
    public IReadOnlyList<Track> Tracks { get; init; }
    public TimeSpan TotalDuration { get; init; }
    public string? Barcode { get; init; }
    public int AudioLeadOutFrame { get; init; }

    public static Result<Disc> Create(IEnumerable<Track> tracks, string? barcode = null, int? audioLeadOutFrame = null);
}
```

検証は`Create`で行うが、`public init`とオブジェクト初期化子・`default`で回避できる（[STATUS.md](STATUS.md)の未解決項目）。

### 4.2. Primitive Obsessionの回避 (部分的実装)
* 単純な `string` や `int` の代わりに、意味のある型（Value Object）の使用を検討します。

**実装例:**
```csharp
// Domain/Entities/TrackType.cs
public enum TrackType
{
    Audio,
    Data
}

// Domain/Entities/CdDriveInfo.cs
public record CdDriveInfo(string DriveLetter, string DisplayName);
```

**今後の改善候補:**
- `MusicBrainzId` 型（Phase 6）
- `Bitrate` 型
- `CompressionLevel` 型

---

## 5. 永続化とメタデータ (Persistence Strategy)

### "Anchor & Embed" Strategy（1・2は実装済み、3は未接続）
ファイルパスに依存しない管理を実現するため、以下のルールを厳守します。

1.  **UUIDの発行:** リッピング時に各トラックに一意な `Guid` を生成する。✅ メタデータ選択時に`CdRipperViewModel`が採番し、編集後も同じUUIDを引き継ぐ。
2.  **タグ埋め込み:** 生成したUUIDを音声ファイルのカスタムタグ（`ARCHIVEONE_UUID`）に物理的に書き込む。✅ `RipDiscUseCase`が一時ファイルへ`TagLibWriter`でタグを書いてから確定名へ移動する。UUIDがないファイルの読み取りは`ErrorCodes.NoArchiveOneId`で失敗する。
3.  **再スキャン:** ライブラリ読み込み時はファイルパスではなく、このUUIDをキーとして同一性を判定する。⏸ `LibraryScanner`と`ArchiveOneDbContext`はあるが、アプリから使われていない（判断待ち）。

---

## 6. 技術スタック詳細 (Tech Stack Details)

### 6.1. フレームワーク・ライブラリ
| カテゴリ | 技術 | バージョン | 用途 | 状態 |
|---------|------|----------|------|------|
| **Runtime** | .NET | 10.0 | ランタイム | ✅ |
| **UI Framework** | WinUI 3 | Microsoft.WindowsAppSDK 2.7.0 | UIフレームワーク | ✅ |
| **MVVM** | CommunityToolkit.Mvvm | 8.4.2 | ViewModel基盤 | ✅ |
| **DI Container** | Microsoft.Extensions.DependencyInjection | 11.0.0 | 依存性注入 | ✅ |
| **HTTP** | Microsoft.Extensions.Http | 11.0.0 | MusicBrainz用HttpClient | ✅ |
| **Logging** | Microsoft.Extensions.Logging | 11.0.0 | ログ出力 | ✅ |
| **Logging Provider** | Microsoft.Extensions.Logging.Debug | 11.0.0 | デバッグログ | ✅ |
| **Tagging** | TagLibSharp | 2.3.0 | タグ読み書き | ✅ |
| **Database** | Microsoft.EntityFrameworkCore.Sqlite | 10.0.15 | ライブラリDB（アプリ未接続） | ⏸ |
| **Testing** | xUnit | 2.9.3 | 単体テスト | ✅ |
| **Mocking** | NSubstitute | 6.2.0 | テストモック | ✅ |
| **Assertions** | FluentAssertions | 7.2.2 | テストアサーション | ✅ |

バージョンは各`.csproj`の`PackageReference`に基づく。

### 6.2. 外部エンコーダー
| エンコーダー | バイナリ | バージョン | ライセンス | 状態 |
|------------|---------|----------|-----------|------|
| **FLAC** | flac.exe | 1.5.0 | BSD | ✅ |
| **MP3** | lame.exe | 3.100.1 | LGPL | ✅ |

バージョンは`encoders/VERSION.md`の記載。

**配置場所:** `encoders/` ディレクトリ  
**ビルド時処理:** 自動的に出力ディレクトリへコピー

### 6.3. Native Interop
* **P/Invoke with LibraryImport** (.NET 7+のソースジェネレーター機能)
* **ターゲットAPI:** Windows CD-ROM IOCTL
* **主要IOCTL:**
  - `IOCTL_CDROM_READ_TOC`
  - `IOCTL_CDROM_READ_TOC_EX`（FULL_TOC。CD-Extraの第1セッション終端の取得）
  - `IOCTL_CDROM_RAW_READ`

---

## 7. エンコーダーアーキテクチャ

### 7.1. インターフェース設計 ✅
```csharp
// Application/Interfaces/IEncoder.cs
public interface IEncoder
{
    string EncoderName { get; }
    string FileExtension { get; }

    // 一括エンコード。製品経路では使わない（利用はEncoderVerificationのみ。扱いは判断待ち）
    Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default);

    // ストリーミングエンコード。RippingPipelineが使う
    Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default);
}

public interface IEncoderStream : IAsyncDisposable
{
    Task<Result> WriteAsync(
        ReadOnlyMemory<byte> audioData,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<Result> CompleteAsync(CancellationToken cancellationToken = default);
}
```

エンコーダーは設定（`EncoderSettings`）から`IEncoderFactory`（実装: `EncoderFactory`）が生成する。

### 7.2. 実装エンコーダー ✅

#### WavEncoder (Native Implementation)
- **実装:** .NET FileStream直接書き込み（ストリーム: `WavEncoderStream`）
- **依存:** なし（.NET BCL のみ）
- **特徴:** 最速、非圧縮

#### FlacEncoder / Mp3Encoder (External Binary)
- 共通基底`ExternalProcessEncoder`、ストリームは共通の`ExternalProcessEncoderStream`
- 外部プロセスの標準出力・標準エラーは`ProcessOutputPump`で常時読み出し、詰まりを防ぐ

#### FlacEncoder
- **実装:** Process経由でflac.exeを呼び出し
- **設定項目:**
  - 圧縮レベル（0-8）
  - 検証オプション（--verify）
- **パイプライン:** stdin → flac.exe → ファイル出力

#### Mp3Encoder (External Binary)
- **実装:** Process経由でlame.exeを呼び出し
- **設定項目:**
  - エンコーディングモード（VBR/CBR/ABR）
  - VBR品質（0-9）
  - CBR/ABRビットレート（128-320kbps）
- **パイプライン:** stdin → lame.exe → ファイル出力

---

## 8. MVVM実装パターン

### 8.1. ViewModel基底クラス
状態を通知するViewModelはCommunityToolkit.Mvvmの `ObservableObject` を使用し、partialプロパティにSource Generatorを適用する。取り込み・メタデータ・設定の3画面は1つのセッション（`CdRipperViewModel`）を共有し、`MainViewModel`はそれらをまとめるだけで通知を持たない。

```csharp
// Presentation/ViewModels/CdRipperViewModel.cs（抜粋）
public partial class CdRipperViewModel : ObservableObject, IDisposable
{
    [ObservableProperty] public partial string StatusMessage { get; set; } = UiText.Get("Ready");

    [RelayCommand(CanExecute = nameof(CanChangeDisc))]
    private async Task LoadDrivesAsync() { ... }
}

// Presentation/ViewModels/MainViewModel.cs
public sealed class MainViewModel(CdRipperViewModel cdRipperVM, MetadataViewModel metadataVM, SettingsViewModel settingsVM)
{
    public CdRipperViewModel CdRipperVM { get; } = cdRipperVM;
    public MetadataViewModel MetadataVM { get; } = metadataVM;
    public SettingsViewModel SettingsVM { get; } = settingsVM;
}
```

### 8.2. コマンドパターン
- `RelayCommand`: 同期コマンド
- `AsyncRelayCommand`: 非同期コマンド
- `CanExecute`プロパティでコマンド実行可否を制御

### 8.3. プロパティ変更通知
- Source Generator により `OnPropertyChanged` 自動生成
- `partial void On{Property}Changed` フックで追加処理可能

---

## 9. テスト戦略

### 9.1. 単体テストの範囲
カバレッジは継続的に計測していないため、率ではなく対象を記す。

- **Domain層:** エンティティ・Result・ErrorCodes・DiscID計算などの単体テスト（`ArchiveOne.Tests/Domain`）
- **Application層:** SecureRipperService・MultiReadRippingStrategy・RippingPipeline・RipDiscUseCase・MetadataService（`ArchiveOne.Tests/Application`）
- **Infrastructure層:** TOC解析、WAV・外部エンコーダー、MusicBrainz JSON解析、TagLib、LibraryScanner（`ArchiveOne.Tests/Infrastructure`）。実機IOCTLは手動テスト（`ArchiveOne.Tests/Manual`）
- **Presentation層:** ViewModelのソースをテストプロジェクトにリンクして検証（`ArchiveOne.Tests/Presentation`）。UI操作は`scripts/test-ui.ps1`

### 9.2. テストダブル
- **Mock:** `NSubstitute.For<ICdDrive>()`
- **Stub:** テストデータ生成ヘルパー
- **Fake:** メモリ内実装（今後検討）

---

## 10. セキュリティとエラーハンドリング

### 10.1. セキュア設計原則 ✅
1. **外部入力の検証:** ドライブレター、ファイルパスの妥当性チェック
2. **リソース管理:** `SafeHandle` による確実な解放
3. **例外の限定:** Result型により制御フローから例外を排除

### 10.2. エラーコード体系 ✅
```csharp
public static class ErrorCodes
{
    public const string InvalidDisc = "INVALID_DISC";
    public const string NoDisc = "NO_DISC";
    public const string ReadError = "READ_ERROR";
    public const string OperationCancelled = "OPERATION_CANCELLED";
    // ...
}
```

---

## 11. パフォーマンス最適化

### 11.1. 並列処理 ✅
- エンコーダー毎にTask並列実行
- 読み取りとエンコードのパイプライン化
- キャンセルトークン対応

### 11.2. メモリ効率 ✅
- ストリームベース処理（トラック全体をメモリに載せず、チャンク単位で読み取り・エンコード）
- 読み取りとエンコードの間は容量10チャンクのbounded Channelで背圧をかける

---

## 12. 今後の拡張ポイント

### メタデータ統合（Phase 6）
- `IMusicBrainzClient`（実装: `MusicBrainzClient`）と`ITagWriter`（実装: `TagLibWriter`）は実装済みで、取り込み経路に接続済み
- 残り: ライブラリDB・再スキャンの接続、カバーアートの利用（いずれも判断待ち。[STATUS.md](STATUS.md)参照）

### Phase 7+: 高度な機能
- プラグインアーキテクチャ（エンコーダー拡張）
- カスタムプロファイル保存
- バッチ処理モード

---

**更新履歴:**
- 2026/12: コードとの照合（エンコーダーIF、Anchor & Embed、パッケージ版数、MVVM例、テスト範囲）
- 2025/01: Phase 5完了に伴い全面改訂
- 2024/12: Phase 4完了
- 2024/11: 初版作成