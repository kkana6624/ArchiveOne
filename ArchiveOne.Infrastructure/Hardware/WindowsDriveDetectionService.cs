using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Drive detection service using System.IO.DriveInfo.
/// </summary>
public sealed class WindowsDriveDetectionService : IDriveDetectionService
{
    public IReadOnlyList<CdDriveInfo> GetAvailableDrives()
    {
        try
        {
            var drives = System.IO.DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.CDRom && d.IsReady)
                .Select(d => new CdDriveInfo(
                    DevicePath: $"\\\\.\\{d.Name.TrimEnd('\\')}",
                    DisplayName: $"{d.Name.TrimEnd('\\')} - CD-ROM Drive"
                ))
                .ToList();

            return drives.AsReadOnly();
        }
        catch (Exception)
        {
            return Array.Empty<CdDriveInfo>();
        }
    }

    public async Task<Result<IReadOnlyList<CdDriveInfo>>> GetAvailableDrivesAsync(
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var drives = GetAvailableDrives();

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
}
