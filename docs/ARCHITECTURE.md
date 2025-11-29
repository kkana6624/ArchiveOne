# ArchiveOne Architecture & Design Guidelines

**最終更新:** 2025年1月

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
| **ArchiveOne.ConsoleApp** | Console | PoC・デバッグ用コンソールアプリ | All | ✅ 完成 |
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
    participant Encoder1 as WavEncoder
    participant Encoder2 as FlacEncoder
    participant Encoder3 as Mp3Encoder

    Ripper->>Ripper: Read Sector (Secure)
    Ripper->>Pipeline: Stream PCM Data
    par Parallel Encoding
        Pipeline->>Encoder1: Write WAV
        Pipeline->>Encoder2: Write FLAC
        Pipeline->>Encoder3: Write MP3
    end
```

**実装クラス:**
- `SecureRipperService`: セクター読み取りとリトライ
- `RippingPipeline`: 複数エンコーダーへの並列ストリーム配信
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
public record Track
{
    public required int Number { get; init; }
    public required int StartFrame { get; init; }
    public required int EndFrame { get; init; }
    public TrackType Type { get; init; } = TrackType.Audio;
    
    public TimeSpan Duration => FramesToTimeSpan(EndFrame - StartFrame);
    public bool IsAudioTrack => Type == TrackType.Audio;
}

// Domain/Entities/Disc.cs
public record Disc
{
    public required IReadOnlyList<Track> Tracks { get; init; }
    public string? Barcode { get; init; }
    
    public TimeSpan TotalDuration => TimeSpan.FromSeconds(
        Tracks.Where(t => t.IsAudioTrack).Sum(t => t.Duration.TotalSeconds)
    );
}
```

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

### "Anchor & Embed" Strategy ❌ Phase 6で実装予定
ファイルパスに依存しない管理を実現するため、以下のルールを厳守します。

1.  **UUIDの発行:** リッピング時に各トラックに一意な `Guid` を生成する。
2.  **タグ埋め込み:** 生成したUUIDを音声ファイルのカスタムタグ（`ARCHIVEONE_UUID`）に物理的に書き込む。
3.  **再スキャン:** ライブラリ読み込み時はファイルパスではなく、このUUIDをキーとして同一性を判定する。

---

## 6. 技術スタック詳細 (Tech Stack Details)

### 6.1. フレームワーク・ライブラリ
| カテゴリ | 技術 | バージョン | 用途 | 状態 |
|---------|------|----------|------|------|
| **Runtime** | .NET | 10.0 | ランタイム | ✅ |
| **UI Framework** | WinUI 3 | Windows App SDK 1.8 | UIフレームワーク | ✅ |
| **MVVM** | CommunityToolkit.Mvvm | 8.3.2 | ViewModel基盤 | ✅ |
| **DI Container** | Microsoft.Extensions.DependencyInjection | 10.0.0 | 依存性注入 | ✅ |
| **Logging** | Microsoft.Extensions.Logging | 10.0.0 | ログ出力 | ✅ |
| **Logging Provider** | Microsoft.Extensions.Logging.Debug | 10.0.0 | デバッグログ | ✅ |
| **Testing** | xUnit | 最新 | 単体テスト | ✅ |
| **Mocking** | NSubstitute | 最新 | テストモック | ✅ |
| **Assertions** | FluentAssertions | 最新 | テストアサーション | ✅ |

### 6.2. 外部エンコーダー
| エンコーダー | バイナリ | バージョン | ライセンス | 状態 |
|------------|---------|----------|-----------|------|
| **FLAC** | flac.exe | 1.4.3 | BSD | ✅ |
| **MP3** | lame.exe | 3.100 | LGPL | ✅ |

**配置場所:** `encoders/` ディレクトリ  
**ビルド時処理:** 自動的に出力ディレクトリへコピー

### 6.3. Native Interop
* **P/Invoke with LibraryImport** (.NET 7+のソースジェネレーター機能)
* **ターゲットAPI:** Windows CD-ROM IOCTL
* **主要IOCTL:**
  - `IOCTL_CDROM_READ_TOC`
  - `IOCTL_CDROM_RAW_READ`
  - `IOCTL_STORAGE_CHECK_VERIFY`

---

## 7. エンコーダーアーキテクチャ

### 7.1. インターフェース設計 ✅
```csharp
// Application/Interfaces/IEncoder.cs
public interface IEncoder
{
    string Name { get; }
    string FileExtension { get; }
    Task<Result> EncodeAsync(
        Stream pcmStream, 
        string outputPath, 
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
```

### 7.2. 実装エンコーダー ✅

#### WavEncoder (Native Implementation)
- **実装:** .NET FileStream直接書き込み
- **依存:** なし（.NET BCL のみ）
- **特徴:** 最速、非圧縮

#### FlacEncoder (External Binary)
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
CommunityToolkit.Mvvmの `ObservableObject` を使用：

```csharp
public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _statusMessage = "Ready";
    
    [RelayCommand]
    private async Task LoadDrivesAsync() { ... }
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

### 9.1. 単体テストカバレッジ ✅
- **Domain層:** 100%（全ロジックテスト済み）
- **Application層:** 主要サービステスト済み
- **Infrastructure層:** P/Invokeを除く主要機能テスト済み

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
- ストリームベース処理（大量データをメモリに載せない）
- `ArrayPool` によるバッファ再利用（一部実装）

---

## 12. 今後の拡張ポイント

### Phase 6: メタデータ統合
- `IMusicBrainzClient` インターフェース
- `ITagWriter` インターフェース
- UUID管理サービス

### Phase 7+: 高度な機能
- プラグインアーキテクチャ（エンコーダー拡張）
- カスタムプロファイル保存
- バッチ処理モード

---

**更新履歴:**
- 2025/01: Phase 5完了に伴い全面改訂
- 2024/12: Phase 4完了
- 2024/11: 初版作成