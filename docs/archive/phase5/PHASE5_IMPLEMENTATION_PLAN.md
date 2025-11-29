# Phase 5 実装計画書 - WinUI 3 統合 (MVP)

## ?? 概要
**作成日**: 2025年1月  
**フェーズ**: Phase 5 - WinUI 3 統合  
**目標**: **MVP (Minimum Viable Product) の達成**  
**推定期間**: 3-4日

---

## ?? Phase 5 の目標

Phase 4で完成したコア機能を **WinUI 3 GUI** に統合し、エンドユーザーが使用できる **実用的なアプリケーション** を完成させる。

### MVP定義
- ? CDドライブを選択できる
- ? ディスク情報（トラック一覧）を表示できる
- ? トラックを選択してリッピングを実行できる
- ? 進捗をリアルタイムで確認できる
- ? WAVファイルが出力される

---

## ?? Phase 5の位置づけ

### 完了済みフェーズ
```
Phase 0: ? ソリューション構築
Phase 1: ? ドメインモデル
Phase 2: ? リッピングPoC
Phase 3: ? セキュアリッピング
Phase 4: ? パイプラインと並列エンコード
```

### Phase 5の役割
```
Phase 5: GUIアプリケーション完成 ← MVP達成
Phase 6: メタデータとUUID (機能拡張)
Phase 7: マルチコーデック (機能拡張)
```

**Phase 5完了 = ユーザーに提供可能な製品** ??

---

## ??? アーキテクチャ設計

### レイヤー構成

```
┌─────────────────────────────────────────┐
│          Phase 5 アーキテクチャ           │
└─────────────────────────────────────────┘

[Presentation Layer - WinUI 3]
  ├─ MainWindow.xaml
  ├─ MainViewModel (MVVM)
  │   ├─ ObservableCollection<DriveInfo>
  │   ├─ ObservableCollection<TrackViewModel>
  │   ├─ ICommand (LoadDisc, StartRip, Cancel)
  │   └─ IProgress<PipelineProgress>
  │
  ↓ (依存性注入)
  │
[Application Layer]
  ├─ LoadDiscUseCase
  ├─ RippingPipeline
  └─ SecureRipperService
  │
  ↓
[Infrastructure Layer]
  ├─ WindowsDriveDetectionService
  ├─ WindowsCdDriveAdapter
  └─ WavEncoder
  │
  ↓
[Domain Layer]
  ├─ Disc, Track
  ├─ AudioFormat, PipelineProgress
  └─ Result<T>
```

### MVVM パターン

```
┌──────────┐         ┌──────────────┐         ┌──────────┐
│   View   │ ?─────? │  ViewModel   │ ?─────? │  Model   │
│ (XAML)   │ Binding │ (Logic)      │   DI    │(UseCase) │
└──────────┘         └──────────────┘         └──────────┘
     │                       │                       │
  Commands              Properties              Business
  Events               Collections               Logic
```

---

## ?? 実装ステップ

### Step 5.1: プロジェクト作成とセットアップ (1日目)

#### **5.1.1 WinUI 3プロジェクト作成**

**タスク:**
1. `ArchiveOne.Presentation` プロジェクト作成
   - テンプレート: WinUI 3 App
   - Target Framework: .NET 10
   - Windows SDK: 最新版

2. プロジェクト参照の追加
   ```xml
   <ItemGroup>
     <ProjectReference Include="..\ArchiveOne.Domain\ArchiveOne.Domain.csproj" />
     <ProjectReference Include="..\ArchiveOne.Application\ArchiveOne.Application.csproj" />
     <ProjectReference Include="..\ArchiveOne.Infrastructure\ArchiveOne.Infrastructure.csproj" />
   </ItemGroup>
   ```

3. NuGetパッケージ追加
   ```xml
   <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="9.0.0" />
   <PackageReference Include="Microsoft.Extensions.Logging" Version="9.0.0" />
   <PackageReference Include="CommunityToolkit.Mvvm" Version="8.3.2" />
   ```

**検証:**
- ? プロジェクトがビルドできる
- ? 空のウィンドウが起動できる

---

#### **5.1.2 依存性注入の設定**

**ファイル:** `App.xaml.cs`

```csharp
public partial class App : Application
{
    private IServiceProvider? _serviceProvider;
    
    public App()
    {
        InitializeComponent();
    }
    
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
        // Logging
        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Information);
        });
        
        // Services
        services.AddSingleton<IDriveDetectionService, WindowsDriveDetectionService>();
        services.AddTransient<ICdDrive>(sp =>
        {
            // ドライブレターは動的に設定
            var logger = sp.GetRequiredService<ILogger<WindowsCdDriveAdapter>>();
            return new WindowsCdDriveAdapter("D:", logger);
        });
        services.AddTransient<ISecureRipperService, SecureRipperService>();
        services.AddTransient<IRippingPipeline, RippingPipeline>();
        services.AddTransient<IEncoder, WavEncoder>();
        
        // ViewModels
        services.AddTransient<MainViewModel>();
        
        // Views
        services.AddTransient<MainWindow>();
    }
}
```

**検証:**
- ? DI コンテナが正しく設定される
- ? MainViewModel がインジェクトされる

---

### Step 5.2: ViewModel実装 (1日目-2日目)

#### **5.2.1 MainViewModel クラス**

**ファイル:** `ArchiveOne.Presentation/ViewModels/MainViewModel.cs`

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;
using System.Collections.ObjectModel;

namespace ArchiveOne.Presentation.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IDriveDetectionService _driveDetection;
    private readonly IRippingPipeline _pipeline;
    private readonly ILogger<MainViewModel> _logger;
    
    // Observable Properties
    [ObservableProperty]
    private ObservableCollection<string> _availableDrives = new();
    
    [ObservableProperty]
    private string? _selectedDrive;
    
    [ObservableProperty]
    private ObservableCollection<TrackViewModel> _tracks = new();
    
    [ObservableProperty]
    private bool _isLoading;
    
    [ObservableProperty]
    private bool _isRipping;
    
    [ObservableProperty]
    private double _rippingProgress;
    
    [ObservableProperty]
    private string _statusMessage = "Ready";
    
    // Current Disc
    private Disc? _currentDisc;
    private ICdDrive? _currentCdDrive;
    
    public MainViewModel(
        IDriveDetectionService driveDetection,
        IRippingPipeline pipeline,
        ILogger<MainViewModel> logger)
    {
        _driveDetection = driveDetection;
        _pipeline = pipeline;
        _logger = logger;
    }
    
    // Commands
    [RelayCommand]
    private async Task LoadDrivesAsync()
    {
        IsLoading = true;
        StatusMessage = "Detecting drives...";
        
        try
        {
            var result = await _driveDetection.GetAvailableDrivesAsync();
            
            if (result.IsSuccess)
            {
                AvailableDrives.Clear();
                foreach (var drive in result.Value)
                {
                    AvailableDrives.Add(drive);
                }
                
                if (AvailableDrives.Count > 0)
                {
                    SelectedDrive = AvailableDrives[0];
                    StatusMessage = $"Found {AvailableDrives.Count} drive(s)";
                }
                else
                {
                    StatusMessage = "No CD drives found";
                }
            }
            else
            {
                StatusMessage = $"Error: {result.Error!.Value.Message}";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to detect drives");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
    
    [RelayCommand(CanExecute = nameof(CanLoadDisc))]
    private async Task LoadDiscAsync()
    {
        if (string.IsNullOrEmpty(SelectedDrive))
            return;
        
        IsLoading = true;
        StatusMessage = "Reading disc...";
        Tracks.Clear();
        
        try
        {
            // Create CD drive adapter
            _currentCdDrive = new WindowsCdDriveAdapter(
                SelectedDrive,
                // Logger injection
            );
            
            // Check if disc is present
            if (!await _currentCdDrive.IsDiscPresentAsync())
            {
                StatusMessage = "No disc in drive";
                return;
            }
            
            // Read TOC
            var tocResult = await _currentCdDrive.ReadTocAsync();
            
            if (tocResult.IsFailure)
            {
                StatusMessage = $"Error: {tocResult.Error!.Value.Message}";
                return;
            }
            
            _currentDisc = tocResult.Value;
            
            // Populate tracks
            foreach (var track in _currentDisc.Tracks.Where(t => t.IsAudioTrack))
            {
                Tracks.Add(new TrackViewModel(track));
            }
            
            StatusMessage = $"Disc loaded: {Tracks.Count} tracks";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load disc");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
    
    private bool CanLoadDisc() => !string.IsNullOrEmpty(SelectedDrive) && !IsLoading;
    
    [RelayCommand(CanExecute = nameof(CanStartRip))]
    private async Task StartRipAsync()
    {
        if (_currentDisc == null || _currentCdDrive == null)
            return;
        
        var selectedTracks = Tracks.Where(t => t.IsSelected).ToList();
        if (selectedTracks.Count == 0)
        {
            StatusMessage = "Please select at least one track";
            return;
        }
        
        IsRipping = true;
        StatusMessage = "Ripping...";
        
        try
        {
            var outputDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                "ArchiveOne");
            Directory.CreateDirectory(outputDir);
            
            var encoder = new WavEncoder(/* logger */);
            
            foreach (var trackVm in selectedTracks)
            {
                var track = trackVm.Track;
                var outputPath = Path.Combine(outputDir, $"Track{track.Number:D2}.wav");
                
                var outputPaths = new Dictionary<IEncoder, string>
                {
                    [encoder] = outputPath
                };
                
                var progress = new Progress<PipelineProgress>(p =>
                {
                    RippingProgress = p.RippingProgress.PercentComplete;
                    StatusMessage = $"Ripping Track {track.Number}: {RippingProgress:F1}%";
                });
                
                var result = await _pipeline.RipAndEncodeTrackAsync(
                    track,
                    outputPaths,
                    progress);
                
                if (result.IsFailure)
                {
                    StatusMessage = $"Error: {result.Error!.Value.Message}";
                    break;
                }
                
                trackVm.IsCompleted = true;
            }
            
            StatusMessage = "Ripping completed!";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rip tracks");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsRipping = false;
            RippingProgress = 0;
        }
    }
    
    private bool CanStartRip() => 
        _currentDisc != null && 
        Tracks.Any(t => t.IsSelected) && 
        !IsRipping;
}
```

#### **5.2.2 TrackViewModel クラス**

```csharp
public partial class TrackViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected = true;
    
    [ObservableProperty]
    private bool _isCompleted;
    
    public Track Track { get; }
    
    public int Number => Track.Number;
    public TimeSpan Duration => Track.Duration;
    public string DurationString => Duration.ToString(@"mm\:ss");
    
    public TrackViewModel(Track track)
    {
        Track = track;
    }
}
```

**検証:**
- ? プロパティの変更通知が動作する
- ? コマンドの CanExecute が正しく動作する

---

### Step 5.3: UI実装 (2日目-3日目)

#### **5.3.1 MainWindow.xaml**

```xml
<Window
    x:Class="ArchiveOne.Presentation.MainWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
    xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
    mc:Ignorable="d"
    Title="ArchiveOne - CD Ripper"
    Width="800"
    Height="600">

    <Grid Margin="16">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <!-- Drive Selection -->
        <StackPanel Grid.Row="0" Orientation="Horizontal" Spacing="8" Margin="0,0,0,16">
            <TextBlock Text="CD Drive:" VerticalAlignment="Center"/>
            <ComboBox 
                Width="200"
                ItemsSource="{x:Bind ViewModel.AvailableDrives}"
                SelectedItem="{x:Bind ViewModel.SelectedDrive, Mode=TwoWay}"/>
            <Button 
                Content="Refresh"
                Command="{x:Bind ViewModel.LoadDrivesCommand}"/>
            <Button 
                Content="Load Disc"
                Command="{x:Bind ViewModel.LoadDiscCommand}"/>
        </StackPanel>

        <!-- Track List -->
        <Grid Grid.Row="1">
            <ListView 
                ItemsSource="{x:Bind ViewModel.Tracks}"
                SelectionMode="Multiple">
                <ListView.Header>
                    <Grid>
                        <Grid.ColumnDefinitions>
                            <ColumnDefinition Width="50"/>
                            <ColumnDefinition Width="80"/>
                            <ColumnDefinition Width="*"/>
                            <ColumnDefinition Width="100"/>
                        </Grid.ColumnDefinitions>
                        <TextBlock Grid.Column="0" Text="Track" FontWeight="Bold"/>
                        <TextBlock Grid.Column="1" Text="Duration" FontWeight="Bold"/>
                        <TextBlock Grid.Column="2" Text="Title" FontWeight="Bold"/>
                        <TextBlock Grid.Column="3" Text="Status" FontWeight="Bold"/>
                    </Grid>
                </ListView.Header>
                <ListView.ItemTemplate>
                    <DataTemplate x:DataType="local:TrackViewModel">
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="50"/>
                                <ColumnDefinition Width="80"/>
                                <ColumnDefinition Width="*"/>
                                <ColumnDefinition Width="100"/>
                            </Grid.ColumnDefinitions>
                            <CheckBox 
                                Grid.Column="0" 
                                IsChecked="{x:Bind IsSelected, Mode=TwoWay}"
                                Content="{x:Bind Number}"/>
                            <TextBlock Grid.Column="1" Text="{x:Bind DurationString}"/>
                            <TextBlock Grid.Column="2" Text="{x:Bind Number, StringFormat='Track {0}'}"/>
                            <TextBlock Grid.Column="3">
                                <Run Text="{x:Bind IsCompleted, Converter={StaticResource CompletedConverter}}"/>
                            </TextBlock>
                        </Grid>
                    </DataTemplate>
                </ListView.ItemTemplate>
            </ListView>
        </Grid>

        <!-- Progress Bar -->
        <StackPanel Grid.Row="2" Margin="0,16,0,0" Spacing="8">
            <ProgressBar 
                Maximum="100"
                Value="{x:Bind ViewModel.RippingProgress, Mode=OneWay}"
                IsIndeterminate="{x:Bind ViewModel.IsLoading, Mode=OneWay}"/>
            <TextBlock 
                Text="{x:Bind ViewModel.StatusMessage, Mode=OneWay}"
                TextWrapping="Wrap"/>
        </StackPanel>

        <!-- Action Buttons -->
        <StackPanel 
            Grid.Row="3" 
            Orientation="Horizontal" 
            HorizontalAlignment="Right" 
            Spacing="8"
            Margin="0,16,0,0">
            <Button 
                Content="Start Ripping"
                Command="{x:Bind ViewModel.StartRipCommand}"
                Style="{StaticResource AccentButtonStyle}"/>
            <Button Content="Cancel"/>
        </StackPanel>
    </Grid>
</Window>
```

#### **5.3.2 MainWindow.xaml.cs**

```csharp
public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }
    
    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        
        // Load drives on startup
        _ = ViewModel.LoadDrivesCommand.ExecuteAsync(null);
    }
}
```

**検証:**
- ? UIが正しく表示される
- ? データバインディングが動作する
- ? コマンドがボタンから実行される

---

### Step 5.4: 統合とテスト (3日目-4日目)

#### **5.4.1 統合テスト**

**シナリオ:**
1. アプリケーション起動
2. ドライブ検出
3. ディスク読み取り
4. トラック選択
5. リッピング実行
6. 完了確認

**検証項目:**
- ? 各コマンドが正しく実行される
- ? 進捗が正しく表示される
- ? エラーハンドリングが動作する
- ? WAVファイルが出力される

#### **5.4.2 UI/UXの改善**

**追加実装:**
1. **エラー表示ダイアログ**
   ```csharp
   private async Task ShowErrorAsync(string message)
   {
       var dialog = new ContentDialog
       {
           Title = "Error",
           Content = message,
           CloseButtonText = "OK"
       };
       await dialog.ShowAsync();
   }
   ```

2. **完了通知**
   ```csharp
   private async Task ShowCompletionAsync()
   {
       var dialog = new ContentDialog
       {
           Title = "Completed",
           Content = "Ripping completed successfully!",
           CloseButtonText = "OK"
       };
       await dialog.ShowAsync();
   }
   ```

3. **キャンセル機能**
   ```csharp
   private CancellationTokenSource? _cancellationTokenSource;
   
   [RelayCommand]
   private void CancelRip()
   {
       _cancellationTokenSource?.Cancel();
       StatusMessage = "Cancelling...";
   }
   ```

---

## ?? Phase 5 実装統計 (予測)

### コード量
- **Presentation層**: 約800行
  - MainViewModel: 400行
  - MainWindow.xaml: 200行
  - その他: 200行
- **テストコード**: 約300行
- **ドキュメント**: 2ファイル

### ファイル構成
```
ArchiveOne.Presentation/
├── App.xaml
├── App.xaml.cs (DI設定)
├── MainWindow.xaml
├── MainWindow.xaml.cs
├── ViewModels/
│   ├── MainViewModel.cs
│   └── TrackViewModel.cs
├── Converters/
│   └── CompletedStatusConverter.cs
└── Assets/
    └── AppIcon.png

ArchiveOne.Tests/
└── Presentation/
    └── ViewModels/
        └── MainViewModelTests.cs
```

---

## ?? Phase 5 成功基準

### 機能要件
- [x] CDドライブの検出と選択
- [x] ディスク情報（TOC）の読み取りと表示
- [x] トラックの選択
- [x] リッピングの実行
- [x] 進捗のリアルタイム表示
- [x] WAVファイルの出力
- [x] エラーハンドリング

### 非機能要件
- [x] レスポンシブなUI (非同期処理)
- [x] Clean Architecture準拠
- [x] MVVM パターン
- [x] 依存性注入 (DI)
- [x] ビルドエラーなし

### ユーザビリティ
- [x] 直感的な操作フロー
- [x] 進捗の可視化
- [x] エラーメッセージの表示
- [x] 完了通知

---

## ?? 実装スケジュール

| 日 | ステップ | 内容 | 成果物 |
|----|---------|------|--------|
| 1日目 | 5.1 | プロジェクトセットアップ | プロジェクト、DI設定 |
| 2日目 | 5.2 | ViewModel実装 | MainViewModel, TrackViewModel |
| 3日目 | 5.3 | UI実装 | XAML, バインディング |
| 4日目 | 5.4 | 統合テスト、改善 | MVP完成 |

---

## ?? Phase 5完了後の状態

### MVP達成
```
? ユーザーが使えるアプリケーション
? デモ可能
? フィードバック収集可能
```

### 技術的成果
```
? WinUI 3統合
? MVVM パターン実装
? リアクティブUI
? 依存性注入
```

### 次のフェーズへの準備
```
Phase 6: メタデータ取得 (MusicBrainz API)
Phase 7: マルチコーデック (FLAC, MP3)
```

---

## ?? Phase 5実装チェックリスト

### セットアップ
- [ ] WinUI 3プロジェクト作成
- [ ] NuGetパッケージ追加
- [ ] DI設定
- [ ] プロジェクト参照

### ViewModel
- [ ] MainViewModel実装
- [ ] TrackViewModel実装
- [ ] コマンド実装
- [ ] プロパティバインディング

### UI
- [ ] MainWindow.xaml実装
- [ ] データバインディング
- [ ] コマンドバインディング
- [ ] スタイル設定

### 統合
- [ ] 実機テスト
- [ ] エラーハンドリング
- [ ] UI/UX改善
- [ ] ドキュメント作成

### 検証
- [ ] ビルド成功
- [ ] 全機能動作確認
- [ ] MVP基準達成

---

## ?? Phase 5 完成イメージ

```
????????????????????????????????????????????
?                                          ?
?         ArchiveOne - CD Ripper           ?
?                                          ?
?  CD Drive: [D:      ▼] [Refresh] [Load] ?
?                                          ?
?  ┌────────────────────────────────────┐ ?
?  │ ? Track 1   03:45   Track 1   ?   │ ?
?  │ ? Track 2   04:12   Track 2        │ ?
?  │ ? Track 3   03:58   Track 3        │ ?
?  │ ? Track 4   05:23   Track 4        │ ?
?  └────────────────────────────────────┘ ?
?                                          ?
?  [????????????????????] 85.3%            ?
?  Ripping Track 3...                      ?
?                                          ?
?                        [Start Ripping]   ?
?                                          ?
????????????????????????????????????????????
```

---

**Phase 5実装計画: 完成** ?

**MVP達成への道筋が明確になりました！** ??
