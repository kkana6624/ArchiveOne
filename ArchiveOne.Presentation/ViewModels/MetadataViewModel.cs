using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Presentation.ViewModels;

public partial class MetadataViewModel : ObservableObject
{
    private readonly ILogger<MetadataViewModel> _logger;

    public MetadataViewModel(ILogger<MetadataViewModel> logger)
    {
        _logger = logger;
    }
}
