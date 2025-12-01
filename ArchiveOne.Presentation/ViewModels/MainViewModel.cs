using CommunityToolkit.Mvvm.ComponentModel;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// Main view model for the application.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private CdRipperViewModel _cdRipperVM;

    [ObservableProperty]
    private MetadataViewModel _metadataVM;

    [ObservableProperty]
    private SettingsViewModel _settingsVM;

    /// <summary>
    /// Initializes a new instance of the MainViewModel class.
    /// </summary>
    public MainViewModel(
        CdRipperViewModel cdRipperVM,
        MetadataViewModel metadataVM,
        SettingsViewModel settingsVM)
    {
        _cdRipperVM = cdRipperVM;
        _metadataVM = metadataVM;
        _settingsVM = settingsVM;
    }
}
