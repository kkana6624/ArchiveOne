# ArchiveOne 実装計画書 (Implementation Plan)

## プロジェクトフェーズ概要
開発プロセスは「アウトサイドイン（外側から）」および「ボトムアップ」を組み合わせ、ハードウェアへの依存を最小限に抑えながら進めます。

---

## Phase 0: ソリューション構築とアーキテクチャの定義
**目標:** Clean Architectureに基づいたプロジェクト構造を確立し、開発の土台を作る。

1.  **プロジェクト作成 (.NET 10)**
    * `ArchiveOne.sln`
        * `ArchiveOne.Domain` (Class Library / 依存なし) - コアロジック
        * `ArchiveOne.Application` (Class Library / Domainを参照) - ユースケース
        * `ArchiveOne.Infrastructure` (Class Library / Applicationを参照) - 実装詳細
        * `ArchiveOne.Presentation` (WinUI 3 App / 全層を統合) - UI
        * `ArchiveOne.Tests` (xUnit Test Project / 全層を参照) - テスト
2.  **Result型の導入 (Functional Core)**
    * Domain層に `Result<T>`, `Error` クラスを定義。
    * 成功/失敗を型システムで表現し、例外への依存を排除する。

---

## Phase 1: ドメインモデルと「仮想ドライブ」の定義 (TDD Start)
**目標:** 実機を使わずに、ドメインロジック（ディスク構造の定義など）をテスト済み状態で完成させる。

1.  **ドメイン定義**
    * `Disc`, `Track` レコード（不変オブジェクト）の定義。
    * 純粋関数（例：フレーム数から時間への変換）の実装と単体テスト。
2.  **インターフェース定義 (Port)**
    * Application層に `ICdDrive` インターフェースを定義。
        * `Task<Result<Disc>> ReadTocAsync();`
3.  **ユースケース実装**
    * `LoadDiscUseCase` の作成。
    * **Test:** Mockドライブが正常なTOCを返した場合の `Disc` 生成検証。
    * **Test:** Mockドライブが「No Disc」エラーを返した場合の `Result.Failure` 検証。

---

## Phase 2: リッピング・コアの実装 (PoC)
**目標:** 実際にCDドライブを制御し、TOC（目次）と音声データを吸い出せることを技術的に証明する。

1.  **Windows CD-ROM APIの統合**
    * Infrastructure層にP/Invoke経由でWindows IOCTL APIを統合。
    * `WindowsCdDriveAdapter` クラスを作成し、`ICdDrive` を実装。
    * Native層（`NativeMethods.cs`, `CdromTocStructures.cs`）の実装。
2.  **技術検証 (Spike)**
    * 手動テストから実機のCDドライブ一覧が取得できるか確認。
    * TOCの読み取りが正しく行えるか確認。
3.  **実装方式の選定理由**
    * CUETools.NETが公式NuGetに存在しないため、Windows標準APIを採用。
    * .NET 10の`LibraryImport`属性でネイティブ相互運用を実現。
    * 外部依存ゼロで長期保守性を確保。

---

## Phase 3: セキュア読み取りとエラーハンドリング
**目標:** 傷ついたディスクを想定し、読み取りリトライやエラー訂正ロジックが正しく動作するか検証する。

1.  **読み取りメソッドの拡張**
    * `ICdDrive` に `ReadSectorAsync(int sector)` を追加。
2.  **リトライロジック (Service)**
    * Application層に `SecureRipperService` を実装。
    * **Test:** Mockドライブが「1回目エラー、2回目成功」を返した場合の復帰ロジック検証。
    * **Test:** 規定回数エラーが続いた場合の「バーストモード」や「中止」の判断ロジック検証。

---

## Phase 4: パイプラインと並列エンコード
**目標:** 「読み取り」と「書き出し」を分離し、並列処理を実現する。

1.  **パイプライン基盤**
    * `System.Threading.Channels` を用いた `RippingPipeline` クラスの実装。
    * Producer（読み取り）とConsumer（エンコード）の非同期結合。
2.  **エンコーダー抽象化**
    * `IEncoder` インターフェースの定義。
    * `WavEncoder` (FileStream) の実装。
3.  **結合テスト**
    * 仮想PCMデータをパイプラインに流し込み、Encoderがファイルを出力することを確認するテスト。

---

## Phase 5: WinUI 3 統合 (MVP)
**目標:** ロジックをGUIに接続し、アプリケーションとして動作させる。

1.  **ViewModel構築**
    * `MainViewModel` の作成。`LoadDiscUseCase` 等をDIで注入。
    * ReactiveProperty / ObservableProperty による状態管理。
2.  **UI実装**
    * ドライブ選択コンボボックス。
    * トラックリスト (DataGrid)。
    * リッピング進捗バーとセクターマップ描画。

---

## Phase 6: メタデータとUUID永続化
**目標:** タグ情報の自動取得と、ファイル移動に耐えるID埋め込みの実装。

1.  **Metadata Provider**
    * `IMetadataProvider` 定義とMusicBrainz APIの実装。
2.  **UUID Anchor**
    * `TagLib#` を用いたタグ書き込みアダプターの実装。
    * リッピング完了時にUUIDを発行し、ファイルへ埋め込むフローの確立。

---

## Day 1 Action Items (初手のタスク)
1. Visual Studio で `ArchiveOne` ソリューションを作成する。
2. 4つのプロジェクトレイヤー (`Domain`, `Application`, `Infrastructure`, `Presentation`) を作成し、参照関係を設定する。
3. xUnitテストプロジェクトを追加する。
4. `Disc` レコードを定義し、最初のテストケース（TotalTime計算など）をGreenにする。