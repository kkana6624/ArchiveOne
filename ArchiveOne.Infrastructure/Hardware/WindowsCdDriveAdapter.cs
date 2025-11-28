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

    private List<Track> ParseTracks(CDROM_TOC toc)
    {
        var tracks = new List<Track>();
        int lastTrack = toc.LastTrack;

        for (int i = toc.FirstTrack; i <= lastTrack; i++)
        {
            var trackData = toc.TrackData[i - 1];

            // Skip if not a valid track number
            if (trackData.TrackNumber == 0 || trackData.TrackNumber > 99)
                continue;

            // Determine track type from control byte
            bool isAudioTrack = TocHelper.IsAudioTrack(trackData.Control);

            // Get start frame (MSF format)
            int startFrame = TocHelper.MsfToFrames(
                trackData.Address[1],  // Minute
                trackData.Address[2],  // Second
                trackData.Address[3]   // Frame
            );

            // Get end frame from next track or lead-out
            int endFrame;
            if (i < lastTrack)
            {
                var nextTrack = toc.TrackData[i];
                endFrame = TocHelper.MsfToFrames(
                    nextTrack.Address[1],
                    nextTrack.Address[2],
                    nextTrack.Address[3]
                );
            }
            else
            {
                // Use lead-out track (track 0xAA)
                var leadOut = toc.TrackData[lastTrack];
                endFrame = TocHelper.MsfToFrames(
                    leadOut.Address[1],
                    leadOut.Address[2],
                    leadOut.Address[3]
                );
            }

            tracks.Add(new Track(
                Number: trackData.TrackNumber,
                StartFrame: startFrame,
                EndFrame: endFrame,
                Type: isAudioTrack ? TrackType.Audio : TrackType.Data
            ));
        }

        return tracks;
    }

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

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
    }
}
