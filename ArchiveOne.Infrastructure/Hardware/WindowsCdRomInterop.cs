using System.Runtime.InteropServices;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware.Native;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Abstraction for Windows CD-ROM API operations.
/// Encapsulates P/Invoke and Marshalling.
/// </summary>
internal sealed class WindowsCdRomInterop : IDisposable
{
    private readonly ILogger? _logger;
    private SafeDriveHandle? _handle;
    private bool _isDisposed;

    // Constants for RAW reading
    private const int LogicalSectorSize = 2048; // For DiskOffset
    private const int RawSectorSize = 2352; // CD-DA raw sector size
    private const uint CDDA_TrackMode = 0x02;

    // Constants for TOC parsing
    private const byte LeadOutTrackNumber = 0xAA;
    private const int PregapFrames = 150; // MSF addresses include the 2-second lead-in offset

    // Frames between the first session's lead-out and the first track of the second session
    // on a multisession disc (Blue Book / CD-Extra: 6,750 lead-out + 4,500 lead-in + 150 pregap).
    internal const int SessionGapFrames = 11400;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowsCdRomInterop"/> class.
    /// </summary>
    /// <param name="logger">Optional logger for TOC diagnostics.</param>
    public WindowsCdRomInterop(ILogger? logger = null)
    {
        _logger = logger;
    }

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

            // The first session's lead-out is needed to end the last audio track of a CD-Extra.
            // When FULL_TOC is not available, ParseDisc falls back to the session gap rule.
            int? firstSessionLeadOut = ReadFirstSessionLeadOut();

            return ParseDisc(toc, firstSessionLeadOut, _logger);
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
    /// Issues IOCTL_CDROM_READ_TOC_EX with Format = FULL_TOC and returns the first session's
    /// lead-out LBA. Returns null when the drive does not support the request or the
    /// response has no usable lead-out, so that the caller falls back to the session gap rule.
    /// </summary>
    private int? ReadFirstSessionLeadOut()
    {
        int requestSize = Marshal.SizeOf<CDROM_READ_TOC_EX>();
        IntPtr requestBuffer = Marshal.AllocHGlobal(requestSize);
        IntPtr outputBuffer = Marshal.AllocHGlobal(FullTocLayout.BufferSize);

        try
        {
            Marshal.StructureToPtr(CDROM_READ_TOC_EX.CreateFullTocRequest(), requestBuffer, false);

            bool success = NativeMethods.DeviceIoControl(
                _handle!.DangerousGetHandle(),
                NativeMethods.IOCTL_CDROM_READ_TOC_EX,
                requestBuffer,
                (uint)requestSize,
                outputBuffer,
                FullTocLayout.BufferSize,
                out uint bytesReturned,
                IntPtr.Zero
            );

            if (!success || bytesReturned == 0)
            {
                int error = Marshal.GetLastWin32Error();
                _logger?.LogInformation(
                    "FULL_TOC (IOCTL_CDROM_READ_TOC_EX) is not available: Win32 error {Win32Error}, {BytesReturned} bytes returned",
                    error, bytesReturned);
                return null;
            }

            var data = new byte[Math.Min((int)bytesReturned, FullTocLayout.BufferSize)];
            Marshal.Copy(outputBuffer, data, 0, data.Length);

            int? leadOut = ParseFirstSessionLeadOut(data);
            if (leadOut is null)
            {
                _logger?.LogInformation(
                    "FULL_TOC response ({ByteCount} bytes) has no usable first-session lead-out (point 0xA2)",
                    data.Length);
            }

            return leadOut;
        }
        catch (Exception ex)
        {
            _logger?.LogInformation(ex, "FULL_TOC (IOCTL_CDROM_READ_TOC_EX) could not be read");
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(requestBuffer);
            Marshal.FreeHGlobal(outputBuffer);
        }
    }

    /// <summary>
    /// Parses the raw output of IOCTL_CDROM_READ_TOC_EX (Format = FULL_TOC, MSF addresses)
    /// and returns the lead-out start of the first session as an LBA (MSF - 150).
    /// The first session is the lowest session number that has a point 0xA2 descriptor with ADR 1.
    /// </summary>
    /// <param name="fullToc">The raw response, starting with the 4-byte header.</param>
    /// <returns>
    /// The first session's lead-out LBA, or null when the buffer is too short, malformed,
    /// or contains no valid point 0xA2 descriptor. Null means "unavailable", never an error.
    /// </returns>
    internal static int? ParseFirstSessionLeadOut(ReadOnlySpan<byte> fullToc)
    {
        if (fullToc.Length < FullTocLayout.HeaderSize)
            return null;

        // Length counts the bytes after the 2-byte Length field; never read beyond either bound.
        int declaredLength = (fullToc[0] << 8) | fullToc[1];
        int available = Math.Min(fullToc.Length, 2 + declaredLength);
        int descriptorCount = (available - FullTocLayout.HeaderSize) / FullTocLayout.DescriptorSize;

        int? bestSession = null;
        int? bestLeadOut = null;

        for (int i = 0; i < descriptorCount; i++)
        {
            var descriptor = fullToc.Slice(
                FullTocLayout.HeaderSize + (i * FullTocLayout.DescriptorSize),
                FullTocLayout.DescriptorSize);

            int adr = descriptor[FullTocLayout.ControlAdrOffset] >> 4;
            if (descriptor[FullTocLayout.PointOffset] != FullTocLayout.PointLeadOut || adr != 1)
                continue;

            byte minute = descriptor[FullTocLayout.MsfOffset];
            byte second = descriptor[FullTocLayout.MsfOffset + 1];
            byte frame = descriptor[FullTocLayout.MsfOffset + 2];
            if (second >= 60 || frame >= 75)
                continue;

            int leadOut = TocHelper.MsfToFrames(minute, second, frame) - PregapFrames;
            if (leadOut <= 0)
                continue;

            int session = descriptor[FullTocLayout.SessionNumberOffset];
            if (bestSession is null || session < bestSession)
            {
                bestSession = session;
                bestLeadOut = leadOut;
            }
        }

        return bestLeadOut;
    }

    /// <summary>
    /// Builds a <see cref="Disc"/> from a TOC returned by IOCTL_CDROM_READ_TOC and the optional
    /// first-session lead-out from FULL_TOC. See <see cref="ParseTracks"/> for the boundary rules.
    /// <see cref="Disc.AudioLeadOutFrame"/> is the end of the last audio track.
    /// </summary>
    /// <param name="toc">The raw TOC structure.</param>
    /// <param name="firstSessionLeadOutLba">The first session's lead-out LBA (point 0xA2), or null if unavailable.</param>
    /// <param name="logger">Optional logger for fallback diagnostics.</param>
    internal static Result<Disc> ParseDisc(CDROM_TOC toc, int? firstSessionLeadOutLba, ILogger? logger = null)
    {
        var tracksResult = ParseTracks(toc, firstSessionLeadOutLba, logger);
        if (tracksResult.IsFailure)
        {
            return tracksResult.Error!.Value;
        }

        var tracks = tracksResult.Value;
        if (tracks.Count == 0)
        {
            return new Error(ErrorCodes.NoAudioTracks, "No audio tracks found on disc");
        }

        int? audioLeadOut = tracks.Any(t => t.IsAudioTrack)
            ? tracks.Last(t => t.IsAudioTrack).EndFrame
            : null;

        return Disc.Create(tracks, audioLeadOutFrame: audioLeadOut);
    }

    /// <summary>
    /// Parses the track entries of a TOC returned by IOCTL_CDROM_READ_TOC.
    /// The end of each track is taken only from the entry of the next track,
    /// or from the lead-out (0xAA) entry for the last track. Nothing is guessed:
    /// if an end cannot be determined, or a track is invalid, a TOC error is returned.
    /// <para>
    /// Exception (CD-Extra / multisession): an audio track immediately followed by a data track
    /// ends at the first session's lead-out (<paramref name="firstSessionLeadOutLba"/>) when it is
    /// available and lies within (track start, data track start]. Otherwise the end is
    /// data track start - <see cref="SessionGapFrames"/>, and the use of that rule is logged.
    /// A data track followed by an audio track (Mixed Mode) is not affected.
    /// </para>
    /// </summary>
    /// <param name="toc">The raw TOC structure.</param>
    /// <param name="firstSessionLeadOutLba">The first session's lead-out LBA (point 0xA2 of FULL_TOC), or null if unavailable.</param>
    /// <param name="logger">Optional logger for fallback diagnostics.</param>
    /// <returns>The parsed tracks, or an error with <see cref="ErrorCodes.ReadTocError"/>.</returns>
    internal static Result<IReadOnlyList<Track>> ParseTracks(
        CDROM_TOC toc,
        int? firstSessionLeadOutLba = null,
        ILogger? logger = null)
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

            bool isFollowedByDataTrack = number < lastTrack && !TocHelper.IsAudioTrack(nextData.Control);
            if (trackType == TrackType.Audio && isFollowedByDataTrack)
            {
                var endResult = ResolveAudioEndBeforeDataTrack(
                    number, startFrame, endFrame, firstSessionLeadOutLba, logger);
                if (endResult.IsFailure)
                {
                    return endResult.Error!.Value;
                }

                endFrame = endResult.Value;
            }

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

    /// <summary>
    /// Determines the end of an audio track that is immediately followed by a data track,
    /// so that the session gap is not included in the audio track.
    /// </summary>
    private static Result<int> ResolveAudioEndBeforeDataTrack(
        int trackNumber,
        int startFrame,
        int dataTrackStart,
        int? firstSessionLeadOutLba,
        ILogger? logger)
    {
        int dataTrackNumber = trackNumber + 1;

        if (firstSessionLeadOutLba is int leadOut)
        {
            if (leadOut > startFrame && leadOut <= dataTrackStart)
            {
                return leadOut;
            }

            logger?.LogWarning(
                "FULL_TOC first-session lead-out {LeadOut} is outside track {Track} (start {Start}, data track {DataTrack} start {DataTrackStart}); using the session gap rule instead",
                leadOut, trackNumber, startFrame, dataTrackNumber, dataTrackStart);
        }

        int fallbackEnd = dataTrackStart - SessionGapFrames;
        if (fallbackEnd <= startFrame)
        {
            return new Error(ErrorCodes.ReadTocError,
                $"Cannot determine end of track {trackNumber}: data track {dataTrackNumber} starts at {dataTrackStart}, " +
                $"and the session gap rule ({SessionGapFrames} frames) gives end {fallbackEnd}, which is not after the start {startFrame}");
        }

        logger?.LogInformation(
            "No usable first-session lead-out; using the session gap rule: track {Track} ends at {End} = data track {DataTrack} start {DataTrackStart} - {GapFrames}",
            trackNumber, fallbackEnd, dataTrackNumber, dataTrackStart, SessionGapFrames);

        return fallbackEnd;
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
