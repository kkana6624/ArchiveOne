using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ArchiveOne.Presentation.ViewModels;
using ArchiveOne.Presentation.Services;

namespace ArchiveOne.Presentation.Views;
public sealed partial class MetadataView : UserControl
{
    public MetadataViewModel ViewModel { get; }
    public CdRipperViewModel Session => ViewModel.Session;
    public MetadataView(MetadataViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); }

    private async void OnDiscardClick(object sender, RoutedEventArgs args)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = UiText.Get("DiscardTitle"), Content = UiText.Get("DiscardMessage"),
            PrimaryButtonText = UiText.Get("DiscardAction"), CloseButtonText = UiText.Get("KeepEditing"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = ActualTheme
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(dialog, "DiscardDialog");
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) ViewModel.DiscardEditsCommand.Execute(null);
    }
}