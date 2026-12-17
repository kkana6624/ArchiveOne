using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// LBA to MSF conversion for the TOC builders: a drive reports the absolute
/// address LBA + 150 (the 2-second pregap) as minute, second and frame.
/// </summary>
internal static class TestMsf
{
    /// <summary>Returns the M, S, F bytes of <paramref name="lba"/> + 150.</summary>
    public static byte[] FromLba(int lba)
    {
        int frames = lba + CdAudio.PregapFrames;
        return
        [
            (byte)(frames / (60 * CdAudio.FramesPerSecond)),
            (byte)((frames / CdAudio.FramesPerSecond) % 60),
            (byte)(frames % CdAudio.FramesPerSecond)
        ];
    }
}
