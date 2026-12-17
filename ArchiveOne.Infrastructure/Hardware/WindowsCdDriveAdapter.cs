using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// CD drive adapter using Windows CD-ROM API (IOCTL).
/// </summary>
public sealed class WindowsCdDriveAdapter : ICdDrive
{
    private readonly CdDriveInfo _driveInfo;
    private readonly ILogger? _logger;

    public string DriveLetter => _driveInfo.DriveLetter;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowsCdDriveAdapter"/> class.
    /// </summary>
    /// <param name="driveInfo">CD drive information.</param>
    /// <param name="logger">Optional logger for TOC diagnostics (e.g. the CD-Extra session gap fallback).</param>
    public WindowsCdDriveAdapter(CdDriveInfo driveInfo, ILogger? logger = null)
    {
        _driveInfo = driveInfo ?? throw new ArgumentNullException(nameof(driveInfo));
        _logger = logger;
    }

    public async Task<bool> IsDiscPresentAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var interop = new WindowsCdRomInterop();
                interop.Open(_driveInfo.DevicePath);
                return interop.IsDiscPresent();
            }
            catch
            {
                return false;
            }
        }, cancellationToken);
    }

    public async Task<Result<Disc>> ReadTocAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var interop = new WindowsCdRomInterop(_logger);
                try
                {
                    interop.Open(_driveInfo.DevicePath);
                }
                catch (IOException ex)
                {
                    return Result<Disc>.Failure(
                        new Error(ErrorCodes.DriveNotReady, ex.Message)
                    );
                }

                return interop.ReadToc();
            }
            catch (Exception ex)
            {
                return Result<Disc>.Failure(
                    new Error(ErrorCodes.ReadTocError, $"Error reading TOC: {ex.Message}")
                );
            }
        }, cancellationToken);
    }

    public async Task<Result<byte[]>> ReadSectorsAsync(
        int startSector,
        int sectorCount,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var interop = new WindowsCdRomInterop();
                try
                {
                    interop.Open(_driveInfo.DevicePath);
                }
                catch (IOException ex)
                {
                    return Result<byte[]>.Failure(
                        new Error(ErrorCodes.DriveNotReady, ex.Message)
                    );
                }

                return interop.ReadRawSectors(startSector, sectorCount);
            }
            catch (Exception ex)
            {
                return Result<byte[]>.Failure(
                    new Error(ErrorCodes.ReadError, 
                        $"Exception reading sectors {startSector}-{startSector + sectorCount - 1}: {ex.Message}")
                );
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Checks if the drive supports C2 error detection.
    /// </summary>
    public Task<bool> SupportsC2Async(CancellationToken cancellationToken = default)
    {
        // Conservative implementation: assume C2 is not supported
        return Task.FromResult(false);
    }

    /// <summary>
    /// Holds no resources: each operation opens and closes its own drive handle.
    /// </summary>
    public void Dispose()
    {
    }
}
