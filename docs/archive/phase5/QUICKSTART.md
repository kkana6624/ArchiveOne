# Phase 5 クイックスタートガイド

## ?? Phase 5実装を開始する

このガイドでは、Phase 5 (WinUI 3統合) の実装を開始するための手順を説明します。

---

## ? 前提条件

### 完了済みフェーズ
- ? Phase 0: ソリューション構築
- ? Phase 1: ドメインモデル
- ? Phase 2: リッピングPoC
- ? Phase 3: セキュアリッピング
- ? Phase 4: パイプラインと並列エンコード

### 動作確認
```sh
# すべてのテストが成功することを確認
dotnet test

# コンソールアプリが動作することを確認
dotnet run --project ArchiveOne.ConsoleApp
```

---

## ?? 実装開始手順

### Step 1: ブランチ作成

```sh
# 現在のブランチを確認
git branch

# Phase 5用の新しいブランチを作成
git checkout -b feature/phase5

# または
git checkout -b feature/phase5_1  # Step単位でブランチを作る場合
```

### Step 2: WinUI 3プロジェクト作成

#### 2.1 Visual Studioでプロジェクト追加

1. ソリューションエクスプローラーで右クリック
2. **追加 > 新しいプロジェクト**
3. テンプレート: **空のアプリ (WinUI 3 in Desktop)**
4. プロジェクト名: `ArchiveOne.Presentation`
5. ターゲットフレームワーク: **.NET 10**

#### 2.2 プロジェクト参照の追加

`ArchiveOne.Presentation.csproj` を編集:

```xml
<ItemGroup>
  <ProjectReference Include="..\ArchiveOne.Domain\ArchiveOne.Domain.csproj" />
  <ProjectReference Include="..\ArchiveOne.Application\ArchiveOne.Application.csproj" />
  <ProjectReference Include="..\ArchiveOne.Infrastructure\ArchiveOne.Infrastructure.csproj" />
</ItemGroup>
```

#### 2.3 NuGetパッケージ追加

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="9.0.0" />
  <PackageReference Include="Microsoft.Extensions.Logging" Version="9.0.0" />
  <PackageReference Include="CommunityToolkit.Mvvm" Version="8.3.2" />
</ItemGroup>
```

または、Package Manager Consoleで:

```powershell
Install-Package Microsoft.Extensions.DependencyInjection -Version 9.0.0
Install-Package Microsoft.Extensions.Logging -Version 9.0.0
Install-Package CommunityToolkit.Mvvm -Version 8.3.2
```

#### 2.4 ビルド確認

```sh
dotnet build ArchiveOne.Presentation
```

---

### Step 3: 依存性注入の設定

#### 3.1 App.xaml.cs を編集

詳細は `docs/phase5/PHASE5_IMPLEMENTATION_PLAN.md` のStep 5.1.2を参照。

基本構造:
```csharp
public partial class App : Application
{
    private IServiceProvider? _serviceProvider;
    
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // DI Container setup
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();
        
        // Main Window
        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Activate();
    }
    
    private void ConfigureServices(IServiceCollection services)
    {
        // Services
        services.AddSingleton<IDriveDetectionService, WindowsDriveDetectionService>();
        // ... 他のサービス
        
        // ViewModels
        services.AddTransient<MainViewModel>();
        
        // Views
        services.AddTransient<MainWindow>();
    }
}
```

#### 3.2 実行確認

```sh
# プロジェクトを実行
dotnet run --project ArchiveOne.Presentation
```

空のウィンドウが表示されればOK。

---

### Step 4: MainViewModel作成

#### 4.1 ViewModelsフォルダ作成

```
ArchiveOne.Presentation/
└── ViewModels/
    └── MainViewModel.cs
```

#### 4.2 MainViewModel実装

詳細は `docs/phase5/PHASE5_IMPLEMENTATION_PLAN.md` のStep 5.2.1を参照。

基本構造:
```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _statusMessage = "Ready";
    
    [RelayCommand]
    private async Task LoadDrivesAsync()
    {
        // 実装
    }
}
```

---

### Step 5: MainWindow UI実装

#### 5.1 MainWindow.xaml編集

詳細は `docs/phase5/PHASE5_IMPLEMENTATION_PLAN.md` のStep 5.3.1を参照。

基本構造:
```xml
<Window
    x:Class="ArchiveOne.Presentation.MainWindow"
    Title="ArchiveOne - CD Ripper"
    Width="800"
    Height="600">
    
    <Grid Margin="16">
        <!-- UI要素 -->
    </Grid>
</Window>
```

#### 5.2 MainWindow.xaml.cs編集

```csharp
public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }
    
    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }
}
```

---

## ?? 実装チェックリスト

### Day 1: セットアップ
- [ ] ブランチ作成
- [ ] WinUI 3プロジェクト作成
- [ ] NuGetパッケージ追加
- [ ] プロジェクト参照追加
- [ ] ビルド成功確認
- [ ] DI設定実装
- [ ] 空のウィンドウ起動確認

### Day 2: ViewModel
- [ ] MainViewModel作成
- [ ] ObservableProperty実装
- [ ] LoadDrivesCommand実装
- [ ] LoadDiscCommand実装
- [ ] StartRipCommand実装
- [ ] TrackViewModel作成

### Day 3: UI
- [ ] MainWindow.xaml実装
- [ ] データバインディング設定
- [ ] コマンドバインディング設定
- [ ] 進捗バー実装
- [ ] スタイル調整

### Day 4: テストと改善
- [ ] 実機テスト
- [ ] エラーハンドリング実装
- [ ] UI/UX改善
- [ ] ドキュメント作成
- [ ] コミット・プッシュ

---

## ?? 各Stepの完了基準

### Step 5.1: プロジェクトセットアップ
```
? ビルドが通る
? 空のウィンドウが起動する
? DIが動作する
```

### Step 5.2: ViewModel実装
```
? プロパティ変更通知が動作
? コマンドが実行できる
? CanExecuteが動作する
```

### Step 5.3: UI実装
```
? UIが表示される
? バインディングが動作する
? ボタンが反応する
```

### Step 5.4: 統合テスト
```
? ドライブ検出が動作
? ディスク読み取りが動作
? リッピングが実行できる
? WAVファイルが出力される
```

---

## ?? トラブルシューティング

### ビルドエラー: WinUI 3が見つからない

**解決策:**
- Visual Studio 2022 最新版を使用
- Windows App SDK をインストール
- NuGetパッケージマネージャーで復元

### DIエラー: サービスが解決できない

**解決策:**
```csharp
// 登録を確認
services.AddTransient<MainViewModel>();

// 解決を確認
var vm = _serviceProvider.GetRequiredService<MainViewModel>();
```

### バインディングが動作しない

**解決策:**
```csharp
// ObservableObjectを継承しているか確認
public partial class MainViewModel : ObservableObject

// [ObservableProperty]属性を使用
[ObservableProperty]
private string _statusMessage;
```

---

## ?? 参考ドキュメント

- **Phase 5実装計画**: `docs/phase5/PHASE5_IMPLEMENTATION_PLAN.md`
- **WinUI 3ドキュメント**: https://learn.microsoft.com/windows/apps/winui/winui3/
- **CommunityToolkit.Mvvm**: https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/

---

## ?? Phase 5実装開始！

```
??????????????????????????????????????????????
?                                            ?
?    ?? Phase 5 実装開始！ ??               ?
?                                            ?
?    目標: MVP達成                            ?
?    期間: 3-4日                              ?
?                                            ?
?    Step 1: プロジェクトセットアップ ?      ?
?    Step 2: ViewModel実装 ?                ?
?    Step 3: UI実装 ?                       ?
?    Step 4: 統合テスト ?                   ?
?                                            ?
?    準備完了！Let's Go! ??                  ?
?                                            ?
??????????????????????????????????????????????
```

**Phase 5実装を始めましょう！** ??
