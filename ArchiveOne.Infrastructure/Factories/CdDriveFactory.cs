using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;

namespace ArchiveOne.Infrastructure.Factories;

public class CdDriveFactory : ICdDriveFactory
{
    public ICdDrive Create(CdDriveInfo info)
    {
        return new WindowsCdDriveAdapter(info);
    }
}
