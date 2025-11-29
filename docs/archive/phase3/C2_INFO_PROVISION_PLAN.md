# C2情報提供機能 - 段階的実装計画

## ?? 概要

### 目的
ユーザーにドライブのC2サポート状況を通知し、リッピング戦略を明示する。

### 実装アプローチ
**段階的実装（ハイブリッド案）**
- **Phase 3（Step 3.3）**: 基本情報提供（ログ + 進捗報告）
- **Phase 5（UI統合）**: リッチUX（ダイアログ + ステータス表示）

---

## ?? Phase 3（Step 3.3）での実装

### 実装内容

#### 1. RippingProgress の拡張
```csharp
// ArchiveOne.Application/Services/SecureRipperService.cs

public readonly record struct RippingProgress
{
    // 既存フィールド
    public required int CurrentSector { get; init; }
    public required int TotalSectors { get; init; }
    public required int ErrorCount { get; init; }
    public required int RetryCount { get; init; }
    
    // 新規追加（Phase 3.3）
    public required bool C2Supported { get; init; }
    public required string RippingStrategy { get; init; }
}
```

**目的:**
- リッピング状況の可視化
- Phase 5でのUI統合準備
- 進捗報告の拡張

#### 2. ログ出力の追加
```csharp
public async Task<Result<byte[]>> ReadTrackSecurelyAsync(
    Track track,
    IProgress<RippingProgress>? progress = null,
    CancellationToken ct = default)
{
    // C2サポート確認
    bool supportsC2 = await _drive.SupportsC2Async(ct);
    
    // リッピング戦略の決定
    string strategy = supportsC2 
        ? "C2 Error Detection" 
        : "Multiple-Read Verification";
    
    // ログ出力
    _logger.LogInformation($"Starting secure ripping for Track {track.Number}");
    _logger.LogInformation($"Drive C2 support: {supportsC2}");
    _logger.LogInformation($"Ripping strategy: {strategy}");
    _logger.LogInformation($"Bulk sector count: {BulkSectorCount} (EAC-compatible)");
    
    // ... リッピング処理
}
```

**出力例:**
```
[2025-01-XX 10:00:00] Information: Starting secure ripping for Track 1
[2025-01-XX 10:00:00] Information: Drive C2 support: False
[2025-01-XX 10:00:00] Information: Ripping strategy: Multiple-Read Verification
[2025-01-XX 10:00:00] Information: Bulk sector count: 26 (EAC-compatible)
```

#### 3. 進捗報告の拡張
```csharp
// 初回進捗報告
progress?.Report(new RippingProgress
{
    CurrentSector = 0,
    TotalSectors = totalSectors,
    ErrorCount = 0,
    RetryCount = 0,
    C2Supported = supportsC2,
    RippingStrategy = strategy
});

// 各進捗報告
progress?.Report(new RippingProgress
{
    CurrentSector = sector - startSector + remainingSectors,
    TotalSectors = totalSectors,
    ErrorCount = errorCount,
    RetryCount = retryCount,
    C2Supported = supportsC2,
    RippingStrategy = strategy
});
```

### テストの追加

#### 単体テスト
```csharp
[Fact]
public async Task ReadTrackSecurelyAsync_ShouldReportC2Status()
{
    // Arrange
    var mockDrive = Substitute.For<ICdDrive>();
    mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
    mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
        .Returns(Result<byte[]>.Success(new byte[2352 * 26]));
    
    var logger = Substitute.For<ILogger<SecureRipperService>>();
    var service = new SecureRipperService(mockDrive, logger);
    var track = new Track(1, 150, 150 + 26, TrackType.Audio);
    
    RippingProgress? reportedProgress = null;
    var progress = new Progress<RippingProgress>(p => reportedProgress = p);
    
    // Act
    var result = await service.ReadTrackSecurelyAsync(track, progress);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    reportedProgress.Should().NotBeNull();
    reportedProgress!.Value.C2Supported.Should().BeFalse();
    reportedProgress.Value.RippingStrategy.Should().Be("Multiple-Read Verification");
    
    // Verify logging
    logger.Received().LogInformation(Arg.Is<string>(s => s.Contains("Drive C2 support: False")));
    logger.Received().LogInformation(Arg.Is<string>(s => s.Contains("Ripping strategy: Multiple-Read Verification")));
}
```

#### 統合テスト
```csharp
[Fact]
public async Task ReadTrackSecurelyAsync_ShouldReportProgressWithC2Info()
{
    // Arrange
    var mockDrive = Substitute.For<ICdDrive>();
    mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
    mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
        .Returns(Result<byte[]>.Success(new byte[2352 * 26]));
    
    var logger = Substitute.For<ILogger<SecureRipperService>>();
    var service = new SecureRipperService(mockDrive, logger);
    var track = new Track(1, 150, 150 + 26, TrackType.Audio);
    
    var progressReports = new List<RippingProgress>();
    var progress = new Progress<RippingProgress>(p => progressReports.Add(p));
    
    // Act
    var result = await service.ReadTrackSecurelyAsync(track, progress);
    
    // Assert
    result.IsSuccess.Should().BeTrue();
    progressReports.Should().NotBeEmpty();
    
    // 全ての進捗報告にC2情報が含まれていることを確認
    progressReports.Should().OnlyContain(p => p.C2Supported == false);
    progressReports.Should().OnlyContain(p => p.RippingStrategy == "Multiple-Read Verification");
}
```

### 完了条件
- [ ] RippingProgress に C2Supported フィールド追加
- [ ] RippingProgress に RippingStrategy フィールド追加
- [ ] ログ出力の実装
- [ ] 進捗報告の拡張
- [ ] 単体テストの作成
- [ ] 統合テストの作成
- [ ] 実機でのログ出力確認

### 所要時間
**合計: 45分**
- RippingProgress 拡張: 15分
- ログ出力追加: 15分
- テスト追加: 15分

---

## ?? Phase 5（UI統合）での拡張

### 実装内容

#### 1. DriveCapabilities 完全実装
```csharp
// ArchiveOne.Domain/Entities/DriveCapabilities.cs
public sealed record DriveCapabilities
{
    public required bool SupportsC2ErrorDetection { get; init; }
    public required string DeviceModel { get; init; }
    public required string DriverVersion { get; init; }
    public required int MaxBulkSectorCount { get; init; }
    public required RippingStrategy RecommendedStrategy { get; init; }
}

public enum RippingStrategy
{
    C2ErrorDetection,
    MultipleReadVerification
}

// ICdDrive への追加
public interface ICdDrive
{
    // 既存メソッド
    // ...
    
    // 新規追加
    Task<Result<DriveCapabilities>> GetCapabilitiesAsync(CancellationToken cancellationToken = default);
}

// WindowsCdDriveAdapter の実装
public async Task<Result<DriveCapabilities>> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
{
    return await Task.Run(() =>
    {
        try
        {
            using var handle = OpenDrive();
            if (handle.IsInvalid)
            {
                return Result<DriveCapabilities>.Failure(
                    new Error(ErrorCodes.DriveNotReady, $"Cannot open drive {DriveLetter}")
                );
            }

            // IOCTL_STORAGE_QUERY_PROPERTY でデバイス情報取得
            string deviceModel = GetDeviceModel(handle);
            string driverVersion = GetDriverVersion(handle);

            var capabilities = new DriveCapabilities
            {
                SupportsC2ErrorDetection = false, // 保守的
                DeviceModel = deviceModel,
                DriverVersion = driverVersion,
                MaxBulkSectorCount = 26,
                RecommendedStrategy = RippingStrategy.MultipleReadVerification
            };

            return Result<DriveCapabilities>.Success(capabilities);
        }
        catch (Exception ex)
        {
            return Result<DriveCapabilities>.Failure(
                new Error(ErrorCodes.UnknownError, $"Error getting drive capabilities: {ex.Message}")
            );
        }
    }, cancellationToken);
}
```

**所要時間**: 1.5時間

#### 2. MainViewModel の実装
```csharp
// ArchiveOne.Presentation/ViewModels/MainViewModel.cs
public partial class MainViewModel : ObservableObject
{
    private readonly ISecureRipperService _ripperService;
    private readonly ICdDrive _drive;
    
    [ObservableProperty]
    private string _driveModel = string.Empty;
    
    [ObservableProperty]
    private string _c2SupportedText = "Unknown";
    
    [ObservableProperty]
    private string _rippingStrategyText = "Unknown";
    
    [ObservableProperty]
    private int _progressPercentage;
    
    [ObservableProperty]
    private int _errorCount;
    
    [ObservableProperty]
    private int _retryCount;
    
    [RelayCommand]
    private async Task StartRippingAsync()
    {
        // 1. ドライブ情報取得
        var capabilitiesResult = await _drive.GetCapabilitiesAsync();
        if (capabilitiesResult.IsFailure)
        {
            await ShowErrorDialogAsync("ドライブ情報の取得に失敗しました。");
            return;
        }
        
        var capabilities = capabilitiesResult.Value;
        
        // 2. ステータスバー更新
        DriveModel = capabilities.DeviceModel;
        C2SupportedText = capabilities.SupportsC2ErrorDetection ? "Yes" : "No";
        RippingStrategyText = capabilities.RecommendedStrategy.ToString();
        
        // 3. C2非対応時の確認ダイアログ
        if (!capabilities.SupportsC2ErrorDetection)
        {
            var dialog = new ContentDialog
            {
                Title = "C2エラー検知非対応",
                Content = $"このドライブ ({capabilities.DeviceModel}) は " +
                         "C2エラー検知に対応していません。\n\n" +
                         "多数決方式で読み取りを行います。\n" +
                         "読み取りに時間がかかる場合があります。\n\n" +
                         "続行しますか？",
                PrimaryButtonText = "続行",
                CloseButtonText = "キャンセル",
                DefaultButton = ContentDialogButton.Primary
            };
            
            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary)
            {
                return; // キャンセル
            }
        }
        
        // 4. リッピング開始
        var progress = new Progress<RippingProgress>(p =>
        {
            // UI更新（Step 3.3で実装した進捗報告を利用）
            ProgressPercentage = (int)((double)p.CurrentSector / p.TotalSectors * 100);
            ErrorCount = p.ErrorCount;
            RetryCount = p.RetryCount;
            
            // C2情報は既に取得済みだが、進捗報告からも更新可能
            C2SupportedText = p.C2Supported ? "Yes" : "No";
            RippingStrategyText = p.RippingStrategy;
        });
        
        var track = SelectedTrack; // 選択されたトラック
        var rippingResult = await _ripperService.ReadTrackSecurelyAsync(track, progress);
        
        if (rippingResult.IsFailure)
        {
            await ShowErrorDialogAsync($"リッピングに失敗しました: {rippingResult.Error!.Value.Message}");
            return;
        }
        
        // 5. 完了通知
        await ShowSuccessDialogAsync("リッピングが完了しました。");
    }
    
    private async Task ShowErrorDialogAsync(string message)
    {
        var dialog = new ContentDialog
        {
            Title = "エラー",
            Content = message,
            CloseButtonText = "OK"
        };
        await dialog.ShowAsync();
    }
    
    private async Task ShowSuccessDialogAsync(string message)
    {
        var dialog = new ContentDialog
        {
            Title = "完了",
            Content = message,
            CloseButtonText = "OK"
        };
        await dialog.ShowAsync();
    }
}
```

**所要時間**: 1時間

#### 3. UI (XAML) の実装
```xaml
<!-- MainWindow.xaml -->
<Window>
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto" /> <!-- ドライブ情報 -->
            <RowDefinition Height="*" />    <!-- トラックリスト -->
            <RowDefinition Height="Auto" /> <!-- 進捗バー -->
            <RowDefinition Height="Auto" /> <!-- ステータスバー -->
        </Grid.RowDefinitions>
        
        <!-- ドライブ情報パネル -->
        <StackPanel Grid.Row="0" Margin="10" Background="{ThemeResource CardBackgroundFillColorDefaultBrush}" Padding="10">
            <TextBlock Text="Drive Information" FontWeight="Bold" FontSize="16" Margin="0,0,0,10"/>
            <Grid>
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="Auto" />
                    <ColumnDefinition Width="*" />
                </Grid.ColumnDefinitions>
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto" />
                    <RowDefinition Height="Auto" />
                    <RowDefinition Height="Auto" />
                </Grid.RowDefinitions>
                
                <TextBlock Grid.Row="0" Grid.Column="0" Text="Model: " />
                <TextBlock Grid.Row="0" Grid.Column="1" Text="{Binding DriveModel}" />
                
                <TextBlock Grid.Row="1" Grid.Column="0" Text="C2 Support: " />
                <TextBlock Grid.Row="1" Grid.Column="1">
                    <Run Text="{Binding C2SupportedText}" />
                    <Run Text=" " />
                    <Run Text="?" Foreground="Green" Visibility="{Binding C2Supported, Converter={StaticResource BoolToVisibilityConverter}}" />
                    <Run Text="?" Foreground="Red" Visibility="{Binding C2NotSupported, Converter={StaticResource BoolToVisibilityConverter}}" />
                </TextBlock>
                
                <TextBlock Grid.Row="2" Grid.Column="0" Text="Strategy: " />
                <TextBlock Grid.Row="2" Grid.Column="1" Text="{Binding RippingStrategyText}" />
            </Grid>
        </StackPanel>
        
        <!-- トラックリスト -->
        <ListView Grid.Row="1" ItemsSource="{Binding Tracks}" SelectedItem="{Binding SelectedTrack, Mode=TwoWay}">
            <!-- トラックリストの内容 -->
        </ListView>
        
        <!-- 進捗バー -->
        <StackPanel Grid.Row="2" Margin="10">
            <ProgressBar Value="{Binding ProgressPercentage}" Maximum="100" Height="20" />
            <StackPanel Orientation="Horizontal" Margin="0,5,0,0">
                <TextBlock Text="Status: " />
                <TextBlock Text="{Binding RippingStrategyText}" FontWeight="Bold" />
                <TextBlock Text=" | Errors: " Margin="10,0,0,0" />
                <TextBlock Text="{Binding ErrorCount}" />
                <TextBlock Text=" | Retries: " Margin="10,0,0,0" />
                <TextBlock Text="{Binding RetryCount}" />
            </StackPanel>
        </StackPanel>
        
        <!-- ステータスバー -->
        <Grid Grid.Row="3" Background="{ThemeResource SystemControlBackgroundBaseLowBrush}" Height="30">
            <TextBlock Text="{Binding StatusBarText}" VerticalAlignment="Center" Margin="10,0" />
        </Grid>
    </Grid>
</Window>
```

**所要時間**: 1時間

### 完了条件
- [ ] DriveCapabilities 完全実装
- [ ] GetCapabilitiesAsync 実装
- [ ] MainViewModel 実装
- [ ] 確認ダイアログ実装
- [ ] ドライブ情報パネル実装
- [ ] リアルタイムステータス表示
- [ ] UI統合テスト

### 所要時間
**合計: 3.5時間**
- DriveCapabilities 完全実装: 1.5時間
- MainViewModel 実装: 1時間
- UI (XAML) 実装: 1時間

---

## ?? 段階的実装のメリット

### Phase 3での利点
1. ? **最小限の工数**: 45分の追加工数
2. ? **即座の価値提供**: ログとコンソール出力で情報提供
3. ? **Phase 5への準備**: 進捗報告でC2情報を含める
4. ? **デバッグ情報**: 開発中の動作確認が容易

### Phase 5での利点
1. ? **リッチUX**: ダイアログとステータス表示
2. ? **ユーザー選択肢**: 確認ダイアログで継続/中止を選択
3. ? **詳細情報**: デバイスモデル、ドライババージョンなど
4. ? **既存機能の活用**: Step 3.3の進捗報告を再利用

### 全体の利点
1. ? **段階的な価値提供**: Phase 3で基本、Phase 5で完全
2. ? **柔軟な実装**: Phase 3のスコープを最小限に保つ
3. ? **拡張性**: 将来のC2完全実装への準備
4. ? **ユーザーフレンドリー**: 情報の透明性向上

---

## ? 実装判断サマリー

### Phase 3（Step 3.3）
**実装**: ? **推奨**
- RippingProgress 拡張
- ログ出力追加
- 進捗報告でC2情報通知
- 工数: +45分

### Phase 5（UI統合）
**実装**: ? **推奨**
- DriveCapabilities 完全実装
- 確認ダイアログ
- ドライブ情報パネル
- リアルタイムステータス
- 工数: 3.5時間

### 総合評価
**アプローチ**: ? **段階的実装（ハイブリッド案）採用**

**理由:**
- Phase 3での追加工数が少ない（45分）
- 即座に基本情報を提供できる
- Phase 5でリッチUXを実現
- ユーザーフレンドリーな段階的改善

---

**C2情報提供機能: Phase 3で基本実装、Phase 5で完全実装** ?
