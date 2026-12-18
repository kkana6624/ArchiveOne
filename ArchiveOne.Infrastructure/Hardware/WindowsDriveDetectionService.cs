using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Drive detection service using System.IO.DriveInfo, with the drive model read through
/// IOCTL_STORAGE_QUERY_PROPERTY.
/// </summary>
public sealed class WindowsDriveDetectionService : IDriveDetectionService
{
    private readonly Func<string, Result<DriveModel>> _queryModel;
    private readonly ILogger? _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="logger">Optional logger; a drive whose model cannot be read is logged as a warning.</param>
    public WindowsDriveDetectionService(ILogger<WindowsDriveDetectionService>? logger = null)
        : this(StorageDeviceQuery.QueryModel, logger)
    {
    }

    /// <summary>Creates the service with a replaceable model query, for tests.</summary>
    internal WindowsDriveDetectionService(Func<string, Result<DriveModel>> queryModel, ILogger? logger)
    {
        _queryModel = queryModel;
        _logger = logger;
    }

    public async Task<Result<IReadOnlyList<CdDriveInfo>>> GetAvailableDrivesAsync(
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var drives = SelectCdDrives(System.IO.DriveInfo.GetDrives()
                    .Select(d => new DriveDescriptor(d.Name, d.DriveType)));

                if (drives.Count == 0)
                {
                    return Result<IReadOnlyList<CdDriveInfo>>.Failure(
                        new Error(ErrorCodes.NoDrive, "No CD-ROM drives found on this system")
                    );
                }

                return Result<IReadOnlyList<CdDriveInfo>>.Success(AddModels(drives));
            }
            catch (Exception ex)
            {
                return Result<IReadOnlyList<CdDriveInfo>>.Failure(
                    new Error(ErrorCodes.UnknownError, $"Failed to detect drives: {ex.Message}")
                );
            }
        }, cancellationToken);
    }

    /// <summary>
    /// The properties of a system drive that drive selection depends on.
    /// </summary>
    internal readonly record struct DriveDescriptor(string Name, DriveType DriveType);

    /// <summary>
    /// Selects the CD-ROM drives. Readiness is deliberately not checked: a drive without a
    /// disc is not ready, and disc presence is reported separately by
    /// <see cref="ICdDrive.IsDiscPresentAsync"/> (NoDisc rather than NoDrive).
    /// </summary>
    internal static IReadOnlyList<CdDriveInfo> SelectCdDrives(IEnumerable<DriveDescriptor> drives) =>
        drives
            .Where(d => d.DriveType == DriveType.CDRom)
            .Select(d => new CdDriveInfo(
                DevicePath: $"\\\\.\\{d.Name.TrimEnd('\\')}",
                DisplayName: $"{d.Name.TrimEnd('\\')} - CD-ROM Drive"))
            .ToList()
            .AsReadOnly();

    /// <summary>
    /// Adds the model to each drive and names the drive after it. A drive whose model cannot
    /// be read is kept without one (its per-drive settings, such as the read offset, cannot
    /// be stored) and the reason is logged.
    /// </summary>
    internal IReadOnlyList<CdDriveInfo> AddModels(IReadOnlyList<CdDriveInfo> drives) =>
        drives.Select(drive =>
        {
            Result<DriveModel> model;
            try { model = _queryModel(drive.DevicePath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { model = Result<DriveModel>.Failure(new Error(ErrorCodes.ReadError, ex.Message)); }

            if (model.IsFailure)
            {
                _logger?.LogWarning("Could not read the model of drive {DevicePath}: {Message}",
                    drive.DevicePath, model.Error!.Value.Message);
                return drive;
            }

            return drive with
            {
                DisplayName = $"{drive.DriveLetter}: - {model.Value.Key}",
                Model = model.Value
            };
        }).ToList().AsReadOnly();
}
