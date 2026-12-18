using System.Runtime.InteropServices;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Infrastructure.Hardware.Native;

/// <summary>
/// CD-ROM Table of Contents (TOC) structures for P/Invoke.
/// Based on Windows CDROM.H definitions.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CDROM_TOC
{
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
    public byte[] Length;

    public byte FirstTrack;
    public byte LastTrack;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 100)]
    public TRACK_DATA[] TrackData;
}

[StructLayout(LayoutKind.Sequential)]
internal struct TRACK_DATA
{
    public byte Reserved;
    public byte Control;
    public byte TrackNumber;
    public byte Reserved1;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public byte[] Address;
}

/// <summary>
/// Input structure for IOCTL_CDROM_READ_TOC_EX (ntddcdrm.h CDROM_READ_TOC_EX).
/// The first byte packs the bit fields <c>Format : 4; Reserved1 : 3; Msf : 1</c>
/// (MSVC allocates bit fields from the least significant bit, so Format is the low nibble
/// and Msf is bit 7).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CDROM_READ_TOC_EX
{
    /// <summary>Format value for the full (raw) TOC, which includes session information.</summary>
    public const byte FormatFullToc = 0x02;

    private const byte MsfBit = 0x80;

    public byte FormatAndMsf;
    public byte SessionTrack;
    public byte Reserved2;
    public byte Reserved3;

    /// <summary>
    /// Creates a FULL_TOC request with MSF addresses, starting from session 1.
    /// </summary>
    public static CDROM_READ_TOC_EX CreateFullTocRequest() => new()
    {
        FormatAndMsf = FormatFullToc | MsfBit,
        SessionTrack = 1
    };
}

/// <summary>
/// Layout of the IOCTL_CDROM_READ_TOC_EX FULL_TOC output (ntddcdrm.h CDROM_TOC_FULL_TOC_DATA).
/// The output is parsed from raw bytes rather than marshalled, because the number of
/// descriptors is variable:
/// <code>
/// Header (4 bytes): Length[2] (big-endian, bytes after this field), FirstCompleteSession, LastCompleteSession
/// Descriptor (11 bytes, CDROM_TOC_FULL_TOC_DATA_BLOCK):
///   [0] SessionNumber
///   [1] Control : 4 (low nibble), Adr : 4 (high nibble)
///   [2] Reserved1
///   [3] Point
///   [4..6] MsfExtra
///   [7] Zero
///   [8..10] Msf (M, S, F)
/// </code>
/// </summary>
internal static class FullTocLayout
{
    public const int HeaderSize = 4;
    public const int DescriptorSize = 11;

    public const int SessionNumberOffset = 0;
    public const int ControlAdrOffset = 1;
    public const int PointOffset = 3;
    public const int MsfOffset = 8;

    /// <summary>Point value of the descriptor holding the session's lead-out start.</summary>
    public const byte PointLeadOut = 0xA2;

    /// <summary>
    /// Output buffer size used for the request: room for 256 descriptors, enough for
    /// 99 tracks plus the A0/A1/A2 (and B0/C0) points of many sessions.
    /// </summary>
    public const int BufferSize = HeaderSize + (DescriptorSize * 256);
}

/// <summary>
/// Input structure for IOCTL_CDROM_RAW_READ to read raw audio data.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO
{
    /// <summary>
    /// Disk offset in bytes.
    /// CRITICAL: This is calculated using LOGICAL sector size (2048 bytes), NOT raw size (2352).
    /// Formula: DiskOffset = LBA * 2048
    /// 
    /// The TrackMode parameter determines how many bytes are returned per sector:
    /// - TrackMode 0x00/0x01 (YellowMode2 / XAForm2): data modes, see TrackMode below
    /// - TrackMode 0x02 (CD-DA/Audio): Returns 2352 bytes per sector (full raw sector)
    /// 
    /// Example: To read audio sector 100:
    ///   DiskOffset = 100 * 2048 = 204,800
    ///   SectorCount = 1
    ///   TrackMode = 0x02 (CDDA)
    ///   Result: 2352 bytes of audio data
    /// </summary>
    public long DiskOffset;

    /// <summary>
    /// Number of sectors to read.
    /// </summary>
    public uint SectorCount;

    /// <summary>
    /// Track mode, a TRACK_MODE_TYPE value:
    /// - 0x00 = YellowMode2 (CD-ROM data, ISO/IEC 10149)
    /// - 0x01 = XAForm2 (CD-ROM XA data)
    /// - 0x02 = CDDA (Audio) - Returns 2352 bytes/sector (RAW)
    /// - 0x03 = RawWithC2AndSubCode
    /// - 0x04 = RawWithC2
    /// - 0x05 = RawWithSubCode
    /// Source: https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntddcdrm/ne-ntddcdrm-_track_mode_type
    /// </summary>
    public uint TrackMode;
}

/// <summary>
/// Helper methods for TOC data parsing.
/// </summary>
internal static class TocHelper
{
    /// <summary>
    /// Converts MSF (Minute:Second:Frame) address to frame number.
    /// </summary>
    public static int MsfToFrames(byte minute, byte second, byte frame)
    {
        return (minute * 60 * CdAudio.FramesPerSecond) + (second * CdAudio.FramesPerSecond) + frame;
    }

    /// <summary>
    /// Checks if the track is an audio track (based on control byte).
    /// </summary>
    public static bool IsAudioTrack(byte control)
    {
        // Bit 2 of control byte: 0 = audio, 1 = data
        return (control & 0x04) == 0;
    }
}
