using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Factories;

/// <summary>
/// Factory implementation for creating CD drives.
/// </summary>
public sealed class CdDriveFactory : ICdDriveFactory
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="CdDriveFactory"/> class without logging.
    /// </summary>
    public CdDriveFactory()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CdDriveFactory"/> class.
    /// </summary>
    /// <param name="loggerFactory">Logger factory used to create loggers for the drives, or null for no logging.</param>
    public CdDriveFactory(ILoggerFactory? loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public ICdDrive Create(CdDriveInfo driveInfo)
    {
        return new WindowsCdDriveAdapter(driveInfo, _loggerFactory?.CreateLogger<WindowsCdDriveAdapter>());
    }
}
