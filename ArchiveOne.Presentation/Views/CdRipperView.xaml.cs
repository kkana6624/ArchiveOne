using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ArchiveOne.Presentation.ViewModels;

namespace ArchiveOne.Presentation.Views;
public sealed partial class CdRipperView : UserControl
{
    public CdRipperViewModel ViewModel { get; }
    public SettingsViewModel Settings => ViewModel.Settings;
    public CdRipperView(CdRipperViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); }
    public static Visibility WhenEmpty(bool hasItems) => hasItems ? Visibility.Collapsed : Visibility.Visible;
    public static InfoBarSeverity Severity(bool hasError, bool hasVerificationWarning) =>
        hasError || hasVerificationWarning ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;
}