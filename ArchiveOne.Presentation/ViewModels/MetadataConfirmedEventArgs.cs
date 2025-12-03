using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

public class MetadataConfirmedEventArgs : EventArgs
{
    public IEnumerable<TrackMetadata> Metadata { get; }

    public MetadataConfirmedEventArgs(IEnumerable<TrackMetadata> metadata)
    {
        Metadata = metadata;
    }
}
