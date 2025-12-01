using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ArchiveOne.Presentation.ViewModels;
using System.Diagnostics;

namespace ArchiveOne.Presentation;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }

    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        Debug.WriteLine("[MainWindow] Initializing...");

        // Window size setup
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        
        appWindow.Resize(new Windows.Graphics.SizeInt32 { Width = 1430, Height = 900 });
        
        var presenter = appWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
        if (presenter != null)
        {
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
            presenter.IsMinimizable = true;
        }

        // Window close event
        this.Closed += OnWindowClosed;

        Debug.WriteLine("[MainWindow] Initialization complete");
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Debug.WriteLine("[MainWindow] Window closing - cleaning up resources");

        if (ViewModel is IDisposable disposable)
        {
            disposable.Dispose();
            Debug.WriteLine("[MainViewModel] ViewModel disposed");
        }

        Debug.WriteLine("[MainWindow] Window cleanup completed");
    }
}
