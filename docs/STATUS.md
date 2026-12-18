# ArchiveOne 現在の状況

最終確認: 2026-12-19（`origin/main` `d3d1d24`（PR #66のマージ後）と、その上のADR 003手順2〜4・手動テストの変更）

この文書は現在のコードを根拠にした状況一覧で、問題が解決・追加されるたびに更新する。2026-11-18時点の調査記録は[archive/CURRENT_STATE_ASSESSMENT.md](archive/CURRENT_STATE_ASSESSMENT.md)に凍結して残している（解決済みの問題や削除済みファイルへの参照を含むため、現状の判断には使わない）。

状態の意味:

- **解決済み**: コードとテストで対処を確認できたもの
- **未解決**: 問題が残っていると確認できたもの
- **判断待ち**: 残すか・作るか・接続するかの方針決定が必要なもの

根拠はリポジトリ内に実在するファイルのみを挙げる。

## 1. 現在の取り込み経路

```text
CdRipperViewModel
  → IRipDiscUseCase / RipDiscUseCase（一時ファイル → タグ書き込み → 確定名へ移動）
    → RippingPipeline（エンコーダ別Channel、最初の失敗で全体を停止）
      → SecureRipperService.StreamTrackSecurelyAsync → MultiReadRippingStrategy
        → WindowsCdDriveAdapter → WindowsCdRomInterop → Windows IOCTL
      → IEncoderStream: WavEncoderStream / ExternalProcessEncoderStream（FLAC・MP3）
  → ITagWriter: TagLibWriter
```

DIの構成は`ArchiveOne.Presentation/App.xaml.cs`。

## 2. 過去の調査で挙げた問題の現状

| 項目 | 状態 | 根拠 |
|---|---|---|
| 既存音源の上書き・削除 | 解決済み | 出力先は取り込みごとの新規フォルダ（`ArchiveOne.Presentation/ViewModels/CdRipperViewModel.cs`）。確定名が既にあれば失敗し、一時ファイル（`.NN-<guid>.ext`）に書いてから上書きなしで移動する（`ArchiveOne.Application/UseCases/RipDiscUseCase.cs`、`ArchiveOne.Infrastructure/Services/LocalFileStorageService.cs`）。削除対象は今回作った一時ファイルのみ。テスト: `ArchiveOne.Tests/Application/UseCases/ArchiveOutputTests.cs` |
| エンコーダ失敗時にパイプラインが終了しない | 解決済み | 各段の失敗で連結CancellationTokenSourceを取り消し、producer・consumerを全てjoinしてからstreamを破棄する（`ArchiveOne.Application/Services/RippingPipeline.cs`）。テスト: `ArchiveOne.Tests/Application/Services/RippingPipelineTests.cs`（チャネル容量超過時のエンコーダ失敗、producer失敗、ユーザーキャンセル） |
| 欠落したPCMを成功として保存 | 解決済み | Interopは短いreadを失敗にする（`ArchiveOne.Infrastructure/Hardware/WindowsCdRomInterop.cs`）。SecureRipperServiceはチャンク・合計バイト数の不一致で`SecureRipException`を投げる（`ArchiveOne.Application/Services/SecureRipperService.cs`）。テスト: `ArchiveOne.Tests/Application/Services/SecureRipperServiceTests.cs` |
| WAV完了時のサイズ不一致が警告のみ | 解決済み | `WavEncoderStream.CompleteAsync`は書き込み量と期待値が違えば`ErrorCodes.EncodingError`で失敗し、ヘッダーを確定しない（`ArchiveOne.Infrastructure/Encoders/WavEncoderStream.cs`）。失敗は`RippingPipeline`から`RipDiscUseCase`へ返り、一時ファイルは削除される。テスト: `ArchiveOne.Tests/Infrastructure/Encoders/WavEncoderStreamFailureTests.cs` |
| キャンセル時にエンコーダが部分出力を残す | 未解決 | stream経路の`WavEncoderStream`・`ExternalProcessEncoderStream`は、完了前の破棄やキャンセルで出力ファイルを削除しない（削除していた一括エンコード経路はPR #64で廃止）。製品経路では`RipDiscUseCase.DeleteIncompleteFilesAsync`が今回の一時ファイルを削除するため確定名には残らないが、エンコーダ単体での後始末は残件 |
| セキュア読み取り（比較読み・再試行・cache回避） | 解決済み | 同一内容が`RequiredMatches`回得られるまで読み、cache回避の空読み・`MaxRetries`・`RetryDelayMs`を使い、合わなければ`UnverifiableSector`で失敗する（`ArchiveOne.Application/Services/RippingStrategies/MultiReadRippingStrategy.cs`、`ArchiveOne.Domain/Common/RippingConfiguration.cs`）。テスト: `ArchiveOne.Tests/Application/Services/RippingStrategies/MultiReadRippingStrategyTests.cs` |
| 読み取り設定の不正値（0以下のチャンク数など） | 解決済み | `MultiReadRippingStrategy.ValidateConfiguration`が範囲外の値を拒否する |
| C2エラー検出 | 未解決 | ドライブは常に非対応を返し（`ArchiveOne.Infrastructure/Hardware/WindowsCdDriveAdapter.cs`の`SupportsC2Async`）、C2対応時もMultiReadを使う（`SecureRipperService.cs`）。未実装のC2戦略は削除済み |
| 読み取りoffset補正 | 解決済み（実機未確認） | ドライブごとに手入力したoffset（±2939、未設定と0を区別）を、セキュア読み取りの前に物理セクタ範囲へ反映する。隣接トラックは通常どおり2回一致で読み、音声領域外（下限は先頭が音声ならLBA 0、上限は`Disc.AudioLeadOutFrame`）はゼロで埋める（`ArchiveOne.Domain/Entities/OffsetReadContext.cs`、`TrackReadPlan.cs`、`ReadOffset.cs`、`ArchiveOne.Application/Services/SecureRipperService.cs`）。ドライブの機種は`IOCTL_STORAGE_QUERY_PROPERTY`で取得する（`ArchiveOne.Infrastructure/Hardware/StorageDeviceQuery.cs`）。設定画面にAccurateRipのドライブ一覧への案内がある。テスト: `ArchiveOne.Tests/Application/Services/SecureRipperServiceOffsetTests.cs`ほか。方針は[ADR 003](adr/003-read-offset-and-accuraterip.md) |
| AccurateRip照合 | 解決済み（実サーバー未接続） | v1/v2のCRCをパイプラインの消費者として計算し、トラックごとに一致・不一致・未照合（理由付き）と信頼度を`Result<RipDiscReport>`で返す（`ArchiveOne.Domain/Services/AccurateRip*.cs`、`ArchiveOne.Application/Services/RippingPipeline.cs`、`RipDiscUseCase.cs`）。照合結果にかかわらずファイルは確定し、不一致は画面で警告表示する。実サーバーへの接続はIllustrateの許可が出るまで既定でオフ（settings.jsonの`AccurateRipEnabled`、UIなし）。先頭がデータトラックのディスクとoffset未設定は未照合。EACの値との照合は手動テスト（[MANUAL_ACCURATERIP_TEST.md](MANUAL_ACCURATERIP_TEST.md)） |
| gap検出・CUE | 未解決 | 該当コードなし。詳細要件ではMustを含む（`docs/DETAILEDREQUIREMENTSSPECIFICATION.md`） |
| metadata・UUIDを取り込みへ渡す | 解決済み | 画面のmetadataをトラック番号別に`RipDiscUseCase.ExecuteAsync`へ渡し、一時ファイルにタグを書いてから確定する（`CdRipperViewModel.cs`、`RipDiscUseCase.cs`）。UUIDは`ARCHIVEONE_UUID`に統一（`ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs`）。release変更時のUUID引き継ぎは`MetadataService.CreateTrackMetadata`が既存IDをトラック番号で受け取って行う（`ArchiveOne.Application/Services/MetadataService.cs`）。テスト: `ArchiveOne.Tests/Application/Services/MetadataServiceTests.cs` |
| UUIDなしファイルの扱い | 解決済み | 読み取りは`ErrorCodes.NoArchiveOneId`で失敗し、Guid.Emptyで成功しない（`ArchiveOne.Application/Interfaces/ITagWriter.cs`、`TagLibWriter.cs`）。テスト: `ArchiveOne.Tests/Infrastructure/Metadata/TagLibWriterUuidTests.cs` |
| MusicBrainzClient・タグライターの重複 | 解決済み | `ArchiveOne.Infrastructure/Metadata/MusicBrainzClient.cs`と`TagLibWriter.cs`に一本化 |
| 複数枚組で対象mediumを選ばない | 解決済み | DiscIDに一致するmediumだけの曲を使う（`MusicBrainzClient.cs`の`ParseRecordings`）。曲別artistも反映（`ArchiveOne.Domain/Entities/TrackMetadata.cs`の`FromRecording`） |
| recordingを並び順で割り当てる | 解決済み | `MetadataService.CreateTrackMetadata`はMusicBrainzのposition（トラック番号 − ディスクの先頭トラック番号 + 1）で割り当て、該当がなければ`TrackMetadata.ForMissingRecording`を使う。先頭トラック番号は`CdRipperViewModel.cs`がTOCから渡す（先頭のデータトラックを含む） |
| タグのキー名がPicardと異なる | 解決済み | MusicBrainz IDなどをPicard互換のキー（Vorbisの`MUSICBRAINZ_TRACKID`・`MUSICBRAINZ_ALBUMID`、ID3のUFID・`MusicBrainz Album Id`・TSRC・TPUBなど）で書き、書き込み時に旧キーを消す。読み取りは標準キーを優先して旧キーにフォールバックし、空文字の値はnullとして読む（`TagLibWriter.cs`、`docs/PHASE6_DETAILED_DESIGN.md`） |
| ディスク交換・TOC失敗後に古いトラックが残る | 解決済み | 読み込み開始時（および例外・キャンセル時）に`ClearDisc`する（`CdRipperViewModel.cs`の`LoadDiscAsync`） |
| ディスク読み込みと取り込みで経路が異なる | 解決済み | どちらも`ICdDriveFactory`経由（`CdRipperViewModel.cs`、`RipDiscUseCase.cs`） |
| Metadata画面がダミーTrackを使う | 解決済み | 取り込み画面と同じセッションのTrackを編集する（`ArchiveOne.Presentation/ViewModels/MetadataViewModel.cs`） |
| 外部エンコーダのstderr詰まり | 解決済み | stream版はFLAC・MP3共通の`ExternalProcessEncoderStream`に統合し、出力は`ProcessOutputPump`で常時排出する（`ArchiveOne.Infrastructure/Encoders/ProcessOutputPump.cs`）。テスト: `ArchiveOne.Tests/Infrastructure/Encoders/ProcessOutputPumpTests.cs` |
| TOC不足時の終端推定（startFrame+1000） | 解決済み | 推定は廃止し、CD-Extraのsession gap規則で求め、開始以前になる場合は失敗する（`WindowsCdRomInterop.cs`）。テスト: `ArchiveOne.Tests/Infrastructure/Hardware/WindowsCdRomInteropMultisessionTests.cs` |
| Track・Disc・Resultを不正な値で構築できる | 未解決 | `Track`は`public init`とオブジェクト初期化子で`Create`の検証を回避できる（テストでも`new Track { ... }`を使用）。`ArchiveOne.Domain/Entities/Track.cs`、`Disc.cs`、`ArchiveOne.Domain/Common/Result.cs` |
| Presentationの自動テストがない | 解決済み | テストプロジェクトがViewModels/Servicesのソースをリンクしてテストする（`ArchiveOne.Tests/ArchiveOne.Tests.csproj`、`ArchiveOne.Tests/Presentation/ViewModels/CdRipperViewModelTests.cs`）。UI操作の確認は`scripts/test-ui.ps1`と`tools/UiSmokeVerifier` |
| 非決定的な進捗テスト・陳腐化したUser-Agentテスト | 解決済み | 進捗は同期の`InlineProgress`で収集する（`ArchiveOne.Tests/TestHelpers/InlineProgress.cs`）。実機・通信を除くテストは全件成功 |
| SDK固定・CI | 未解決 | `global.json`とCIワークフローはリポジトリにない |
| 依存パッケージの脆弱性警告 | 解決済み | NU1903（`System.Text.Json` 11.0.0）の発生源だった`ArchiveOne.ConsoleApp`をPR #64で削除し、ビルド警告は0件 |
| 製品経路と別に処理を組み立てる補助プロジェクト | 解決済み | `ArchiveOne.ConsoleApp`・`ArchiveOne.EncoderVerification`と、それだけが使っていた一括エンコード`IEncoder.EncodeAsync`（`WavEncoder`・`ExternalProcessEncoder`の実装を含む）をPR #64で削除した。エンコーダは`BeginStreamAsync`のみ（`ArchiveOne.Application/Interfaces/IEncoder.cs`） |
| 手動テストが実機なしで成功扱いになる | 解決済み | `ArchiveOne.Tests/Manual`は`ManualFact`・`ManualTheory`を使い、環境変数`ARCHIVEONE_RUN_MANUAL_TESTS=1`がなければskipとして報告する（`ArchiveOne.Tests/TestHelpers/EnvironmentFactAttributes.cs`） |
| 資料の文字コード混在 | 解決済み | `docs/`直下・`docs/adr`・`docs/phase2`・`docs/phase7`はUTF-8。`docs/archive`配下と`encoders/README.md`はCP932のまま |

## 3. 判断待ち

| 項目 | 状態 | 現状と根拠 |
|---|---|---|
| ライブラリDB・LibraryScanner | 判断待ち | EF Core SQLiteの`ArchiveOne.Infrastructure/Database/ArchiveOneDbContext.cs`と`ArchiveOne.Infrastructure/Library/LibraryScanner.cs`（`ILibraryScanner`）があり単体テストもある（`ArchiveOne.Tests/Infrastructure/Library/LibraryScannerTests.cs`）が、GUIにDI登録・利用経路がない。移動ファイルのUUID探索`FindFileByIdAsync`は常にnullを返す。接続するか削除するかを決める |
| カバーアートAPI | 判断待ち | `IMetadataService.GetCoverArtAsync`（`ArchiveOne.Application/Services/IMetadataService.cs`）と`IMusicBrainzClient.GetCoverArtUrlAsync`・`DownloadCoverArtAsync`（`ArchiveOne.Application/Interfaces/IMusicBrainzClient.cs`）はあるが、画面・取り込みから呼ばれない。タグへの埋め込みもない |
| Presentation/Assets | 判断待ち | アプリはunpackaged（`ArchiveOne.Presentation/ArchiveOne.Presentation.csproj`の`WindowsPackageType=None`）で、XAML・コードから`Assets`の画像を参照していない。`ArchiveOne.Presentation/Assets/README.md`は仮画像と説明している。パッケージ化の方針と合わせて決める |
| ViewModelにあるドメイン規則 | 判断待ち | 出力フォルダ名の規則（日時+GUID）と出力先の検証は`CdRipperViewModel.cs`に、metadata必須項目の検証は`MetadataViewModel.cs`の`ApplyEdits`にある。Domain/Applicationへ移すかを決める |
| C2の技術選定 | 判断待ち | AccurateRip・offsetは[ADR 003](adr/003-read-offset-and-accuraterip.md)で自作に決定し実装済み。C2は対象外とした。`IOCTL_CDROM_RAW_READ`は文書上`RawWithC2`を定義しているが実機で有効なC2が返るかは未確認で、オーバーリード・FUA読みにはSPTIが要る。別のADRで決める |
| AccurateRipデータベースの利用許可 | 判断待ち | 第三者アプリからの利用には事前の合意が必要（ADR 003 1.7）。Illustrateへ申請し、許可が出るまで実サーバーへの接続は既定でオフ |

## 4. ビルドとテスト

```powershell
dotnet build ArchiveOne.sln
dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --filter "FullyQualifiedName!~ArchiveOne.Tests.Manual&FullyQualifiedName!~ArchiveOne.Tests.Integration"
```

2026-12-19時点: ビルド0エラー・0警告、実機・通信を除くテストは672件すべて成功。実CD・傷ディスクでの検証は手動テスト（`ArchiveOne.Tests/Manual`）に依存し、自動では実行していない。
