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
            var tracks = ParseTracks(toc);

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

    private List<Track> ParseTracks(CDROM_TOC toc)
    {
        var tracks = new List<Track>();
        int firstTrack = toc.FirstTrack;
        int lastTrack = toc.LastTrack;

        for (int i = 0; i < toc.TrackData.Length; i++)
        {
            var trackData = toc.TrackData[i];
            if (trackData.TrackNumber == 0xAA) break; // Lead-out
            if (trackData.TrackNumber < firstTrack || trackData.TrackNumber > lastTrack) continue;

            int startFrame = TocHelper.MsfToFrames(trackData.Address[1], trackData.Address[2], trackData.Address[3]) - 150;
            bool isAudio = TocHelper.IsAudioTrack(trackData.Control);
            var trackType = isAudio ? TrackType.Audio : TrackType.Data;

            int endFrame;
            if (i + 1 < toc.TrackData.Length && toc.TrackData[i + 1].TrackNumber != 0)
            {
                var nextTrack = toc.TrackData[i + 1];
                endFrame = TocHelper.MsfToFrames(nextTrack.Address[1], nextTrack.Address[2], nextTrack.Address[3]) - 150;
            }
            else
            {
                endFrame = startFrame + 1000; // Fallback for last track duration (approx) if lead-out logic fails or is complex
            }

            // Use the factory method for validation
            var trackResult = Track.Create(trackData.TrackNumber, startFrame, endFrame, trackType);
            if (trackResult.IsSuccess)
            {
                tracks.Add(trackResult.Value);
            }
        }
        return tracks;
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _handle?.Dispose();
        _isDisposed = true;
    }
}
