using System.Runtime.InteropServices;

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
    /// - TrackMode 0x00/0x01 (Data modes): Returns 2048 bytes per sector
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
    /// Track mode:
    /// - 0x00 = Yellow Mode 1 (Data) - Returns 2048 bytes/sector
    /// - 0x01 = Yellow Mode 2 (Data) - Returns 2048 bytes/sector  
    /// - 0x02 = CDDA (Audio) - Returns 2352 bytes/sector (RAW)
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
        return (minute * 60 * 75) + (second * 75) + frame;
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
