# Phase 6 - Step 2: ファイル名設定 + タグ書き込み 実装計画書

**最終更新:** 2025年1月  
**対象フェーズ:** Phase 6 - Step 2  
**前提条件:** Phase 6 - Step 1（MusicBrainzメタデータ取得）完了  
**プロジェクト:** ArchiveOne

---

## ?? Phase 6 - Step 2 の目標

リッピングした音声ファイルに対して：
1. **メタデータベースのファイル名を自動生成**
2. **ID3v2/Vorbis Commentタグを書き込み**
3. **UUID（ArchiveOne独自ID）を埋め込み**
4. **RippingPipelineに統合し、自動実行**

---

## ?? 実装の全体像

### 依存関係

```
Phase 6 - Step 1 (完了)
  ↓
Step 2.0: ファイル名設定 ← 今回の最優先
  ↓
Step 2.1: TagLib#統合
  ↓
Step 2.2: UUID埋め込み
  ↓
Step 2.3: パイプライン統合
```

### 実装優先順位

| 優先度 | Step | 内容 | 所要時間 | 依存関係 |
|-------|------|------|----------|---------|
| ?? 最優先 | 2.0 | ファイル名設定 | 1-2時間 | なし |
| ?? 必須 | 2.1 | TagLib#統合 | 2-3時間 | Step 2.0 |
| ?? 推奨 | 2.2 | UUID埋め込み | 1時間 | Step 2.1 |
| ?? 統合 | 2.3 | パイプライン統合 | 1時間 | Step 2.2 |

**合計所要時間:** 5-7時間

---

## ?? Step 2.0: ファイル名設定

### 目標
MusicBrainzから取得したメタデータを使用して、意味のあるファイル名を自動生成する。

### 現在の問題
- ファイル名が `Track01.flac`, `Track02.mp3` などの固定形式
- メタデータが取得できても反映されない
- MainViewModel.cs の321行目で `Track{番号}` 形式にハードコード

### 実装タスク

#### Task 2.0.1: IFileNamingService インターフェース定義

**場所:** `ArchiveOne.Application/Services/IFileNamingService.cs`

**責務:**
- トラックメタデータからファイル名を生成
- 無効な文字のサニタイズ
- 複数の命名パターンをサポート

**主要メソッド:**
- `GenerateFileName(TrackMetadata metadata, string extension)` - ファイル名生成
- `SanitizeFileName(string input)` - 無効文字の除去

---

#### Task 2.0.2: FileNamingService 実装

**場所:** `ArchiveOne.Application/Services/FileNamingService.cs`

**命名パターン（初期実装）:**

| パターン | フォーマット | 例 |
|---------|------------|-----|
| デフォルト | `{Track:D2} - {Artist} - {Title}` | `01 - The Beatles - Come Together.flac` |
| シンプル | `{Track:D2} - {Title}` | `01 - Come Together.flac` |
| フォールバック | `Track{Track:D2}` | `Track01.flac` (メタデータなし時) |

**サニタイズルール:**
- Windows無効文字: `< > : " / \ | ? *`
- 置換: `_`（アンダースコア）
- 連続スペース: 1つに集約
- 前後の空白: トリミング
- 最大長: 200文字（拡張子除く）

**エラーハンドリング:**
- メタデータがnull: フォールバック形式
- タイトルが空: "Unknown Title"
- アーティストが空: "Unknown Artist"

---

#### Task 2.0.3: TrackViewModel 拡張

**場所:** `ArchiveOne.Presentation/ViewModels/TrackViewModel.cs`

**追加プロパティ:**
- `Metadata` - TrackMetadataオブジェクト（nullableで保持）
- `HasMetadata` - メタデータ有無の判定プロパティ

**変更箇所:**
- メタデータがロードされた際に`Metadata`プロパティを設定
- `HasMetadata`を使用してファイル名生成方法を切り替え

---

#### Task 2.0.4: MainViewModel 統合

**場所:** `ArchiveOne.Presentation/ViewModels/MainViewModel.cs`

**修正箇所:** `StartRipAsync()` メソッド（321行目付近）

**変更内容:**
- DIで`IFileNamingService`を注入
- ファイル名生成時に`IFileNamingService.GenerateFileName()`を呼び出し
- メタデータがない場合は従来の`Track{番号}`形式にフォールバック

**ロジック:**
```
IF trackVm.HasMetadata THEN
    fileName = fileNamingService.GenerateFileName(trackVm.Metadata, extension)
ELSE
    fileName = "Track{Number:D2}{extension}"
END IF
```

---

#### Task 2.0.5: DI登録

**場所:** `ArchiveOne.Presentation/App.xaml.cs`

**追加登録:**
- `services.AddSingleton<IFileNamingService, FileNamingService>()`

**ConfigureServices() メソッド内に追加**

---

#### Task 2.0.6: 単体テスト

**場所:** `ArchiveOne.Tests/Application/Services/FileNamingServiceTests.cs`

**テストケース:**
1. 通常のメタデータでファイル名生成
2. 無効文字を含むタイトルのサニタイズ
3. 空白のみのタイトルの処理
4. 非常に長いタイトルの切り詰め（200文字制限）
5. 特殊文字（絵文字、UTF-8）の処理
6. null/空メタデータのフォールバック
7. トラック番号のゼロパディング（01, 02, ...）

---

## ?? Step 2.1: TagLib# 統合

### 目標
音声ファイルにメタデータタグを書き込む基盤を構築する。

### 実装タスク

#### Task 2.1.1: NuGetパッケージ追加

**対象プロジェクト:** `ArchiveOne.Infrastructure`

**パッケージ:**
- `TagLibSharp` version `2.3.0` または最新安定版

**追加方法:**
```
NuGet Package Manager または
dotnet add package TagLibSharp --project ArchiveOne.Infrastructure
```

**確認方法:**
- `ArchiveOne.Infrastructure.csproj` に PackageReference が追加されること

---

#### Task 2.1.2: ITagWriter インターフェース定義

**場所:** `ArchiveOne.Application/Interfaces/ITagWriter.cs`

**主要メソッド:**
- `WriteTagsAsync(string filePath, TrackMetadata metadata, CancellationToken)` - タグ書き込み
- `ReadTagsAsync(string filePath, CancellationToken)` - タグ読み取り（将来用）
- `SupportsFormat(string extension)` - フォーマット対応確認

**戻り値:**
- `Task<Result>` - 成功/失敗を表すResult型

---

#### Task 2.1.3: TagLibWriter 実装

**場所:** `ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs`

**対応フォーマット:**

| フォーマット | タグ形式 | 優先度 |
|------------|---------|--------|
| MP3 (.mp3) | ID3v2.4 | ?? 必須 |
| FLAC (.flac) | Vorbis Comment | ?? 必須 |
| WAV (.wav) | RIFF INFO | ?? 推奨 |

**書き込みタグ項目:**

| タグ | プロパティ | 必須 |
|-----|-----------|------|
| Title | `metadata.Title` | ? |
| Artist | `metadata.Artist` | ? |
| Album | `metadata.Album` | ? |
| AlbumArtist | `metadata.AlbumArtist` | ? |
| Track | `metadata.TrackNumber` | ? |
| TrackCount | `metadata.TotalTracks` | ? |
| Year | `metadata.Year` | ? |
| Comment | "Ripped by ArchiveOne v0.6.0" | ? |

**TagLibSharp使用方法:**
```
var file = TagLib.File.Create(filePath);
file.Tag.Title = metadata.Title;
file.Tag.Performers = new[] { metadata.Artist };
file.Tag.Album = metadata.Album;
file.Tag.AlbumArtists = new[] { metadata.AlbumArtist };
file.Tag.Track = (uint)metadata.TrackNumber;
file.Tag.TrackCount = (uint)metadata.TotalTracks;
file.Tag.Year = (uint)metadata.Year;
file.Save();
```

**エラーハンドリング:**
- ファイルが存在しない場合: `FileNotFoundException`をResultでラップ
- タグ書き込み失敗: ログ出力 + Result.Failure
- フォーマット非対応: ログ警告 + Result.Success（スキップ）
- ファイルロック中: リトライ（3回まで）

---

#### Task 2.1.4: DI登録

**場所:** `ArchiveOne.Presentation/App.xaml.cs`

**登録:**
- `services.AddScoped<ITagWriter, TagLibWriter>()`

**既存登録の確認:**
- `ITagWriter`が既に登録されているか確認
- 重複登録を避ける

---

#### Task 2.1.5: 単体テスト

**場所:** `ArchiveOne.Tests/Infrastructure/Metadata/TagLibWriterTests.cs`

**テストケース:**
1. MP3ファイルへのID3v2タグ書き込み
2. FLACファイルへのVorbis Commentタグ書き込み
3. 存在しないファイルへの書き込み（エラー処理）
4. 読み取り専用ファイルへの書き込み（エラー処理）
5. 書き込み後のタグ読み取り検証
6. 日本語タイトルの書き込み（UTF-8）
7. 長いタイトル（255文字）の書き込み
8. null/空メタデータの処理

**テストデータ:**
- テスト用の空WAV/FLAC/MP3ファイルを準備
- `TestData/` ディレクトリに配置

---

## ?? Step 2.2: UUID埋め込み

### 目標
各トラックに一意なUUID（ArchiveOne ID）を発行し、カスタムタグとして埋め込む。

### Phase 6の重要機能
ファイル移動・リネームに耐える永続的な識別子を提供する。

### 実装タスク

#### Task 2.2.1: TrackMetadata 拡張確認

**場所:** `ArchiveOne.Domain/Entities/TrackMetadata.cs`

**必要プロパティ:**
- `ArchiveOneId` - Guid型（既に実装済みか確認）

**確認事項:**
- MetadataServiceで既にGuid.NewGuid()が発行されているか
- 発行されていない場合は追加実装

**確認方法:**
- `MetadataService.CreateTrackMetadata()` メソッドを確認
- `ArchiveOneId = Guid.NewGuid()` の行があるか確認

---

#### Task 2.2.2: カスタムタグ書き込み実装

**場所:** `ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs`

**カスタムタグ名:** `ARCHIVEONE_UUID`

**フォーマット別実装:**

| フォーマット | 実装方法 |
|------------|---------|
| MP3 | ID3v2 TXXX (User Text Frame) |
| FLAC | Vorbis Comment (ARCHIVEONE_UUID=...) |
| WAV | RIFF INFO (カスタムチャンク) |

**MP3実装:**
```
var id3v2Tag = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
var userTextFrame = TagLib.Id3v2.UserTextInformationFrame.Get(
    id3v2Tag, 
    "ARCHIVEONE_UUID", 
    true);
userTextFrame.Text = new[] { metadata.ArchiveOneId.ToString("D") };
```

**FLAC実装:**
```
var xiph = (TagLib.Ogg.XiphComment)file.GetTag(TagLib.TagTypes.Xiph);
xiph.SetField("ARCHIVEONE_UUID", metadata.ArchiveOneId.ToString("D"));
```

**UUID形式:**
- `ToString("D")`形式（ハイフン付き）で保存
- 例: `550e8400-e29b-41d4-a716-446655440000`

---

#### Task 2.2.3: UUID読み取り実装

**場所:** `ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs`

**用途:** 将来のライブラリスキャン機能用

**実装:**
- `ReadTagsAsync()`メソッドでUUIDを読み取り
- `Guid.TryParse()`で検証
- TrackMetadataオブジェクトに復元

**エラーハンドリング:**
- UUIDが存在しない: null返却
- UUID形式不正: ログ警告 + null返却

---

#### Task 2.2.4: 単体テスト

**場所:** `ArchiveOne.Tests/Infrastructure/Metadata/TagLibWriterTests.cs`

**テストケース:**
1. UUID書き込み後の読み取り検証（MP3）
2. UUID書き込み後の読み取り検証（FLAC）
3. UUID形式の妥当性検証（Guid.TryParse成功）
4. 既存タグとの共存確認
5. UUID上書き防止（既にある場合は保持）

---

## ?? Step 2.3: RippingPipeline 統合

### 目標
エンコード完了後に自動的にタグを書き込む処理をパイプラインに組み込む。

### 実装タスク

#### Task 2.3.1: RippingPipeline 拡張

**場所:** `ArchiveOne.Application/Services/RippingPipeline.cs`

**変更箇所:** `RipAndEncodeTrackAsync()` メソッド

**追加処理フロー:**
```
1. リッピング（既存）
2. エンコード（既存）
3. ファイル名リネーム（新規）← Step 2.0の成果物使用
4. タグ書き込み（新規）← Step 2.1の成果物使用
5. 完了
```

**実装詳細:**
- コンストラクタに`ITagWriter`を追加
- エンコード完了後、各出力ファイルに対してループ
- `ITagWriter.WriteTagsAsync()`を呼び出し
- タグ書き込み失敗時はログ警告（リッピング自体は成功扱い）

**エラーハンドリング:**
- タグ書き込み失敗: ログに記録するが、Result.Success返却
- ファイルが見つからない: エラーログ + Result.Failure

---

#### Task 2.3.2: PipelineProgress 拡張

**場所:** `ArchiveOne.Application/Services/RippingPipeline.cs`

**追加ステージ:**
- `PipelineStage.WritingTags` - 新しいステージを追加

**進捗報告:**
- タグ書き込み中であることをUIに通知
- エンコーダー毎の進捗は不要（ファイル単位で瞬時完了）

**PipelineStage enum拡張:**
```
public enum PipelineStage
{
    Ripping,
    Encoding,
    WritingTags,  // 新規追加
    Completed
}
```

---

#### Task 2.3.3: MainViewModel 対応

**場所:** `ArchiveOne.Presentation/ViewModels/MainViewModel.cs`

**変更内容:**
- `ITagWriter`をDIで注入
- `IFileNamingService`をDIで注入
- `RippingPipeline`生成時に渡す

**DIコンストラクタ修正:**
```
public MainViewModel(
    IDriveDetectionService driveDetectionService,
    IMetadataService metadataService,
    IFileNamingService fileNamingService,  // 追加
    ITagWriter tagWriter,                  // 追加
    ILogger<MainViewModel> logger,
    ILoggerFactory loggerFactory)
```

**RippingPipeline生成:**
```
var pipeline = new RippingPipeline(
    ripper, 
    tagWriter,        // 追加
    fileNamingService, // 追加
    pipelineLogger);
```

---

#### Task 2.3.4: TrackViewModel 対応

**場所:** `ArchiveOne.Presentation/ViewModels/TrackViewModel.cs`

**追加プロパティ:**
- `IsWritingTags` - タグ書き込み中フラグ
- `TagWritingProgress` - タグ書き込み進捗（0-100）

**UI表示:**
- トラック毎に"Writing tags..."などの状態表示
- 進捗バーは不要（瞬時完了）

---

## ?? テスト計画

### 単体テスト

| テスト対象 | テストファイル | テスト数 |
|-----------|--------------|---------|
| FileNamingService | FileNamingServiceTests.cs | 7件 |
| TagLibWriter | TagLibWriterTests.cs | 10件 |
| RippingPipeline | RippingPipelineTests.cs | 既存+3件 |

**合計:** 約20件の新規テスト

**テスト実行:**
```
dotnet test ArchiveOne.Tests
```

---

### 統合テスト

**テストシナリオ:**
1. メタデータありのディスクをリッピング
2. ファイル名がメタデータベースで生成されることを確認
3. タグが正しく書き込まれていることを確認
4. UUIDが埋め込まれていることを確認

**手動テスト:**
- 実際のCDでリッピング実行
- Mp3tagなどの外部ツールでタグ検証
- UUIDの存在確認

**確認項目:**
- [ ] ファイル名が `01 - Artist - Title.flac` 形式
- [ ] ID3v2/Vorbis Commentタグが書き込まれている
- [ ] ARCHIVEONE_UUID カスタムタグが存在
- [ ] UUID形式が正しい（Guid.Parse成功）

---

## ?? 実装順序の推奨フロー

### Day 1: ファイル名設定（2-3時間）

```
1. IFileNamingService定義 (30分)
   - インターフェース作成
   - メソッドシグネチャ定義

2. FileNamingService実装 (1時間)
   - サニタイズロジック
   - 命名パターン実装
   - エラーハンドリング

3. TrackViewModel拡張 (30分)
   - Metadataプロパティ追加
   - HasMetadataプロパティ追加

4. MainViewModel統合 (30分)
   - DIコンストラクタ修正
   - ファイル名生成ロジック変更

5. テスト作成 (30分)
   - FileNamingServiceTests.cs
   - 7つのテストケース実装

6. 動作確認 (30分)
   - ビルド実行
   - 実機テスト
```

**マイルストーン:** メタデータベースのファイル名でリッピング成功

---

### Day 2: TagLib#統合（3-4時間）

```
1. NuGetパッケージ追加 (5分)
   - TagLibSharp追加
   - ビルド確認

2. ITagWriter定義 (30分)
   - インターフェース作成
   - メソッドシグネチャ定義

3. TagLibWriter実装 (2時間)
   - MP3対応（ID3v2）
   - FLAC対応（Vorbis Comment）
   - エラーハンドリング

4. DI登録 (10分)
   - App.xaml.cs修正

5. テスト作成 (1時間)
   - TagLibWriterTests.cs
   - 10のテストケース実装

6. 動作確認 (30分)
   - ビルド実行
   - Mp3tagで検証
```

**マイルストーン:** 基本タグ書き込み成功

---

### Day 3: UUID + パイプライン統合（2-3時間）

```
1. UUID埋め込み実装 (1時間)
   - カスタムタグ書き込み
   - UUID読み取り実装

2. RippingPipeline統合 (1時間)
   - PipelineStage拡張
   - タグ書き込み処理追加

3. UI対応 (30分)
   - TrackViewModel更新
   - 進捗表示対応

4. 統合テスト (1時間)
   - エンドツーエンドテスト
   - 外部ツールで検証
```

**マイルストーン:** Phase 6 - Step 2完全完了

---

## ?? 既知の制約と考慮事項

### 技術的制約

1. **ファイル名長制限**
   - Windows: パス全体で260文字（MAX_PATH）
   - NTFS: ファイル名単体で255文字
   - 対策: 長いタイトルは200文字で切り詰め

2. **TagLibSharp対応フォーマット**
   - WAVのタグサポートは限定的
   - RIFF INFOとID3v2の両対応が必要な場合あり
   - WAVは優先度低く実装

3. **並行処理**
   - タグ書き込みは同期処理（ファイルロック）
   - エンコーダー毎に順次実行が必要
   - パフォーマンスへの影響は軽微

4. **文字エンコーディング**
   - ID3v2: UTF-8推奨
   - Vorbis Comment: UTF-8必須
   - ファイル名: Windowsファイルシステム依存

---

### 設計判断

1. **命名パターンのカスタマイズ**
   - Phase 6では固定パターンのみ
   - デフォルト: `{Track:D2} - {Artist} - {Title}`
   - Phase 7でユーザー設定可能に拡張予定

2. **UUID形式**
   - Guidのハイフン付き文字列形式を採用
   - 形式: `550e8400-e29b-41d4-a716-446655440000`
   - Base64やShortGuidは不採用（可読性重視）

3. **エラーハンドリング**
   - タグ書き込み失敗はリッピング失敗とみなさない
   - ログ警告のみで処理続行
   - ユーザーには警告通知（UI改善時）

4. **トランザクション**
   - ファイル名変更とタグ書き込みはアトミックではない
   - 失敗時のロールバックは未実装
   - Phase 7で改善予定

---

## ?? 成功基準

### Phase 6 - Step 2 完了の定義

1. ? メタデータベースのファイル名で保存される
   - フォーマット: `{Track:D2} - {Artist} - {Title}.{ext}`
   - 無効文字が正しくサニタイズされる

2. ? MP3/FLACに基本タグが書き込まれる
   - Title, Artist, Album, AlbumArtist, Track, Year
   - Mp3tagで検証可能

3. ? UUIDが全ファイルに埋め込まれる
   - カスタムタグ: ARCHIVEONE_UUID
   - Guid形式で保存

4. ? 既存のリッピング機能が動作する
   - リグレッション無し
   - 進捗表示が正常

5. ? 単体テストが全て成功する
   - 約20件の新規テスト
   - カバレッジ80%以上

6. ? 実機でのエンドツーエンドテスト成功
   - 実際のCDでリッピング
   - ファイル名・タグ・UUID確認

---

## ?? 次のチャットで開始する際のテンプレート

```
Phase 6 - Step 2の実装を開始します。

実装計画書（docs/PHASE6_STEP2_PLAN.md）を確認しました。
Step 2.0（ファイル名設定）から開始します。

以下の順序で実装をお願いします：
1. IFileNamingService インターフェース定義
2. FileNamingService 実装
3. TrackViewModel 拡張
4. MainViewModel 統合
5. DI登録
6. 単体テスト作成

現在のプロジェクト構造を考慮して実装してください。
コードスニペットは必要に応じて提供してください。
```

---

## ?? 補足情報

### 現在の実装状況（Phase 6 - Step 1完了）

**完了済み機能:**
- ? DiscID計算ロジック（MusicBrainz仕様準拠）
- ? MusicBrainz API接続（Named Client）
- ? SSL/TLS 1.2/1.3強制設定
- ? User-Agent設定（実在の連絡先）
- ? Rate Limiting（Singleton、1秒/リクエスト）
- ? メタデータ取得（Release、Recording情報）
- ? UI統合（AlbumDisplayText表示）
- ? XAMLバインディング修正

**使用技術:**
- .NET 10
- WinUI 3 (Windows App SDK 1.8)
- CommunityToolkit.Mvvm 8.3.2
- TagLibSharp 2.3.0（これから追加）

---

### 未実装機能（Phase 6 - Step 3以降）

**Step 3: Cover Art取得・埋め込み**
- MusicBrainz Cover Art Archive API連携
- ジャケット画像ダウンロード
- ID3v2 APIC/Vorbis Comment METADATA_BLOCK_PICTURE

**Step 4: メタデータ編集UI**
- メタデータ編集画面
- MusicBrainz手動検索
- タグ手動編集

**Step 5: AccurateRip検証**
- AccurateRipデータベース照合
- チェックサム計算
- 信頼度（Confidence）表示

**Step 6: ファイル追跡機能**
- UUIDベースのライブラリスキャン
- 移動・リネーム検出
- データベース自動更新

---

### プロジェクト構造

```
ArchiveOne/
├── ArchiveOne.Domain/              # ドメイン層
│   ├── Entities/                   # エンティティ
│   │   ├── Track.cs
│   │   ├── Disc.cs
│   │   ├── TrackMetadata.cs        # メタデータ
│   │   └── Release.cs
│   └── Services/
│       └── DiscIdCalculator.cs     # DiscID計算
│
├── ArchiveOne.Application/         # アプリケーション層
│   ├── Interfaces/                 # インターフェース
│   │   ├── IEncoder.cs
│   │   ├── ITagWriter.cs           # ← Step 2.1で追加
│   │   └── IMusicBrainzClient.cs
│   └── Services/                   # サービス
│       ├── IFileNamingService.cs   # ← Step 2.0で追加
│       ├── FileNamingService.cs    # ← Step 2.0で追加
│       ├── MetadataService.cs
│       ├── RippingPipeline.cs      # ← Step 2.3で拡張
│       └── SecureRipperService.cs
│
├── ArchiveOne.Infrastructure/      # インフラ層
│   ├── Metadata/
│   │   ├── MusicBrainzClient.cs
│   │   └── TagLibWriter.cs         # ← Step 2.1で追加
│   ├── Encoders/
│   │   ├── WavEncoder.cs
│   │   ├── FlacEncoder.cs
│   │   └── Mp3Encoder.cs
│   └── Hardware/
│       └── WindowsCdDriveAdapter.cs
│
├── ArchiveOne.Presentation/        # プレゼンテーション層
│   ├── ViewModels/
│   │   ├── MainViewModel.cs        # ← Step 2.3で拡張
│   │   ├── TrackViewModel.cs       # ← Step 2.0で拡張
│   │   └── CdRipperViewModel.cs
│   ├── Views/
│   │   └── CdRipperView.xaml
│   └── App.xaml.cs                 # DI設定
│
├── ArchiveOne.Tests/               # テストプロジェクト
│   ├── Application/Services/
│   │   ├── FileNamingServiceTests.cs  # ← Step 2.0で追加
│   │   └── RippingPipelineTests.cs
│   └── Infrastructure/Metadata/
│       └── TagLibWriterTests.cs       # ← Step 2.1で追加
│
└── docs/
    ├── PLAN.md
    ├── REQUIREMENTS.md
    └── PHASE6_STEP2_PLAN.md        # ← このファイル
```

---

### 重要な注意事項

1. **既存コードへの影響**
   - MainViewModel.cs の StartRipAsync() メソッドを変更
   - RippingPipeline.cs のコンストラクタとメソッドを拡張
   - 既存のリッピング機能に影響がないよう注意

2. **テストの重要性**
   - タグ書き込みは破壊的操作
   - 十分なテストを実施してから統合
   - テストファイルはGit管理外に配置

3. **エンコーディング**
   - UTF-8を使用
   - 日本語ファイル名・タグに対応
   - Windows/Linux互換性を考慮

4. **パフォーマンス**
   - タグ書き込みは数ミリ秒
   - リッピング全体への影響は軽微
   - UIフリーズに注意

---

## ?? 参考資料

### MusicBrainz
- 公式ドキュメント: https://musicbrainz.org/doc/MusicBrainz_Documentation
- DiscID仕様: https://musicbrainz.org/doc/Disc_ID_Calculation
- API仕様: https://musicbrainz.org/doc/MusicBrainz_API

### TagLibSharp
- GitHubリポジトリ: https://github.com/mono/taglib-sharp
- ドキュメント: https://github.com/mono/taglib-sharp/tree/main/docs
- サンプルコード: https://github.com/mono/taglib-sharp/tree/main/examples

### ID3v2仕様
- ID3v2.4.0: https://id3.org/id3v2.4.0-structure
- TXXX Frame: https://id3.org/id3v2.4.0-frames

### Vorbis Comment
- 仕様: https://www.xiph.org/vorbis/doc/v-comment.html

---

**このドキュメントを次のチャットの冒頭で参照してください。**
**実装中に疑問があれば、このドキュメントに戻って確認してください。**

**Good Luck! ??**
