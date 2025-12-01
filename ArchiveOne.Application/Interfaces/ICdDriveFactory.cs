using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

public interface ICdDriveFactory
{
    ICdDrive Create(CdDriveInfo info);
}
