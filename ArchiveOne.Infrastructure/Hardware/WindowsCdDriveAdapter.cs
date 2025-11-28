using System.Runtime.InteropServices;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// CD drive adapter using Windows CD-ROM API (IOCTL).
/// </summary>
public sealed class WindowsCdDriveAdapter : ICdDrive, IDisposable
{
    private readonly string _driveLetter;
    private bool _isDisposed;

    public string DriveLetter { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowsCdDriveAdapter"/> class.
    /// </summary>
    /// <param name="driveLetter">Drive letter (e.g., "D:" or "D").</param>
    public WindowsCdDriveAdapter(string driveLetter)
    {
        if (string.IsNullOrWhiteSpace(driveLetter))
            throw new ArgumentException("Drive letter cannot be empty", nameof(driveLetter));

        // Normalize drive letter format
        _driveLetter = driveLetter.TrimEnd(':');
        DriveLetter = $"{_driveLetter}:";
    }

    public async Task<bool> IsDiscPresentAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var handle = OpenDrive();
                if (handle.IsInvalid)
                    return false;

                // Try to read TOC to check if disc is present
                // This is more reliable than IOCTL_STORAGE_CHECK_VERIFY for CD-ROMs
                var toc = new CDROM_TOC();
                int tocSize = Marshal.SizeOf<CDROM_TOC>();
                IntPtr tocBuffer = Marshal.AllocHGlobal(tocSize);

                try
                {
                    bool success = NativeMethods.DeviceIoControl(
                        handle.DangerousGetHandle(),
                        NativeMethods.IOCTL_CDROM_READ_TOC,
                        IntPtr.Zero,
                        0,
                        tocBuffer,
                        (uint)tocSize,
                        out uint bytesReturned,
                        IntPtr.Zero
                    );

                    return success && bytesReturned > 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(tocBuffer);
                }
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
                using var handle = OpenDrive();
                if (handle.IsInvalid)
                {
                    return Result<Disc>.Failure(
                        new Error(ErrorCodes.DriveNotReady, $"Cannot open drive {DriveLetter}")
                    );
                }

                // Allocate buffer for TOC
                var toc = new CDROM_TOC();
                int tocSize = Marshal.SizeOf<CDROM_TOC>();
                IntPtr tocBuffer = Marshal.AllocHGlobal(tocSize);

                try
                {
                    // Read TOC using IOCTL_CDROM_READ_TOC
                    bool success = NativeMethods.DeviceIoControl(
                        handle.DangerousGetHandle(),
                        NativeMethods.IOCTL_CDROM_READ_TOC,
                        IntPtr.Zero,
                        0,
                        tocBuffer,
                        (uint)tocSize,
                        out uint bytesReturned,
                        IntPtr.Zero
                    );

                    if (!success || bytesReturned == 0)
                    {
                        return Result<Disc>.Failure(
                            new Error(ErrorCodes.ReadTocError, "Failed to read TOC from disc")
                        );
                    }

                    // Marshal TOC structure
                    toc = Marshal.PtrToStructure<CDROM_TOC>(tocBuffer);

                    // Parse tracks
                    var tracks = ParseTracks(toc);

                    if (tracks.Count == 0)
                    {
                        return Result<Disc>.Failure(
                            new Error(ErrorCodes.NoAudioTracks, "No audio tracks found on disc")
                        );
                    }

                    // Create Disc entity
                    return Disc.Create(tracks);
                }
                finally
                {
                    Marshal.FreeHGlobal(tocBuffer);
                }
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
        const int bytesPerSector = 2352; // CD-DA raw sector size
        var buffer = new byte[sectorCount * bytesPerSector];

        return await Task.Run(() =>
        {
            try
            {
                using var handle = OpenDrive();
                if (handle.IsInvalid)
                {
                    return Result<byte[]>.Failure(
                        new Error(ErrorCodes.DriveNotReady, $"Cannot open drive {DriveLetter}")
                    );
                }

                // Setup RAW read info
                var readInfo = new RAW_READ_INFO
                {
                    DiskOffset = startSector * 2048, // Logical sector size
                    SectorCount = (uint)sectorCount,
                    TrackMode = 0x02 // CDDA (Audio)
                };

                IntPtr readInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<RAW_READ_INFO>());
                IntPtr bufferPtr = Marshal.AllocHGlobal(buffer.Length);

                try
                {
                    Marshal.StructureToPtr(readInfo, readInfoPtr, false);

                    bool success = NativeMethods.DeviceIoControl(
                        handle.DangerousGetHandle(),
                        NativeMethods.IOCTL_CDROM_RAW_READ,
                        readInfoPtr,
                        (uint)Marshal.SizeOf<RAW_READ_INFO>(),
                        bufferPtr,
                        (uint)buffer.Length,
                        out uint bytesReturned,
                        IntPtr.Zero
                    );

                    if (!success || bytesReturned == 0)
                    {
                        int error = Marshal.GetLastWin32Error();
                        return Result<byte[]>.Failure(
                            new Error(ErrorCodes.ReadError, $"Failed to read sectors (Win32: {error})")
                        );
                    }

                    // Copy data from unmanaged memory
                    Marshal.Copy(bufferPtr, buffer, 0, (int)bytesReturned);

                    return Result<byte[]>.Success(buffer);
                }
                finally
                {
                    Marshal.FreeHGlobal(readInfoPtr);
                    Marshal.FreeHGlobal(bufferPtr);
                }
            }
            catch (Exception ex)
            {
                return Result<byte[]>.Failure(
                    new Error(ErrorCodes.ReadError, $"Error reading sectors: {ex.Message}")
                );
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Checks if the drive supports C2 error detection.
    /// </summary>
    /// <remarks>
    /// Current implementation: Conservative approach - always returns false.
    /// C2 error detection implementation is complex and drive-dependent.
    /// This will be enhanced in future versions.
    /// For now, Step 3.3 will use a multiple-read verification strategy instead.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False (conservative implementation).</returns>
    public Task<bool> SupportsC2Async(CancellationToken cancellationToken = default)
    {
        // Conservative implementation: assume C2 is not supported
        // This ensures Step 3.3 will use the multiple-read verification strategy
        // which works on all drives, even those without C2 support.
        return Task.FromResult(false);
    }

    /// <summary>
    /// Opens the CD drive for raw access.
    /// </summary>
    private SafeDriveHandle OpenDrive()
    {
        string devicePath = $"\\\\.\\{_driveLetter}:";

        IntPtr handle = NativeMethods.CreateFile(
            devicePath,
            NativeMethods.GENERIC_READ,
            NativeMethods.FILE_SHARE_READ,
            IntPtr.Zero,
            NativeMethods.OPEN_EXISTING,
            0,
            IntPtr.Zero
        );

        return new SafeDriveHandle(handle);
    }

    /// <summary>
    /// Parses the CDROM_TOC structure and extracts track information.
    /// </summary>
    private List<Track> ParseTracks(CDROM_TOC toc)
    {
        var tracks = new List<Track>();

        int firstTrack = toc.FirstTrack;
        int lastTrack = toc.LastTrack;

        for (int i = 0; i < toc.TrackData.Length; i++)
        {
            var trackData = toc.TrackData[i];

            // Stop at lead-out track (0xAA)
            if (trackData.TrackNumber == 0xAA)
                break;

            // Only process valid track numbers
            if (trackData.TrackNumber < firstTrack || trackData.TrackNumber > lastTrack)
                continue;

            // Calculate start frame (LBA) from MSF address
            int startFrame = TocHelper.MsfToFrames(
                trackData.Address[1],  // Minute
                trackData.Address[2],  // Second
                trackData.Address[3]   // Frame
            ) - 150;  // Convert to LBA

            // Determine track type
            bool isAudio = TocHelper.IsAudioTrack(trackData.Control);
            var trackType = isAudio ? TrackType.Audio : TrackType.Data;

            // Get end frame from next track's start or lead-out
            int endFrame;
            if (i + 1 < toc.TrackData.Length && toc.TrackData[i + 1].TrackNumber != 0)
            {
                var nextTrack = toc.TrackData[i + 1];
                endFrame = TocHelper.MsfToFrames(
                    nextTrack.Address[1],
                    nextTrack.Address[2],
                    nextTrack.Address[3]
                ) - 150;
            }
            else
            {
                // Last track: use lead-out position
                endFrame = startFrame + 1000; // Placeholder
            }

            tracks.Add(new Track
            {
                Number = trackData.TrackNumber,
                StartFrame = startFrame,
                EndFrame = endFrame,
                Type = trackType
            });
        }

        return tracks;
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
    }
}
