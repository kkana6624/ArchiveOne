using System.Runtime.InteropServices;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Abstraction for Windows CD-ROM API operations.
/// Encapsulates P/Invoke and Marshalling.
/// </summary>
internal sealed class WindowsCdRomInterop : IDisposable
{
    private SafeDriveHandle? _handle;
    private bool _isDisposed;

    // Constants for RAW reading
    private const int LogicalSectorSize = 2048; // For DiskOffset
    private const int RawSectorSize = 2352; // CD-DA raw sector size
    private const uint CDDA_TrackMode = 0x02;

    // Constants for TOC parsing
    private const byte LeadOutTrackNumber = 0xAA;
    private const int PregapFrames = 150; // MSF addresses include the 2-second lead-in offset

    public void Open(string devicePath)
    {
        if (_handle != null && !_handle.IsInvalid)
            return;

        IntPtr handle = NativeMethods.CreateFile(
            devicePath,
            NativeMethods.GENERIC_READ,
            NativeMethods.FILE_SHARE_READ,
            IntPtr.Zero,
            NativeMethods.OPEN_EXISTING,
            0,
            IntPtr.Zero
        );

        _handle = new SafeDriveHandle(handle);

        if (_handle.IsInvalid)
        {
            throw new IOException($"Failed to open drive {devicePath}. Win32 Error: {Marshal.GetLastWin32Error()}");
        }
    }

    public bool IsOpen => _handle != null && !_handle.IsInvalid;

    public Result<Disc> ReadToc()
    {
        EnsureOpen();

        int tocSize = Marshal.SizeOf<CDROM_TOC>();
        IntPtr tocBuffer = Marshal.AllocHGlobal(tocSize);

        try
        {
            bool success = NativeMethods.DeviceIoControl(
                _handle!.DangerousGetHandle(),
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
                return new Error(ErrorCodes.ReadTocError, "Failed to read TOC from disc");
            }

            var toc = Marshal.PtrToStructure<CDROM_TOC>(tocBuffer);
            var tracksResult = ParseTracks(toc);
            if (tracksResult.IsFailure)
            {
                return tracksResult.Error!.Value;
            }

            var tracks = tracksResult.Value;
            if (tracks.Count == 0)
            {
                return new Error(ErrorCodes.NoAudioTracks, "No audio tracks found on disc");
            }

            return Disc.Create(tracks);
        }
        catch (Exception ex)
        {
            return new Error(ErrorCodes.ReadTocError, $"Error reading TOC: {ex.Message}");
        }
        finally
        {
            Marshal.FreeHGlobal(tocBuffer);
        }
    }

    public bool IsDiscPresent()
    {
        if (!IsOpen) return false;

        // Try reading TOC as a presence check
        int tocSize = Marshal.SizeOf<CDROM_TOC>();
        IntPtr tocBuffer = Marshal.AllocHGlobal(tocSize);

        try
        {
             bool success = NativeMethods.DeviceIoControl(
                _handle!.DangerousGetHandle(),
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
        catch
        {
            return false;
        }
        finally
        {
             Marshal.FreeHGlobal(tocBuffer);
        }
    }

    public Result<byte[]> ReadRawSectors(int startSector, int sectorCount)
    {
        EnsureOpen();

        var expectedBytes = sectorCount * RawSectorSize;
        var buffer = new byte[expectedBytes];

        var readInfo = new RAW_READ_INFO
        {
            DiskOffset = (long)startSector * LogicalSectorSize,
            SectorCount = (uint)sectorCount,
            TrackMode = CDDA_TrackMode
        };

        IntPtr readInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<RAW_READ_INFO>());
        IntPtr bufferPtr = Marshal.AllocHGlobal(buffer.Length);

        try
        {
            Marshal.StructureToPtr(readInfo, readInfoPtr, false);

            bool success = NativeMethods.DeviceIoControl(
                _handle!.DangerousGetHandle(),
                NativeMethods.IOCTL_CDROM_RAW_READ,
                readInfoPtr,
                (uint)Marshal.SizeOf<RAW_READ_INFO>(),
                bufferPtr,
                (uint)buffer.Length,
                out uint bytesReturned,
                IntPtr.Zero
            );

            if (!success)
            {
                int error = Marshal.GetLastWin32Error();
                return new Error(ErrorCodes.ReadError,
                        $"DeviceIoControl failed: Win32 error {error}, " +
                        $"StartSector={startSector}, Count={sectorCount}");
            }

            if (bytesReturned == 0)
            {
                return new Error(ErrorCodes.ReadError,
                        $"No data returned: StartSector={startSector}, Count={sectorCount}");
            }

            // A short read must never be treated as success: missing audio would be silently dropped.
            if (bytesReturned < expectedBytes)
            {
                return new Error(ErrorCodes.ReadError,
                        $"Short read: StartSector={startSector}, Requested={expectedBytes} bytes, Actual={bytesReturned} bytes");
            }

            // Copy data to managed buffer
            Marshal.Copy(bufferPtr, buffer, 0, expectedBytes);

            return buffer;
        }
        finally
        {
            Marshal.FreeHGlobal(readInfoPtr);
            Marshal.FreeHGlobal(bufferPtr);
        }
    }

    private void EnsureOpen()
    {
        if (!IsOpen)
            throw new InvalidOperationException("Drive is not open.");
    }

    /// <summary>
    /// Parses the track entries of a TOC returned by IOCTL_CDROM_READ_TOC.
    /// The end of each track is taken only from the entry of the next track,
    /// or from the lead-out (0xAA) entry for the last track. Nothing is guessed:
    /// if an end cannot be determined, or a track is invalid, a TOC error is returned.
    /// </summary>
    /// <param name="toc">The raw TOC structure.</param>
    /// <returns>The parsed tracks, or an error with <see cref="ErrorCodes.ReadTocError"/>.</returns>
    internal static Result<IReadOnlyList<Track>> ParseTracks(CDROM_TOC toc)
    {
        int firstTrack = toc.FirstTrack;
        int lastTrack = toc.LastTrack;

        if (firstTrack < 1 || lastTrack > 99 || firstTrack > lastTrack)
        {
            return new Error(ErrorCodes.ReadTocError,
                $"Invalid TOC header: FirstTrack={firstTrack}, LastTrack={lastTrack}");
        }

        // Entries are laid out as FirstTrack..LastTrack followed by the lead-out entry.
        int requiredEntries = lastTrack - firstTrack + 2;
        if (toc.TrackData is null || toc.TrackData.Length < requiredEntries)
        {
            return new Error(ErrorCodes.ReadTocError,
                $"TOC does not contain enough entries: required {requiredEntries}");
        }

        var tracks = new List<Track>(lastTrack - firstTrack + 1);

        for (int number = firstTrack; number <= lastTrack; number++)
        {
            int index = number - firstTrack;
            var trackData = toc.TrackData[index];
            if (trackData.TrackNumber != number || !HasAddress(trackData))
            {
                return new Error(ErrorCodes.ReadTocError,
                    $"TOC entry for track {number} is missing (found entry {trackData.TrackNumber})");
            }

            // The end is the start of the next track, or the lead-out for the last track.
            int expectedNext = number == lastTrack ? LeadOutTrackNumber : number + 1;
            var nextData = toc.TrackData[index + 1];
            if (nextData.TrackNumber != expectedNext || !HasAddress(nextData))
            {
                string expectedName = expectedNext == LeadOutTrackNumber ? "lead-out (0xAA)" : $"track {expectedNext}";
                return new Error(ErrorCodes.ReadTocError,
                    $"Cannot determine end of track {number}: {expectedName} entry is missing");
            }

            int startFrame = ToLba(trackData);
            int endFrame = ToLba(nextData);
            var trackType = TocHelper.IsAudioTrack(trackData.Control) ? TrackType.Audio : TrackType.Data;

            var trackResult = Track.Create(number, startFrame, endFrame, trackType);
            if (trackResult.IsFailure)
            {
                return new Error(ErrorCodes.ReadTocError,
                    $"Invalid track {number} in TOC (start={startFrame}, end={endFrame}): {trackResult.Error!.Value.Message}");
            }

            tracks.Add(trackResult.Value);
        }

        return tracks;
    }

    private static bool HasAddress(TRACK_DATA trackData) =>
        trackData.Address is { Length: >= 4 };

    private static int ToLba(TRACK_DATA trackData) =>
        TocHelper.MsfToFrames(trackData.Address[1], trackData.Address[2], trackData.Address[3]) - PregapFrames;

    public void Dispose()
    {
        if (_isDisposed) return;
        _handle?.Dispose();
        _isDisposed = true;
    }
}
