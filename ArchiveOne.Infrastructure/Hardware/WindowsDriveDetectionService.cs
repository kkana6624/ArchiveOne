using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Drive detection service using System.IO.DriveInfo.
/// </summary>
public sealed class WindowsDriveDetectionService : IDriveDetectionService
{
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

                return Result<IReadOnlyList<CdDriveInfo>>.Success(drives);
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
}
