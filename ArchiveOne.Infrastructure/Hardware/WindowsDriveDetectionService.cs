using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Drive detection service using System.IO.DriveInfo.
/// </summary>
public sealed class WindowsDriveDetectionService : IDriveDetectionService
{
    public async Task<Result<IReadOnlyList<string>>> GetAvailableDrivesAsync(
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var drives = DriveInfo.GetDrives()
                    .Where(d => d.DriveType == DriveType.CDRom)
                    .Select(d => d.Name.TrimEnd('\\'))
                    .ToList();

                if (drives.Count == 0)
                {
                    return Result<IReadOnlyList<string>>.Failure(
                        new Error(ErrorCodes.NoDrive, "No CD-ROM drives found on this system")
                    );
                }

                return Result<IReadOnlyList<string>>.Success(drives.AsReadOnly());
            }
            catch (Exception ex)
            {
                return Result<IReadOnlyList<string>>.Failure(
                    new Error(ErrorCodes.UnknownError, $"Failed to detect drives: {ex.Message}")
                );
            }
        }, cancellationToken);
    }
}
