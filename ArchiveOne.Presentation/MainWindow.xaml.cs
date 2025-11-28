using Microsoft.UI.Xaml;
using ArchiveOne.Presentation.ViewModels;
using System.ComponentModel;
using ArchiveOne.Domain.Entities;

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

        // WinUI 3でウィンドウサイズを設定
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        appWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 800, Height = 600 });

        // 手動イベント接続
        DetectDrivesButton.Click += async (s, e) =>
            await ViewModel.LoadDrivesCommand.ExecuteAsync(null);

        LoadDiscButton.Click += async (s, e) =>
            await ViewModel.LoadDiscCommand.ExecuteAsync(null);

        StartRipButton.Click += async (s, e) =>
            await ViewModel.StartRipCommand.ExecuteAsync(null);

        DrivesComboBox.SelectionChanged += (s, e) =>
        {
            if (DrivesComboBox.SelectedItem is CdDriveInfo selectedDrive)
            {
                ViewModel.SelectedDrive = selectedDrive;
            }
        };

        OutputDirectoryTextBox.TextChanged += (s, e) =>
        {
            ViewModel.OutputDirectory = OutputDirectoryTextBox.Text;
        };

        // プロパティ変更監視
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;

        // 初期状態の設定
        UpdateUI();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // UI更新はUIスレッドで実行する必要がある
        DispatcherQueue.TryEnqueue(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(ViewModel.StatusMessage):
                    StatusTextBlock.Text = ViewModel.StatusMessage;
                    break;
                case nameof(ViewModel.AvailableDrives):
                    UpdateDrivesComboBox();
                    break;
                case nameof(ViewModel.Tracks):
                    UpdateTracksListView();
                    break;
                case nameof(ViewModel.OutputDirectory):
                    if (OutputDirectoryTextBox.Text != ViewModel.OutputDirectory)
                    {
                        OutputDirectoryTextBox.Text = ViewModel.OutputDirectory;
                    }
                    break;
                case nameof(ViewModel.SelectedDrive):
                    if (DrivesComboBox.SelectedItem as CdDriveInfo != ViewModel.SelectedDrive)
                    {
                        DrivesComboBox.SelectedItem = ViewModel.SelectedDrive;
                    }
                    break;
            }
        });
    }

    private void UpdateUI()
    {
        UpdateDrivesComboBox();
        UpdateTracksListView();
        StatusTextBlock.Text = ViewModel.StatusMessage;
        OutputDirectoryTextBox.Text = ViewModel.OutputDirectory;
    }

    private void UpdateDrivesComboBox()
    {
        DrivesComboBox.ItemsSource = ViewModel.AvailableDrives.ToList();
        if (ViewModel.SelectedDrive != null)
        {
            DrivesComboBox.SelectedItem = ViewModel.SelectedDrive;
        }
    }

    private void UpdateTracksListView()
    {
        TracksListView.ItemsSource = ViewModel.Tracks.ToList();
    }
}
