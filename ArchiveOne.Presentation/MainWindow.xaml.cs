using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ArchiveOne.Presentation.ViewModels;
using System.ComponentModel;
using ArchiveOne.Domain.Entities;
using System.Diagnostics;

namespace ArchiveOne.Presentation;

/// <summary>
/// The main window of the application.
/// </summary>
public sealed partial class MainWindow : Window
{
    /// <summary>
    /// Gets the view model for this window.
    /// </summary>
    public MainViewModel ViewModel { get; }

    /// <summary>
    /// Initializes a new instance of the MainWindow class.
    /// </summary>
    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        Debug.WriteLine("[MainWindow] Initializing...");

        // WinUI 3でウィンドウサイズを設定
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        
        // ウィンドウサイズの設定（サイドバーレイアウト + 複数エンコーダー情報表示用）
        // 幅: 1430px (サイドバー380px + メイン1050px)
        // 高さ: 900px (複数スクロール考慮)
        appWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 1430, Height = 900 });
        
        // リサイズ設定
        var presenter = appWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
        if (presenter != null)
        {
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
            presenter.IsMinimizable = true;
        }

        Debug.WriteLine("[MainWindow] Window size set to 1430x900 with resize enabled");

        // ウィンドウクローズイベントをフック
        this.Closed += OnWindowClosed;

        // 手動イベント接続
        DetectDrivesButton.Click += async (s, e) =>
        {
            Debug.WriteLine("[MainWindow] DetectDrivesButton clicked");
            await ViewModel.LoadDrivesCommand.ExecuteAsync(null);
        };

        LoadDiscButton.Click += async (s, e) =>
        {
            Debug.WriteLine("[MainWindow] LoadDiscButton clicked");
            await ViewModel.LoadDiscCommand.ExecuteAsync(null);
        };

        StartRipButton.Click += async (s, e) =>
        {
            Debug.WriteLine("[MainWindow] StartRipButton clicked");
            await ViewModel.StartRipCommand.ExecuteAsync(null);
        };

        CancelRipButton.Click += (s, e) =>
        {
            Debug.WriteLine("[MainWindow] CancelRipButton clicked");
            ViewModel.CancelRipCommand.Execute(null);
        };

        SelectAllButton.Click += (s, e) =>
        {
            Debug.WriteLine("[MainWindow] SelectAllButton clicked");
            ViewModel.SelectAllTracksCommand.Execute(null);
        };

        DeselectAllButton.Click += (s, e) =>
        {
            Debug.WriteLine("[MainWindow] DeselectAllButton clicked");
            ViewModel.DeselectAllTracksCommand.Execute(null);
        };

        BrowseOutputDirectoryButton.Click += async (s, e) =>
        {
            Debug.WriteLine("[MainWindow] BrowseOutputDirectoryButton clicked");
            await BrowseOutputDirectoryAsync();
        };

        DrivesComboBox.SelectionChanged += (s, e) =>
        {
            if (DrivesComboBox.SelectedItem is CdDriveInfo selectedDrive)
            {
                Debug.WriteLine($"[MainWindow] Drive selected: {selectedDrive.DisplayName}");
                ViewModel.SelectedDrive = selectedDrive;
            }
        };

        OutputDirectoryTextBox.TextChanged += (s, e) =>
        {
            Debug.WriteLine($"[MainWindow] Output directory changed: {OutputDirectoryTextBox.Text}");
            ViewModel.OutputDirectory = OutputDirectoryTextBox.Text;
        };

        // プロパティ変更監視
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;

        Debug.WriteLine("[MainWindow] Event handlers registered");

        // 初期状態の設定
        UpdateUI();

        Debug.WriteLine("[MainWindow] Initialization complete");
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Debug.WriteLine("[MainWindow] Window closing - cleaning up resources");

        // イベントハンドラーの解除
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        Debug.WriteLine("[MainWindow] PropertyChanged event unsubscribed");

        // ViewModelの破棄
        if (ViewModel is IDisposable disposable)
        {
            disposable.Dispose();
            Debug.WriteLine("[MainWindow] ViewModel disposed");
        }

        Debug.WriteLine("[MainWindow] Window cleanup completed");
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Debug.WriteLine($"[MainWindow] ViewModel property changed: {e.PropertyName}");

        // UI更新はUIスレッドで実行する必要がある
        DispatcherQueue.TryEnqueue(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(ViewModel.StatusMessage):
                    Debug.WriteLine($"[MainWindow] Updating status: {ViewModel.StatusMessage}");
                    StatusTextBlock.Text = ViewModel.StatusMessage;
                    break;
                case nameof(ViewModel.AvailableDrives):
                    Debug.WriteLine($"[MainWindow] Updating drives list: {ViewModel.AvailableDrives.Count} drives");
                    UpdateDrivesComboBox();
                    break;
                case nameof(ViewModel.Tracks):
                    Debug.WriteLine($"[MainWindow] Updating tracks list: {ViewModel.Tracks.Count} tracks");
                    UpdateTracksListView();
                    UpdateTrackCountDisplay();
                    break;
                case nameof(ViewModel.OutputDirectory):
                    if (OutputDirectoryTextBox.Text != ViewModel.OutputDirectory)
                    {
                        Debug.WriteLine($"[MainWindow] Updating output directory: {ViewModel.OutputDirectory}");
                        OutputDirectoryTextBox.Text = ViewModel.OutputDirectory;
                    }
                    break;
                case nameof(ViewModel.SelectedDrive):
                    if (DrivesComboBox.SelectedItem as CdDriveInfo != ViewModel.SelectedDrive)
                    {
                        Debug.WriteLine($"[MainWindow] Updating selected drive: {ViewModel.SelectedDrive?.DisplayName ?? "None"}");
                        DrivesComboBox.SelectedItem = ViewModel.SelectedDrive;
                    }
                    break;
                case nameof(ViewModel.EncoderConfigs):
                    Debug.WriteLine($"[MainWindow] Updating encoder configs: {ViewModel.EncoderConfigs.Count} encoders");
                    UpdateEncoderConfigs();
                    break;
                case nameof(ViewModel.CanLoadDisc):
                    Debug.WriteLine($"[MainWindow] CanLoadDisc changed: {ViewModel.CanLoadDisc}");
                    LoadDiscButton.IsEnabled = ViewModel.CanLoadDisc;
                    break;
                case nameof(ViewModel.CanStartRip):
                    Debug.WriteLine($"[MainWindow] CanStartRip changed: {ViewModel.CanStartRip}");
                    StartRipButton.IsEnabled = ViewModel.CanStartRip;
                    break;
                case nameof(ViewModel.IsLoading):
                    Debug.WriteLine($"[MainWindow] IsLoading changed: {ViewModel.IsLoading}");
                    DetectDrivesButton.IsEnabled = !ViewModel.IsLoading;
                    LoadDiscButton.IsEnabled = !ViewModel.IsLoading && ViewModel.CanLoadDisc;
                    StartRipButton.IsEnabled = !ViewModel.IsLoading && ViewModel.CanStartRip;
                    break;
                case nameof(ViewModel.IsRipping):
                    Debug.WriteLine($"[MainWindow] IsRipping changed: {ViewModel.IsRipping}");
                    StartRipButton.Visibility = ViewModel.IsRipping ? Visibility.Collapsed : Visibility.Visible;
                    CancelRipButton.Visibility = ViewModel.IsRipping ? Visibility.Visible : Visibility.Collapsed;
                    CancelRipButton.IsEnabled = ViewModel.IsRipping;
                    break;
                case nameof(ViewModel.OverallProgress):
                    Debug.WriteLine($"[MainWindow] OverallProgress changed: {ViewModel.OverallProgress:F1}%");
                    OverallProgressBar.Value = ViewModel.OverallProgress;
                    break;
            }
        });
    }

    private void UpdateUI()
    {
        Debug.WriteLine("[MainWindow] UpdateUI called");
        UpdateDrivesComboBox();
        UpdateTracksListView();
        UpdateTrackCountDisplay();
        UpdateEncoderConfigs();
        StatusTextBlock.Text = ViewModel.StatusMessage;
        OutputDirectoryTextBox.Text = ViewModel.OutputDirectory;
        LoadDiscButton.IsEnabled = ViewModel.CanLoadDisc;
        StartRipButton.IsEnabled = ViewModel.CanStartRip;
        StartRipButton.Visibility = Visibility.Visible;
        CancelRipButton.Visibility = Visibility.Collapsed;
        CancelRipButton.IsEnabled = false;
        OverallProgressBar.Value = ViewModel.OverallProgress;
        Debug.WriteLine($"[MainWindow] Initial state - CanLoadDisc: {ViewModel.CanLoadDisc}, CanStartRip: {ViewModel.CanStartRip}");
    }

    private void UpdateDrivesComboBox()
    {
        Debug.WriteLine($"[MainWindow] UpdateDrivesComboBox - Count: {ViewModel.AvailableDrives.Count}");
        DrivesComboBox.ItemsSource = ViewModel.AvailableDrives;
        if (ViewModel.SelectedDrive != null)
        {
            Debug.WriteLine($"[MainWindow] Setting selected drive: {ViewModel.SelectedDrive.DisplayName}");
            DrivesComboBox.SelectedItem = ViewModel.SelectedDrive;
        }
    }

    private void UpdateTracksListView()
    {
        Debug.WriteLine($"[MainWindow] UpdateTracksListView - Count: {ViewModel.Tracks.Count}");
        TracksListView.ItemsSource = ViewModel.Tracks;
    }

    private void UpdateTrackCountDisplay()
    {
        var trackCount = ViewModel.Tracks.Count;
        var selectedCount = ViewModel.Tracks.Count(t => t.IsSelected);
        
        if (trackCount == 0)
        {
            TrackCountTextBlock.Text = "Select tracks to rip";
        }
        else
        {
            TrackCountTextBlock.Text = $"{trackCount} track(s) loaded, {selectedCount} selected";
        }
        
        Debug.WriteLine($"[MainWindow] Track count display updated: {TrackCountTextBlock.Text}");
    }

    private void UpdateEncoderConfigs()
    {
        Debug.WriteLine($"[MainWindow] UpdateEncoderConfigs - Count: {ViewModel.EncoderConfigs.Count}");
        
        // Bind encoder configs to ItemsControl
        EncodersItemsControl.ItemsSource = ViewModel.EncoderConfigs;
        
        foreach (var encoder in ViewModel.EncoderConfigs)
        {
            Debug.WriteLine($"[MainWindow] Encoder: {encoder.EncoderName} - Enabled: {encoder.IsEnabled}");
        }
    }

    /// <summary>
    /// Handles the settings button click for encoder configurations.
    /// </summary>
    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is EncoderConfigViewModel encoderConfig)
        {
            Debug.WriteLine($"[MainWindow] Settings button clicked for {encoderConfig.EncoderName}");
            encoderConfig.ToggleSettings();
        }
    }

    private async Task BrowseOutputDirectoryAsync()
    {
        try
        {
            Debug.WriteLine("[MainWindow] Opening folder picker");

            // WinUI 3のFolderPickerを使用
            var folderPicker = new Windows.Storage.Pickers.FolderPicker();
            
            // ウィンドウハンドルを初期化
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hWnd);
            
            // ファイル種別フィルタ（フォルダーピッカーには必須）
            folderPicker.FileTypeFilter.Add("*");
            
            // フォルダーピッカーを表示
            var folder = await folderPicker.PickSingleFolderAsync();
            
            if (folder != null)
            {
                Debug.WriteLine($"[MainWindow] Folder selected: {folder.Path}");
                ViewModel.OutputDirectory = folder.Path;
                OutputDirectoryTextBox.Text = folder.Path;
            }
            else
            {
                Debug.WriteLine("[MainWindow] Folder selection cancelled");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MainWindow] Error opening folder picker: {ex.Message}");
        }
    }
}
