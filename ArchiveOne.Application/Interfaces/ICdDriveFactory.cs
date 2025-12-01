using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Factory for creating CD drive instances.
/// </summary>
public interface ICdDriveFactory
{
    /// <summary>
    /// Creates a CD drive instance for the specified drive info.
    /// </summary>
    /// <param name="driveInfo">The drive information.</param>
    /// <returns>An instance of ICdDrive.</returns>
    ICdDrive Create(CdDriveInfo driveInfo);
}
