using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ArchiveOne.Presentation.ViewModels;
using ArchiveOne.Presentation.Services;

namespace ArchiveOne.Presentation.Views;
public sealed partial class SettingsView : UserControl
{
    public SettingsViewModel ViewModel { get; }
    private readonly Window _owner;
    public SettingsView(SettingsViewModel viewModel, Window owner)
    { ViewModel = viewModel; _owner = owner; InitializeComponent(); }
    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private async void OnBrowseClick(object sender, RoutedEventArgs args)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_owner));
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null) ViewModel.OutputDirectory = folder.Path;
        }
        catch (Exception ex) { ViewModel.StatusMessage = UiText.Get("FolderPickerError", ex.Message); }
    }
}