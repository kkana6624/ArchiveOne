using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;

namespace ArchiveOne.Infrastructure.Factories;

/// <summary>
/// Factory implementation for creating CD drives.
/// </summary>
public sealed class CdDriveFactory : ICdDriveFactory
{
    public ICdDrive Create(CdDriveInfo driveInfo)
    {
        return new WindowsCdDriveAdapter(driveInfo);
    }
}
