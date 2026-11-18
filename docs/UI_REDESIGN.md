# WinUI 3 UI再設計

後続対応: [NuGetパッケージ更新](PACKAGE_UPDATES.md)で依存関係を更新し、Debug / ReleaseビルドのNuGet警告を解消した。以下の検証表はUI再設計時点の記録として残す。

実装日: 2026-11-18

## 利用したMicrosoft公式Skills

Microsoft Learnの[WinUI agent plugin](https://learn.microsoft.com/en-us/windows/apps/develop/ai-assisted/winui-agent-plugin)が案内する、[microsoft/winappCliのSkillソース](https://github.com/microsoft/winappCli/tree/main/plugins/winui/agent-plugin/skills)から以下を導入した。

- winui-design: 標準コントロール、ナビゲーション、バインディング、テーマ、レイアウト
- winui-dev-workflow: 既存プロジェクト確認、ビルド・起動、Analyzer
- winui-code-review: MVVM、アクセシビリティ、テーマ、コードレビュー
- winui-ui-testing: UIAによる操作、構造化した結果、スクリーンショット確認
- winui-setup: ツールの確認・導入

取得先はMicrosoftのリポジトリのmainで、取得日は上記日付。ユーザーのCodex Skillsディレクトリへインストールした。Skill本体はアプリケーションの配布物には含めない。

WinApp CLI 0.8.0をユーザー単位で導入し、NavigationView、CommandBar、InfoBarの公式サンプルを検索した。InfoBar・NavigationViewのAPIは復元済みPresentationプロジェクトを指定して照合した。

## 画面と操作

| 画面 | 操作と接続先 |
|---|---|
| CD取り込み | ドライブ再検出、ディスク読み込み、曲選択、取り込み、キャンセル。ICdDriveFactoryとRipDiscUseCase経由 |
| メタデータ | 同じディスクのMusicBrainz候補選択、曲名・アーティスト・アルバムの編集、適用、確認付き破棄 |
| 設定 | 出力先の入力・参照、WAV/FLAC/MP3と各設定、システム／ライト／ダーク、設定保存 |

主作業はディスクから曲を選んで保存すること。左ナビゲーションを構造部分とし、中央の曲一覧は利用可能な幅と高さを使う。NavigationViewの640/1008 epxの境界と、取り込みページの800 epxの境界で配置を変える。長い曲一覧と編集一覧はListViewがスクロールし、設定フォームだけScrollViewerを使う。

処理中はディスク・設定・編集操作を無効にする。メタデータの取得に失敗しても曲一覧は保持し、再検索と手動入力を利用できる。ディスク自体の再読み込み失敗時は以前のTOCを破棄する。処理失敗はInfoBarに文字で表示し、色だけで伝えない。

編集・画面移動は同じセッションを参照する。UUIDと編集画面に出さない元のメタデータも保持する。最終保存ファイルはタグを付けた後に確定し、既存ファイルへの上書きや失敗時削除をしない。WAVのUUIDはRIFFのID3v2チャンクで保持する。

設定は`%LOCALAPPDATA%/ArchiveOne/settings.json`へ、一時ファイルからの置き換えで保存する。テーマ等の変更は現在のセッションにはすぐ反映し、「設定を保存」で次回起動にも引き継ぐ。

## 検証の実行

```powershell
dotnet restore ArchiveOne.sln
dotnet build ArchiveOne.sln --no-restore
dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --no-restore --filter 'FullyQualifiedName!~ArchiveOne.Tests.Manual&FullyQualifiedName!~ArchiveOne.Tests.Integration'

# UIテストはDebugビルド、WinApp CLI 0.7以上、ロックされていないWindowsデスクトップが必要。
dotnet restore tools/UiSmokeVerifier/UiSmokeVerifier.csproj
dotnet build tools/UiSmokeVerifier/UiSmokeVerifier.csproj --no-restore
./scripts/test-ui.ps1
```

`scripts/test-ui.ps1`は毎回新しい`artifacts/ui-smoke/<ID>/`を作り、設定・音源・結果JSON・画面PNGをそこへ保存する。既存の証拠ディレクトリを指定すると失敗する。実CDや通常のユーザー設定は使わない。

UIの試験項目は空状態、設定保存、ライト／ダーク、模擬ディスク、曲名編集、未適用編集の操作制限、WAV保存とタグ・UUIDの読み返し、破棄ダイアログ、狭いウィンドウ、キーボード、AutomationId。スクリーンショットはJSONに列挙され、UIA結果に加えて目視確認する。

この環境のWindows SandboxはOSの再起動待ちのため利用できず、ローカルを選択した。Sandbox機能の変更やOSの再起動は行っていない。

## 検証結果

環境: Windows 10.0.26300 / .NET SDK 11.0.100（アプリのターゲットは.NET 10）/ WinApp CLI 0.8.0。

| 確認 | 結果 |
|---|---|
| ソリューションのDebug / Releaseビルド | 成功。既存の依存パッケージに関する警告が残る |
| 実機・通信依存を除外した回帰テスト | 249件成功、失敗0、skip0 |
| WinUI Analyzer・CsWinRT | 最終ビルドに新規のWUI / CsWinRT警告なし |
| PowerShell UIテストスクリプトの構文 | 成功 |
| UI自動テストの最終実行 | 3項目成功、5項目失敗。全体成功として扱わない |
| 取得した画面PNGの目視 | 空状態、読み込み後、編集、未適用編集の警告、ダーク表示を確認 |
| 実CD / ライブ通信 / コントラストテーマ / 異なるDPI | 未検証 |

回帰テストの結果は`artifacts/assessment/ui-redesign.trx`。追加したテストは、共有セッション、失敗後のTOC破棄、曲単位の選択変更、編集とUUIDの保持、設定復元、キャンセル、完了後の遅延進捗、複数エンコーダへのPCM配信、consumer失敗時の終了、短いPCMの拒否、実WAVのタグ読み返し、保存先競合、複数枚組の選別を含む。

UI自動テストの最終実行結果は`artifacts/ui-smoke/final-pass-3/results.json`。成功は空状態、模擬ディスクの読み込み、共有メタデータの編集・未適用時の操作制限。失敗の起点はInfoBarの状態表示とContentDialog内ボタンのUIA要素指定であり、保存・狭幅・キーボード・AutomationIdの監査は後続処理を完走していない。設定JSON自体の保存とライト／ダーク切替は確認したが、該当する複合テスト項目を成功に変更してはいない。

さらに出力先を照合し、ソリューションのPresentationビルドは`bin/x64/Debug/...`、Platform未指定のWinApp CLIの`--no-build`は`bin/Debug/...`を選ぶ不一致を確認した。したがって、取得済みUI結果を最新ソースの正式な合格証拠とは扱わない。スクリプトに`-p Platform=x64`を明示し、ソリューションでビルドした成果物を選ぶよう修正した。これも修正後のUI実行は未了。

この後、状態表示を明示的なAutomationIdを持つTextBlockとしてInfoBar内に配置し、ダイアログの破棄ボタンの文言を画面上のボタンと区別できるよう修正した。これらはビルドで確認したが、UI操作による再実行は未了。

利用した`winui-ui-testing/SKILL.md`の「Maximum two fix-and-rerun cycles; then report remaining failures.」に従い、2回の修正・再実行後は追加のUI実行をせず、失敗と未完了項目を記録した。UI通し試験の成功や、検証の全面完了は宣言しない。

## コードレビュー記録

- **修正済み / Error:** ViewModelからのWindowsドライブ直接生成、古いTOCの残存、metadataのUseCase未接続、既存出力の上書き・削除、consumer失敗時の待ち続け、短いPCMの成功扱い。
- **修正済み / Warning:** 非決定的な進捗テスト、旧読取APIだけをmockしたパイプラインテスト、複数枚組の混在、UUIDを保持しない編集変換、表示文字列に依存した進捗計算、画面を跨ぐ独立した状態、重複した仮タブ。
- **残存 / Warning:** UI操作テストの上記未完了項目、既存NuGet依存の脆弱性警告。NuGetの警告だけから実行時の攻撃成立は判断していない。
- **Note:** typed x:Bindの更新モード、nullable経路、標準のテーマ・文字スタイル、一覧の仮想化、フォルダーピッカーの所有ウィンドウ、DIによる寿命管理を確認した。AOT配布・MSIX・アクセシビリティ全項目の合格は今回の結果からは主張しない。

## 既知の範囲外

C2・AccurateRip等の読み取り精度、DB／ScannerのUI接続、カバーアート編集、MSIX配布は今回追加していない。実CD、傷ディスク、ライブMusicBrainz、実FLAC/MP3エンコーダとの今回の通し試験、外部プレーヤーでのタグ互換性、別モニターへの移動や異なるDPI、Windowsのコントラストテーマは、模擬試験とは別に確認が必要。
