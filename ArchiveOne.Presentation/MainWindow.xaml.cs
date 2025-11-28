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

    private bool _isResizingSidebar = false;
    private double _sidebarStartWidth = 0;
    private double _startX = 0;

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
        
        // ウィンドウサイズの設定（サイドバーレイアウト用に最小幅を広めに）
        appWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 1000, Height = 700 });
        
        // リサイズ設定
        var presenter = appWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
        if (presenter != null)
        {
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
            presenter.IsMinimizable = true;
        }

        Debug.WriteLine("[MainWindow] Window size set to 1000x700 with resize enabled");

        // GridSplitterのイベントハンドラー（XAMLでx:Nameを指定）
        SplitterElement.PointerPressed += Splitter_PointerPressed;
        SplitterElement.PointerMoved += Splitter_PointerMoved;
        SplitterElement.PointerReleased += Splitter_PointerReleased;
        SplitterElement.PointerCaptureLost += Splitter_PointerCaptureLost;
        SplitterElement.PointerEntered += Splitter_PointerEntered;
        SplitterElement.PointerExited += Splitter_PointerExited;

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

    // GridSplitter イベントハンドラー
    private void Splitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var splitter = sender as Grid;
        if (splitter != null)
        {
            _isResizingSidebar = true;
            var position = e.GetCurrentPoint(splitter).Position;
            _startX = position.X;
            
            var parent = splitter.Parent as Grid;
            if (parent != null && parent.ColumnDefinitions.Count > 0)
            {
                _sidebarStartWidth = parent.ColumnDefinitions[0].ActualWidth;
            }
            
            splitter.CapturePointer(e.Pointer);
            e.Handled = true;
        }
    }

    private void Splitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_isResizingSidebar)
        {
            var splitter = sender as Grid;
            var position = e.GetCurrentPoint(splitter).Position;
            var deltaX = position.X - _startX;
            
            var parent = splitter?.Parent as Grid;
            if (parent != null && parent.ColumnDefinitions.Count > 0)
            {
                var newWidth = _sidebarStartWidth + deltaX;
                var minWidth = parent.ColumnDefinitions[0].MinWidth;
                var maxWidth = parent.ColumnDefinitions[0].MaxWidth;
                
                if (newWidth >= minWidth && newWidth <= maxWidth)
                {
                    parent.ColumnDefinitions[0].Width = new GridLength(newWidth);
                }
            }
            
            e.Handled = true;
        }
    }

    private void Splitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_isResizingSidebar)
        {
            _isResizingSidebar = false;
            var splitter = sender as Grid;
            splitter?.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }
    }

    private void Splitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isResizingSidebar = false;
    }

    private void Splitter_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        var splitter = sender as Grid;
        if (splitter != null)
        {
            splitter.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                Microsoft.UI.Colors.Gray) { Opacity = 0.3 };
            
            // WinUI 3ではWindow.Current.CoreWindowが利用できないため、
            // カーソル変更は省略し、背景色の変更で視覚的フィードバックを提供
            // 代替案: ProtectedCursorを使用するが、Gridには直接適用できない
        }
    }

    private void Splitter_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingSidebar)
        {
            var splitter = sender as Grid;
            if (splitter != null)
            {
                splitter.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                    Microsoft.UI.Colors.Transparent);
            }
        }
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
        StatusTextBlock.Text = ViewModel.StatusMessage;
        OutputDirectoryTextBox.Text = ViewModel.OutputDirectory;
        LoadDiscButton.IsEnabled = ViewModel.CanLoadDisc;
        StartRipButton.IsEnabled = ViewModel.CanStartRip;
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
}
