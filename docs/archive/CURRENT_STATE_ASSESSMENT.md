# ArchiveOne 現状調査

> **凍結済みスナップショット（アーカイブ）**: この文書は2026-11-18時点（`cefdaf2`）の調査記録で、以後は更新しない。一部の記述は後の修正で途中まで書き換えられているが、解決済みの問題や削除済みファイル（`FlacEncoderStream.cs`、`Mp3EncoderStream.cs`、`C2RippingStrategy.cs`など）への参照が残っている。現在の状況は[STATUS.md](../STATUS.md)を参照すること。

この文書はUI再設計前のスナップショットです。変更後の設計・実装・検証は[UI再設計](../UI_REDESIGN.md)と[ADR 002](../adr/002-winui3-ui-redesign.md)を参照してください。

調査日: 2026-11-18

対象: `cefdaf2`（調査開始時のHEAD）

方法: 設計・ADRとコードの照合、3つのサブエージェントによる分担調査、ビルド・既存テスト実行。

## 1. 結論

ArchiveOneにはClean Architectureの層構造、CD読み取り、複数形式へのストリーミングエンコード、MusicBrainz・タグ・DBの個別実装がある。ただし、製品の中心価値である「正確に読み取った音源を、メタデータとUUID付きで安全に保存・追跡する」処理は完成していない。

特に、既存ファイルを失う保存処理、失敗時に終了できないパイプライン、欠落したPCMを成功とする処理を優先して扱う必要がある。現状の「Secure」「完了」「テスト済み」というドキュメント上の表現は、現在の実装保証より強い。

この調査ではアプリケーションコード・既存テスト・既存設計資料を変更していない。本報告だけを追加した。

## 2. 現在の構成と実行経路

| プロジェクト | 役割・確認状況 |
|---|---|
| ArchiveOne.Domain | Disc/Track/metadata/進捗/Resultなど。外部パッケージへの依存なし |
| ArchiveOne.Application | UseCase、読み取り戦略、パイプライン、metadata生成、外部機能のinterface |
| ArchiveOne.Infrastructure | Windows IOCTL、WAV/FLAC/MP3、MusicBrainz、TagLib、EF Core SQLite |
| ArchiveOne.Presentation | WinUI 3、CommunityToolkit.Mvvm、DI構成 |
| ArchiveOne.ConsoleApp | 実機でのWAV取り込み確認用アプリ。GUIとは別に処理を組み立てる |
| ArchiveOne.Tests | xUnit/NSubstitute/FluentAssertions。Domain/Application/Infrastructureと手動実機テスト |
| ArchiveOne.EncoderVerification | 一括エンコード検証用。ソリューションには含まれない |

基本ターゲットは.NET 10、GUIはWindows x64。SDKを固定するglobal.json、CIワークフロー、依存lockファイルはリポジトリ内に見当たらない。今回の環境ではSDK 11.0.100が選択された。

通常のGUI取り込み経路:

```text
CdRipperViewModel
  → IRipDiscUseCase / RipDiscUseCase
    → SecureRipperService → MultiReadRippingStrategy
      → WindowsCdDriveAdapter → WindowsCdRomInterop → Windows IOCTL
    → RippingPipeline → エンコーダ別Channel → IEncoderStream
      → WavEncoderStream / ExternalProcessEncoderStream（FLAC・MP3共通）
```

MusicBrainz検索とTrackViewModelへのmetadata反映は別経路で存在するが、そのmetadataは上記UseCaseに渡らない。タグの読み書きはMetadata.TagLibWriter（唯一のITagWriter実装）に一本化した。LibraryScanner/DbContextもGUI・Consoleの通常経路に接続されていない。

## 3. 機能の実態

「コードあり」は利用者の操作で完結することや、実機で正しさを確認済みであることを意味しない。

| 機能 | コード・接続の状況 | 今回確認できた限界 |
|---|---|---|
| ドライブ検出・TOC | GUIとConsoleから利用 | 実機確認は未実施。不正TOCを補完・除外する処理あり |
| CDからPCM読み取り | 通常経路に接続 | 正常readは1回のみ。複数読み取りの比較なし |
| C2 | interface/strategyあり | adapterは非対応固定、strategyは未実装 |
| AccurateRip・offset・gap | 現行取り込み経路で実装を確認できず | 詳細要件ではMustを含む |
| WAV/FLAC/MP3同時出力 | ストリーミング経路あり | 失敗時停止と出力サイズ検証に問題。実エンコーダでの今回の検証なし |
| MusicBrainz | GUI検索に接続 | 複数枚組のmedium選択がない |
| metadata/UUID埋め込み | 個別実装・テストあり | GUIの取り込み処理へ未接続 |
| ライブラリDB・scan | EF Core/Scannerと単体テストあり | 製品経路に未接続。移動後のUUID探索はstub |
| 安全な保存 | 最終パスへ直接書く | 一時保存・検証後の確定処理なし |

## 4. 優先して対処すべき問題

以下の経路は静的に確認した。実CDを使った再現は行っていない。

### A. 既存音源の上書き・削除（最優先）

GUI既定出力は共通のMusic/ArchiveOne。UseCaseはアルバムごとの区別なくTrack01.wav等の固定名を生成する。WAVのFileMode.Create、FLACの--forceにより既存ファイルを上書きする。さらに失敗・キャンセル時は、今回作成したファイルかを区別せず対象パスを削除する。エンコーダの開始に失敗して既存ファイルが残っている場合でも削除対象になる。

根拠:

- `ArchiveOne.Presentation/ViewModels/CdRipperViewModel.cs:74`
- `ArchiveOne.Application/UseCases/RipDiscUseCase.cs:80`、`:111`、`:141`
- `ArchiveOne.Infrastructure/Encoders/WavEncoderStream.cs:56`
- `ArchiveOne.Infrastructure/Encoders/FlacEncoderStream.cs:281`
- `ArchiveOne.Tests/Application/UseCases/RipDiscUseCaseTests.cs:154`以降は、開始失敗時の対象ファイル削除を期待している。

詳細要件の「一時ファイルから完了時rename」と不一致。保存の所有権、衝突時の挙動、確定条件を先に定義する必要がある。

### B. エンコーダ失敗時に処理が終了しない経路（最優先）

consumerはWriteAsync失敗時に受信を止めてResultを返すが、producerを停止させない。producerがそのconsumer用Channelへ10チャンク以上書こうとすると空きを待ち続ける。呼び出し元はconsumerの結果より先にproducerをawaitするため、外部キャンセルがない限り失敗を返せなくなる条件がある。

根拠: `ArchiveOne.Application/Services/RippingPipeline.cs:62`、`:111`、`:204`、`:252`。

またproducer例外時はconsumer完了を待つ前にfinallyでstreamをDisposeするため、書き込みとの競合が起こりうる（同`:111`、`:140`、`:213`）。

### C. 欠落したPCMを成功として保存する経路（最優先）

Interopは要求より短いreadを短縮bufferの成功値として返す。SecureRipperServiceはサイズ不一致を警告するだけで、要求セクター数の分だけ次へ進む。WAVの完了処理もサイズ不一致を警告するだけで成功する。したがってI/Oが短い成功結果を返した場合、音声の欠落を保存失敗として扱わない。

根拠: `ArchiveOne.Infrastructure/Hardware/WindowsCdRomInterop.cs:174`、`ArchiveOne.Application/Services/SecureRipperService.cs:161`、`:175`、`:190`、`ArchiveOne.Infrastructure/Encoders/WavEncoderStream.cs:155`。

### D. セキュア読み取りの成立条件を満たしていない（高）

MultiReadRippingStrategyは正常なreadを1回で返す。比較・多数決・cache回避等の検証処理はない。異常時は小分けで読み直すが、MaxRetries/RetryDelayMsは利用されない。error/retryの進捗値も更新されず0のまま。C2は非対応固定で、対応trueの場合に選ぶstrategyも未実装エラーを返す。

根拠: `ArchiveOne.Application/Services/RippingStrategies/MultiReadRippingStrategy.cs:30`、`:46`、`ArchiveOne.Application/Services/RippingStrategies/C2RippingStrategy.cs:21`、`ArchiveOne.Infrastructure/Hardware/WindowsCdDriveAdapter.cs:108`、`ArchiveOne.Application/Services/SecureRipperService.cs:136`、`:199`。

「APIが読めた」と「音声が正しい」を区別する検証が必要。現在のコードをセキュア読み取り完了として扱えない。

### E. metadata・UUID・DBの統合が未完了（高）

GUIはmetadataをTrackViewModelへ設定するが、取り込み時にはTrackだけを取り出して渡す。RipDiscUseCaseは任意のITagWriterとトラック別metadataを受け取れる（`ArchiveOne.Application/UseCases/RipDiscUseCase.cs:25`）。LibraryScanner/DbContextのDI登録や利用経路もない。UUIDによる移動ファイル探索は常にnullを返す。

根拠: `ArchiveOne.Presentation/ViewModels/CdRipperViewModel.cs:334`、`:517`、`ArchiveOne.Application/UseCases/RipDiscUseCase.cs:12`、`:32`、`ArchiveOne.Presentation/App.xaml.cs:66`、`ArchiveOne.Infrastructure/Library/LibraryScanner.cs:360`。

### F. 同じ役割の実装が重複し、契約が不一致（高）

（解消済み）MusicBrainzClientはInfrastructure.MetadataとInfrastructure.MusicBrainzにあったが、未使用のInfrastructure.MusicBrainz側を削除し、レート制限・ISRC・部分日付の処理をMetadata側に移して一本化した。（解消済み）タグもMetadata.TagLibWriterとTagging.TagLibTagWriterに分かれていたが、未登録のTagging.TagLibTagWriterを削除し、バーコード・カタログ番号・レーベル・MusicBrainzアーティストIDの書き込みをTagLibWriterへ移した。

UUIDキーはARCHIVEONE_UUIDに統一した。UUIDがない（または解釈できない）ファイルの読み取りは、Guid.Emptyで成功せず`ErrorCodes.NoArchiveOneId`で失敗する（ITagWriterのXMLドキュメントに契約を明記）。LibraryScannerはこの定数でUUIDなしファイルを数え、Guid.Emptyでの登録・ID衝突は起こらない。

根拠: `ArchiveOne.Presentation/App.xaml.cs:32`、`ArchiveOne.Application/Interfaces/ITagWriter.cs:20`、`ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs:154`、`ArchiveOne.Infrastructure/Library/LibraryScanner.cs:286`。

### G. 複数枚組と読み込み失敗後の画面状態（高）

MusicBrainzの全mediaのtracksを連結し、対象DiscIDのmediumを選んでいない。metadata生成はその先頭から添字で対応するため、Disc2にDisc1の曲情報が付く条件がある。曲別artistも適用されない。

根拠: `ArchiveOne.Infrastructure/Metadata/MusicBrainzClient.cs:340`、`:398`、`ArchiveOne.Application/Services/MetadataService.cs:59`、`:74`。

GUIで同一ドライブのディスクを交換し、ディスクなし/TOC失敗となっても、以前のLoadedDisc/Tracksをクリアしない。以前のTOCを使って取り込みを開始できる状態が残る。

根拠: `ArchiveOne.Presentation/ViewModels/CdRipperViewModel.cs:199`、`:431`。

## 5. その他の構造上の負債

- GUIのディスク読み込みはWindowsCdDriveAdapterを直接生成し、LoadDiscUseCaseを通らない（LoadDiscUseCaseはどこからも使われていなかったため、後に削除した）。一方、取り込みはfactoryとUseCaseを通る。処理経路の整理が途中（CdRipperViewModel.cs:197、RipDiscUseCase.cs:52）。adapterのDisposeは現在フラグ更新のみで、実handleは各操作で開閉するため、この直接生成をそのまま実handle漏れとは判断しない。
- Metadata画面は実CDではなくダミーTrackを生成し、選択情報を取り込み画面へ適用する経路がない（MetadataViewModel.cs:149、:187、CdRipperViewModel.cs:497）。
- Track.Createで検証してもpublic initとdefault構築で回避できる。DiscとResultも同様に整合しない値を構築できる。「不正状態を表現できない」というREFACTORING_PLANの説明には達していない（Track.cs:15、Disc.cs:13、Result.cs:11、:80）。
- エンコーダは一括版とstream版で外部process管理が分かれる。stderrを終了前に排出しないstream実装は、大量診断出力時に詰まるリスクがある。一括版の監視開始タイミングにも問題がある（FlacEncoderStream.cs:69、:169、Mp3EncoderStream.cs:70、:169、ExternalProcessEncoder.cs:75、:142）。通常条件での再現は未実施。
- TOC情報不足時に終端をstartFrame+1000と推定し、不正Trackを除外する。誤った境界を拒否する方針が必要（WindowsCdRomInterop.cs:213）。
- RippingConfigurationの0以下のチャンク数に対する検証がなく、非前進ループになる条件がある。現GUIは既定値を使うため潜在問題（RippingConfiguration.cs、SecureRipperService.cs:142）。

## 6. 設計・ADRと記録の信頼性

設計の中心はClean Architecture、機器の抽象化、読み取りとエンコードの分離、「Anchor & Embed」によるファイルUUIDとDBの対応である（ARCHITECTURE.md:8、:48、:93、:201）。層分割自体は実装に残っており、全面的に捨てる根拠はない。

ADRは1件のみ。Windows IOCTL/PInvoke採用とC2/AccurateRip自作を決めている（adr/001-cd-ripping-library-selection.md:79）。同ADR:149はC2実装の難しさを選定見直しの条件としている。未実装の現状を踏まえて、採用判断の再評価を新しいADRで記録する余地がある。代替技術の現状比較は今回の調査対象外。

| 不一致 | 根拠 |
|---|---|
| C2実装済みの記述とstubが併存 | REQUIREMENTS.md:51、PROJECT_STATUS.md:26、C2RippingStrategy.cs:21 |
| AccurateRip/offset/gapのMustが後の資料で緩和・先送り | DETAILEDREQUIREMENTSSPECIFICATION.md:20、PHASE3_COMPLETION_AND_HANDOVER.md:14、PLAN.md:168、:231 |
| Phase7が「製品化」と「エンコーダ/UI拡張」の両方を指す | PLAN.md:178、phase7/PHASE7_IMPLEMENTATION_PLAN.md:11 |
| 基本資料はPhase6未実装のまま、コードには各部品が存在 | ARCHITECTURE.md:362、PROJECT_STATUS.md:56、PLAN.md:209 |
| 一時保存、埋め込みCUE、検証ログ等の要件が通常経路で未達 | DETAILEDREQUIREMENTSSPECIFICATION.md:36、:57、:58 |
| coverage完了の記述に現在の計測条件・成果物参照がない | ARCHITECTURE.md:314 |

日本語資料にはUTF-8とCP932が混在する。単一の文字コード指定では文字化けするため、内容調査では読み分けた。今回は既存資料の一括変換はしていない。

## 7. ビルド・自動テストの確認

依存パッケージ復元後、次を実行した。

```powershell
dotnet build ArchiveOne.sln --no-restore --verbosity quiet
dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --no-restore --filter 'FullyQualifiedName!~ArchiveOne.Tests.Manual&FullyQualifiedName!~ArchiveOne.Tests.Integration' --logger 'trx;LogFileName=baseline.trx' --results-directory artifacts/assessment --verbosity quiet
```

| 確認 | 結果 |
|---|---|
| ソリューションビルド（WinUIを含む） | 成功、0 error / 18 warning |
| 実機・通信依存を除外したテスト | 235件: 成功233 / 失敗2 / skip0 |
| 進捗テスト失敗の個別再実行 | 成功。非決定的な失敗として記録 |
| 実CD・傷ディスク・実encoder出力の検証 | 未実施 |
| GUIの操作確認・ネットワーク統合試験 | 未実施 |

失敗の内訳:

1. SecureRipperServiceTests.ReadTrackSecurelyAsync_ShouldReportProgress: 期待した2件以上に対して1件。実装には初期Reportも存在する。Progressの非同期callbackと50ms待機/List収集に依存するテストで、個別再実行は成功。欠陥の箇所は断定せず、不安定な検証として扱う。
2. MusicBrainzClientBasicTests.Constructor_ShouldSetCorrectUserAgent: コンストラクタでUser-Agent設定を期待するが、実装はDI側設定に移行している。GUIのDIには設定があり、この失敗だけでGUIのHTTPヘッダ欠落とは判断しない。テストと現在の責務が不一致。

成果物は `artifacts/assessment/baseline.trx` と `progress-recheck.trx`。ビルド/テストのログはルートの `artifacts-build-output.log`、`artifacts-test-output.log`（いずれもgitignore対象）。

NuGetはSQLitePCLRaw.lib.e_sqlite3 2.1.11、System.Security.Cryptography.Pkcs 9.0.0、System.Security.Cryptography.Xml 9.0.0等に脆弱性警告を出した。後二者はInfrastructureのDesign関連を含む解決済み依存に現れる。配布物への包含・到達可能性は未評価であり、runtime脆弱性と一括断定しない。一部に監査情報取得失敗NU1900も残ったため、完全な監査ではない。

テストの成功件数だけでは主要リスクを除外できない。RippingPipelineTestsは実装が使うStreamTrackSecurelyAsyncではなく旧ReadTrackSecurelyAsyncをmockする箇所があり、成功テストもPCM内容・量の一致を確認していない（RippingPipelineTests.cs:119、:186、:350）。既存ファイル削除を正解とするテストもある。Presentationはテストプロジェクトから参照されておらず、画面状態やUI統合の自動検証も不足する。

## 8. 次の改善の順序

1. **保存の安全性**: 衝突方針、一時ファイル、今回作った出力の所有権、検証後の確定を定義。開始失敗・再試行・キャンセルでも既存ファイルを保持する回帰テストを先に置く。
2. **パイプラインの終了保証**: producer/consumerのいずれの失敗でも全体を停止し、全task終了後に破棄する。実ストリーミングAPIで長い入力・途中エラー・キャンセルを検証する。
3. **読み取りの正確性**: PCMバイト数の厳密な検証、TOC不正の拒否、セキュア読み取りの合格条件を定義。C2/比較読取/AccurateRip/offsetの採用範囲と技術選定をADRに残す。
4. **metadataから保存までの統合**: 対象mediumと曲の対応、UUID形式/欠落時契約、UseCase入力を統一し、タグ付きファイルのread-backまで検証。その後DB・scanを接続する。
5. **継続検証と資料の整理**: 重複実装の統合、SDK/依存/CIの整備、不安定・陳腐化テストの修正。フェーズ率の代わりに「実装あり・UI接続済み・自動検証済み・実機検証済み」を記録する。

まず上記1〜3に範囲を絞り、データ保護と音声の正確性を確認できる状態を作ることを推奨する。画面の拡張や大規模な再構成は、その後に判断する。
