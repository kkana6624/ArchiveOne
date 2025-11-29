# ArchiveOne 実装計画書 (Implementation Plan)

**最終更新:** 2025年1月  
**現在のフェーズ:** Phase 5完了・Phase 6準備中

---

## プロジェクトフェーズ概要
開発プロセスは「アウトサイドイン（外側から）」および「ボトムアップ」を組み合わせ、ハードウェアへの依存を最小限に抑えながら進めます。

---

## Phase 0: ソリューション構築とアーキテクチャの定義 ✅ 完了

**目標:** Clean Architectureに基づいたプロジェクト構造を確立し、開発の土台を作る。

1.  **プロジェクト作成 (.NET 10)** ✅
    * `ArchiveOne.sln`
        * `ArchiveOne.Domain` (Class Library / 依存なし) - コアロジック
        * `ArchiveOne.Application` (Class Library / Domainを参照) - ユースケース
        * `ArchiveOne.Infrastructure` (Class Library / Applicationを参照) - 実装詳細
        * `ArchiveOne.Presentation` (WinUI 3 App / 全層を統合) - UI
        * `ArchiveOne.ConsoleApp` (Console App / PoC・デバッグ用)
        * `ArchiveOne.Tests` (xUnit Test Project / 全層を参照) - テスト
2.  **Result型の導入 (Functional Core)** ✅
    * Domain層に `Result<T>`, `Error` structを定義。
    * 成功/失敗を型システムで表現し、例外への依存を排除する。

---

## Phase 1: ドメインモデルと「仮想ドライブ」の定義 (TDD Start) ✅ 完了

**目標:** 実機を使わずに、ドメインロジック（ディスク構造の定義など）をテスト済み状態で完成させる。

1.  **ドメイン定義** ✅
    * `Disc`, `Track` record（不変オブジェクト）の定義。
    * `TrackType` enum（Audio/Data）の定義。
    * 純粋関数（例：フレーム数から時間への変換）の実装と単体テスト。
2.  **インターフェース定義 (Port)** ✅
    * Application層に `ICdDrive` インターフェースを定義。
        * `Task<Result<Disc>> ReadTocAsync();`
        * `Task<Result<byte[]>> ReadSectorsAsync(int startSector, int sectorCount);`
        * `Task<bool> SupportsC2Async();`
3.  **ユースケース実装** ✅
    * `LoadDiscUseCase` の作成（現在は直接ViewModelから呼ばれている）。
    * **Test:** ✅ Mockドライブが正常なTOCを返した場合の `Disc` 生成検証。
    * **Test:** ✅ Mockドライブが「No Disc」エラーを返した場合の `Result.Failure` 検証。

---

## Phase 2: リッピング・コアの実装 (PoC) ✅ 完了

**目標:** 実際にCDドライブを制御し、TOC（目次）と音声データを吸い出せることを技術的に証明する。

1.  **Windows CD-ROM APIの統合** ✅
    * Infrastructure層にP/Invoke経由でWindows IOCTL APIを統合。
    * `WindowsCdDriveAdapter` クラスを作成し、`ICdDrive` を実装。
    * Native層（`NativeMethods.cs`, `CdromTocStructures.cs`）の実装。
    * `SafeDriveHandle`によるリソース管理。
2.  **ドライブ検出サービス** ✅
    * `WindowsDriveDetectionService` 実装。
    * `IDriveDetectionService` インターフェース定義。
3.  **技術検証 (Spike)** ✅
    * ConsoleAppから実機のCDドライブ一覧が取得できることを確認。
    * TOCの読み取りが正しく行えることを確認。
4.  **実装方式の選定理由** ✅
    * CUETools.NETが公式NuGetに存在しないため、Windows標準APIを採用。
    * .NET 10の`LibraryImport`属性でネイティブ相互運用を実現。
    * 外部依存ゼロで長期保守性を確保。

---

## Phase 3: セキュア読み取りとエラーハンドリング ✅ 完了

**目標:** 傷ついたディスクを想定し、読み取りリトライやエラー訂正ロジックが正しく動作するか検証する。

1.  **読み取りメソッドの拡張** ✅
    * `ICdDrive` に `ReadSectorsAsync(int startSector, int sectorCount)` を実装。
2.  **リトライロジック (Service)** ✅
    * Application層に `SecureRipperService` を実装。
    * リトライ回数・戦略の設定。
    * **Test:** ✅ Mockドライブが「1回目エラー、2回目成功」を返した場合の復帰ロジック検証。
    * **Test:** ✅ 規定回数エラーが続いた場合のエラー報告ロジック検証。

---

## Phase 4: パイプラインと並列エンコード ✅ 完了

**目標:** 「読み取り」と「書き出し」を分離し、並列処理を実現する。

1.  **パイプライン基盤** ✅
    * `RippingPipeline` クラスの実装。
    * Producer（SecureRipperService）とConsumer（Encoders）の非同期結合。
    * 進捗報告機能（`PipelineProgress`）の実装。
2.  **エンコーダー抽象化** ✅
    * `IEncoder` インターフェースの定義。
    * `WavEncoder` 実装（.NET FileStream使用）。
    * `FlacEncoder` 実装（libFLAC 1.4.3使用、圧縮レベル・検証オプション対応）。
    * `Mp3Encoder` 実装（LAME 3.100使用、VBR/CBR/ABR対応）。
3.  **並列エンコード** ✅
    * 1つのPCMストリームから複数エンコーダーへ並列出力。
    * エンコーダー毎の進捗追跡。
4.  **結合テスト** ✅
    * 実際のCDから読み取り、複数フォーマットへ同時エンコード成功を確認。

---

## Phase 5: WinUI 3 統合 (MVP) ✅ 完了

**目標:** ロジックをGUIに接続し、アプリケーションとして動作させる。

1.  **プロジェクトセットアップ** ✅
    * WinUI 3プロジェクト作成。
    * NuGetパッケージ追加（CommunityToolkit.Mvvm, Microsoft.Extensions.*）。
    * DI統合（`App.xaml.cs`内でServiceCollection設定）。
2.  **ViewModel構築** ✅
    * `MainViewModel` の作成。`LoadDiscUseCase` 等を直接または間接的に使用。
    * CommunityToolkit.Mvvmの`ObservableProperty` / `RelayCommand` による状態管理。
    * `TrackViewModel` 作成（トラック単位の状態管理）。
    * `EncoderConfigViewModel` 作成（エンコーダー設定管理）。
3.  **UI実装** ✅
    * `MainWindow.xaml` 設計・実装。
    * ドライブ選択ComboBox。
    * トラックリストListView（チェックボックス付き）。
    * 出力ディレクトリ選択。
    * エンコーダー設定パネル（展開/折りたたみ可能）。
    * リッピング進捗バー（全体・エンコーダー毎）。
    * ステータス表示。
    * キャンセルボタン。
4.  **機能実装** ✅
    * ドライブ検出機能。
    * ディスク読み込み機能。
    * トラック選択（一括選択/解除）。
    * リッピング開始/キャンセル。
    * リアルタイム進捗更新。

---

## Phase 6: メタデータとUUID永続化 🚧 計画中

**目標:** タグ情報の自動取得と、ファイル移動に耐えるID埋め込みの実装。

### Step 6.1: MusicBrainz統合
1.  **DiscID計算**
    * TOCからMusicBrainz DiscIDを計算するロジック実装。
2.  **MusicBrainz APIクライアント**
    * `IMusicBrainzClient` インターフェース定義。
    * HTTPクライアント実装（.NET HttpClient使用）。
    * Rate limiting対応。
3.  **メタデータ取得**
    * DiscID検索でリリース情報取得。
    * アーティスト・アルバム・トラック名取得。
    * Cover Art Archive統合（ジャケット画像取得）。

### Step 6.2: タグ書き込み
1.  **TagLib# 統合**
    * NuGetパッケージ追加。
    * ID3v2タグ書き込み（MP3）。
    * Vorbis Commentタグ書き込み（FLAC）。
    * Infoタグ書き込み（WAV - RIFF INFO）。
2.  **UUID Anchor システム**
    * リッピング時に各トラックへGuid発行。
    * カスタムタグフィールドへUUID埋め込み（`ARCHIVEONE_UUID`）。
3.  **UI統合**
    * メタデータ編集画面追加。
    * 自動検索・手動編集機能。

### Step 6.3: AccurateRip検証
1.  **AccurateRipデータベース照合**
    * DiscIDからAccurateRipサーバーへクエリ。
    * チェックサム計算と照合。
2.  **UI表示**
    * トラック毎の検証結果表示（Accurate / Inaccurate）。
    * 信頼度（Confidence値）表示。

---

## Phase 7: 完成とリリース 🚧 未着手

**目標:** プロダクション品質のアプリケーションとしてリリース。

1.  **テストとバグ修正**
    * 統合テスト。
    * エラーハンドリングの徹底。
    * エッジケースの対応。
2.  **ドキュメント**
    * ユーザーマニュアル作成。
    * トラブルシューティングガイド。
    * README更新。
3.  **インストーラー**
    * MSIXパッケージ作成。
    * または自己解凍型インストーラー。
4.  **GitHub Release**
    * バイナリ公開。
    * ライセンス設定（MIT予定）。

---

## 現在の実装状況サマリー

| フェーズ | ステータス | 完了率 |
|---------|----------|--------|
| Phase 0: アーキテクチャ | ✅ 完了 | 100% |
| Phase 1: ドメインモデル | ✅ 完了 | 100% |
| Phase 2: リッピングコア | ✅ 完了 | 100% |
| Phase 3: セキュアリッピング | ✅ 完了 | 100% |
| Phase 4: パイプライン・エンコード | ✅ 完了 | 100% |
| Phase 5: WinUI 3統合 | ✅ 完了 | 100% |
| Phase 6: メタデータ | 🚧 計画中 | 0% |
| Phase 7: リリース | 🚧 未着手 | 0% |

**全体進捗:** 約75%（コア機能完成、メタデータ機能待ち）

---

## 次のアクションアイテム

### 短期（Phase 6開始準備）
1. ✅ プロジェクト状況ドキュメント作成
2. ✅ 設計ドキュメント更新
3. 🔲 不要ファイルのクリーンアップ
4. 🔲 Phase 6詳細計画書作成
5. 🔲 MusicBrainz API調査・プロトタイピング

### 中期（Phase 6実装）
1. DiscID計算ロジック実装
2. MusicBrainzクライアント実装
3. TagLib#統合
4. メタデータUI実装

### 長期（Phase 7）
1. AccurateRip統合
2. 総合テスト
3. ドキュメント整備
4. リリース

---

**更新履歴:**

- 2025/01: Phase 5完了に伴い全面改訂
- 2024/12: Phase 4完了
- 2024/11: 初版作成