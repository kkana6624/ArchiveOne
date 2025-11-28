# ArchiveOne Architecture & Design Guidelines

## 1. アーキテクチャ概要 (Architectural Overview)
本プロジェクトは **Clean Architecture** を採用し、ドメインロジックの純粋性とテスト容易性を最優先します。
また、C# の最新機能を活かした **Functional Core, Imperative Shell**（関数型の核と、命令型の殻）のスタイルを取り入れます。

### 依存性のルール (The Dependency Rule)
依存の矢印は常に **外側から内側** へ向かいます。内側のレイヤー（Domain）は、外側のレイヤー（Infrastructure, Presentation）のことを一切知りません。

```mermaid
graph TD
    subgraph "Infrastructure Layer (Details)"
        Repo["Drive Adapter / Repositories"]
        API["MusicBrainz API"]
    end

    subgraph "Presentation Layer (UI)"
        WinUI["WinUI 3 Views"]
        VM["ViewModels"]
    end

    subgraph "Application Layer (Use Cases)"
        UseCase["Use Cases / Services"]
        Interfaces["Interfaces (Ports)"]
    end

    subgraph "Domain Layer (Core)"
        Entities["Entities & Value Objects"]
        Logic["Pure Domain Logic"]
    end

    %% Dependencies point INWARD
    Repo --> Interfaces
    API --> Interfaces
    WinUI --> VM
    VM --> UseCase
    UseCase --> Entities
    Interfaces --> Entities
```

---

## 2. プロジェクト構成と責務 (Project Structure)

| Project | Layer | Role | Dependencies |
| :--- | :--- | :--- | :--- |
| **ArchiveOne.Domain** | Core | ビジネスエンティティ、純粋なロジック。**状態変異を避ける (Immutable)。** | None |
| **ArchiveOne.Application** | Application | ユースケースの実装。ドメインとインフラの仲介。インターフェース定義。 | Domain |
| **ArchiveOne.Infrastructure** | Infrastructure | 外部システム（CDドライブ、ファイルシステム、Web API）への具体的なアクセス実装。 | Application, Domain |
| **ArchiveOne.Presentation** | UI | 画面表示、ユーザー入力。MVVMパターン。 | Application, Infrastructure, Domain |

---

## 3. 主要な設計パターン (Key Design Patterns)

### 3.1. Result Pattern (Functional Error Handling)
例外 (`try-catch`) を制御フローに使用しません。全てのメソッドは成功または失敗を表す `Result<T>` 型を返します。

* **Rule:** 予期しないシステム障害（メモリ不足等）以外で例外をスローしてはならない。
* **Usage:**
    ```csharp
    // Good
    public Result<Disc> LoadDisc() { ... }
    
    // Bad
    public Disc LoadDisc() { throw new DriveNotFoundException(); }
    ```

### 3.2. Ripping Pipeline (Producer-Consumer)
「読み取り」と「エンコード」を分離するため、`System.Threading.Channels` を使用します。

```mermaid
sequenceDiagram
    participant Drive as Drive Adapter
    participant Channel as Ripping Channel
    participant Encoder as Encoder Service
    participant Storage as File System

    Drive->>Drive: Read Sector (Secure)
    Drive->>Channel: Write(PCM Data)
    loop Parallel Encoding
        Channel->>Encoder: Read(PCM Data)
        Encoder->>Encoder: Encode (FLAC/MP3)
        Encoder->>Storage: Write to File
    end
```

### 3.3. Hardware Abstraction (TDD Enabler)
物理デバイスへの依存を排除するため、必ずインターフェースを介してアクセスします。

* **Interface:** `ICdDrive` (Application層)
* **Implementation:** `WindowsCdDriveAdapter` (Infrastructure層)
* **Native Layer:** P/Invoke経由でWindows CD-ROM API (IOCTL) を直接呼び出し
* **Testing:** テスト時は `Substitute.For<ICdDrive>()` を使用し、読み取りエラーなどの異常系をシミュレートします。

#### **実装詳細**
```
Infrastructure/
├── Hardware/
│   ├── WindowsCdDriveAdapter.cs      # ICdDrive実装
│   ├── WindowsDriveDetectionService.cs
│   └── Native/
│       ├── NativeMethods.cs          # P/Invoke宣言
│       └── CdromTocStructures.cs     # TOC構造体
```

**技術選定の背景:**
- CUETools.NETが公式NuGetに存在しないため、Windows標準APIを直接利用
- .NET 10の`LibraryImport`属性（ソースジェネレーター）を活用
- ゼロ外部依存で長期保守性を確保

---

## 4. ドメインモデル設計指針 (Domain Modeling)

* **Record Types:** エンティティには `record` を使用し、基本的に不変（Immutable）とします。値を変更する場合は `with` 式を使用して新しいインスタンスを生成します。
* **Primitive Obsessionの回避:**
    * 単純な `string` や `int` の代わりに、意味のある型（Value Object）の使用を検討します。
    * 例: `string` ではなく `MusicBrainzId` 型、`int` ではなく `Bitrate` 型。

---

## 5. 永続化とメタデータ (Persistence Strategy)

### "Anchor & Embed" Strategy
ファイルパスに依存しない管理を実現するため、以下のルールを厳守します。

1.  **UUIDの発行:** リッピング時に各トラックに一意な `Guid` を生成する。
2.  **タグ埋め込み:** 生成したUUIDを音声ファイルのカスタムタグ（`ARCHIVEONE_UUID`）に物理的に書き込む。
3.  **再スキャン:** ライブラリ読み込み時はファイルパスではなく、このUUIDをキーとして同一性を判定する。

---

## 6. 技術スタック詳細 (Tech Stack Details)

* **DI Container:** `Microsoft.Extensions.DependencyInjection`
* **Logging:** `Serilog` (ファイルおよびデバッグ出力)
* **Object Mapping:** 手動マッピング推奨（AutoMapperは使用しない、コンパイル時安全性を優先）。
* **Unit Testing:** `xUnit` + `NSubstitute` + `FluentAssertions`
* **Native Interop:** P/Invoke with `LibraryImport` (.NET 7+)