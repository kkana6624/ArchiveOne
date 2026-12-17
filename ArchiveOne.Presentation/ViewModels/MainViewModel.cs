namespace ArchiveOne.Presentation.ViewModels;


/// <summary>One session is shared by all three application surfaces.</summary>
public sealed class MainViewModel(CdRipperViewModel cdRipperVM, MetadataViewModel metadataVM, SettingsViewModel settingsVM)
{
    public CdRipperViewModel CdRipperVM { get; } = cdRipperVM;
    public MetadataViewModel MetadataVM { get; } = metadataVM;
    public SettingsViewModel SettingsVM { get; } = settingsVM;
}
