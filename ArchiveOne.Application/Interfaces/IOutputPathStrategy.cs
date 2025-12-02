using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

public interface IOutputPathStrategy
{
    string GenerateRelativePath(Track track, TrackMetadata? metadata, string extension);
}
