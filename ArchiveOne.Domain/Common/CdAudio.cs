namespace ArchiveOne.Domain.Common;

/// <summary>
/// Constants of the CD Digital Audio (Red Book) format.
/// </summary>
public static class CdAudio
{
    /// <summary>
    /// Size of a raw CD-DA sector (one frame) in bytes: 1/75 s of 44.1 kHz 16-bit stereo PCM.
    /// </summary>
    public const int BytesPerRawSector = 2352;

    /// <summary>
    /// Size of one stereo sample (sample frame) in bytes: 16-bit left + 16-bit right.
    /// </summary>
    public const int BytesPerSample = 4;

    /// <summary>
    /// Number of stereo samples in a raw CD-DA sector: 2352 / 4.
    /// </summary>
    public const int SamplesPerSector = BytesPerRawSector / BytesPerSample;

    /// <summary>
    /// Number of frames (sectors) per second.
    /// </summary>
    public const int FramesPerSecond = 75;

    /// <summary>
    /// Frames (2 seconds) before LBA 0: an absolute MSF address is LBA + 150.
    /// </summary>
    public const int PregapFrames = 150;
}
