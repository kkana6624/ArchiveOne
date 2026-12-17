# NuGetパッケージ更新

実施日: 2026-11-18

## 更新内容

.NET 10のターゲットを維持し、互換性のある安定版へ更新した。警告の抑制やNuGet監査の無効化は行っていない。

| パッケージ | 更新前 | 更新後 |
| --- | --- | --- |
| Microsoft.EntityFrameworkCore.Sqlite / Design / InMemory | 10.0.0 | 10.0.15 |
| Microsoft.Extensions.*（参照中の各パッケージ） | 10.0.0 | 11.0.0 |
| System.Management | 10.0.0 | 11.0.0（後に未使用のため参照を削除。注記参照） |
| Microsoft.WindowsAppSDK | 1.8.260921001 | 2.7.0 |
| Microsoft.Windows.SDK.BuildTools | 10.0.26100.4654 | 10.0.28000.2957 |
| coverlet.collector | 6.0.4 | 10.1.1 |
| FluentAssertions | 7.0.0 | 7.2.2 |
| Microsoft.NET.Test.Sdk | 17.14.1 | 18.12.0 |
| NSubstitute | 5.3.0 | 6.2.0 |
| xunit.runner.visualstudio | 3.1.4 | 4.0.1 |

EF Core 11は.NET 11を必要とするため、[.NET 10対応の10.0.15](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.15)を採用した。FluentAssertionsは8以降で商用利用のライセンス条件が変わるため、[公式の説明](https://fluentassertions.com/introduction#licensing)に従い、既存の7系の最新パッチを採用した。Microsoft.Extensions.* 11とSystem.Management 11は.NET 10で利用可能なターゲットを含むことをNuGetメタデータで確認した。

CommunityToolkit.Mvvm、TagLibSharp、WinUIAnalyzer、NSubstitute.Analyzers.CSharp、xunitは確認時点で既に最新のため変更していない。xunit自体は2系を継続し、新しいVisual Studioランナーとの組み合わせで実行確認した。

## 警告の原因と解消

更新前の監査では、推移的依存のSQLitePCLRaw.lib.e_sqlite3 2.1.11、System.Security.Cryptography.Pkcs 9.0.0、System.Security.Cryptography.Xml 9.0.0に既知の脆弱性が報告された。前者はEF Core SQLite、後二者はEF Core Designが取り込むMSBuild関連依存を経由していた。

親パッケージの更新によりSQLiteネイティブライブラリは2.1.13となり、上記Pkcs / Xmlの参照は依存グラフから解消された。推移的依存を直接固定する回避策は追加していない。

## 検証結果

| 確認 | 結果 |
| --- | --- |
| ソリューションの強制再評価restore | 成功、NuGet警告0件 |
| ソリューションのDebug / Releaseビルド | 各警告0件、エラー0件 |
| EncoderVerification / UiSmokeVerifierのビルド | 各警告0件、エラー0件 |
| 回帰テスト（Manual / Integrationを除外） | 250件成功、失敗0件 |
| NuGet監査（推移的依存を含む） | 既知の脆弱性検出0件 |
| WinUI起動とCD取り込み / メタデータ / 設定の画面遷移 | 成功、各画面のスクリーンショットを目視確認 |

SQLite更新の互換性確認として、実際のネイティブSQLiteプロバイダーでDB作成・トラック保存・再読込を行うテストを追加した。UIの確認は分離したテスト用設定ファイルを使用した。今回の起動確認は、以前から未完了のUI通し試験や実CD試験の完了を意味しない。

テスト実行時には、最新Test SDKでもVSTEST_ARTIFACTS_DIRECTORY未設定に関する実行環境の通知が出た。これはNuGet / ビルド警告とは別で、テストは全件成功している。

再確認用コマンド:

```powershell
dotnet restore ArchiveOne.sln --force-evaluate
dotnet build ArchiveOne.sln --no-restore
dotnet build ArchiveOne.sln -c Release --no-restore
dotnet list ArchiveOne.sln package --vulnerable --include-transitive
dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --no-restore --filter 'FullyQualifiedName!~ArchiveOne.Tests.Manual&FullyQualifiedName!~ArchiveOne.Tests.Integration'
```

実行ログは`artifacts/packages-*.log`、監査結果は`artifacts/nuget-*-after.json`、UI確認画像は`artifacts/package-ui-startup/`に保存した（生成物のためGit管理対象外）。

## 注記（2026-12）

- System.Managementはその後どこからも使われなくなり、コミット`126cf91`で`ArchiveOne.Infrastructure`の参照を削除した。
- 2026-12時点のビルドでは、`System.Text.Json` 11.0.0に既知の脆弱性があるとしてNU1903が報告されている（[STATUS.md](STATUS.md)の未解決項目）。
