using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ArchiveOne.Presentation.ViewModels;
using ArchiveOne.Presentation.Views;

namespace ArchiveOne.Presentation;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }
    private readonly Dictionary<string, UserControl> _pages = [];
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        SystemBackdrop = new MicaBackdrop();
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(1240 * scale), (int)(820 * scale)));
        ApplyTheme();
        ViewModel.SettingsVM.PropertyChanged += OnSettingsChanged;
        Navigation.SelectedItem = RipNavigation;
        Closed += (_, _) => ViewModel.SettingsVM.PropertyChanged -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(SettingsViewModel.ThemeIndex)) ApplyTheme(); }

    private void ApplyTheme() => Root.RequestedTheme = ViewModel.SettingsVM.ThemeIndex switch
    { 1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default };

    private void OnNavigationChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag }) return;
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "metadata" => new MetadataView(ViewModel.MetadataVM),
                "settings" => new SettingsView(ViewModel.SettingsVM, this),
                _ => new CdRipperView(ViewModel.CdRipperVM)
            };
            _pages.Add(tag, page);
        }
        PageHost.Content = page;
    }
}