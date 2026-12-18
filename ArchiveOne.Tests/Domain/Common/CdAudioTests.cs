using ArchiveOne.Domain.Common;
using FluentAssertions;

namespace ArchiveOne.Tests.Domain.Common;

/// <summary>
/// Pins the CD-DA (Red Book) constants every layer relies on.
/// </summary>
public class CdAudioTests
{
    [Fact]
    public void BytesPerRawSector_ShouldBe2352()
    {
        CdAudio.BytesPerRawSector.Should().Be(2352);
    }

    [Fact]
    public void FramesPerSecond_ShouldBe75()
    {
        CdAudio.FramesPerSecond.Should().Be(75);
    }

    [Fact]
    public void PregapFrames_ShouldBeTwoSeconds()
    {
        CdAudio.PregapFrames.Should().Be(150);
        CdAudio.PregapFrames.Should().Be(2 * CdAudio.FramesPerSecond);
    }

    [Fact]
    public void SamplesPerSector_ShouldBe588StereoSamples()
    {
        CdAudio.BytesPerSample.Should().Be(4);
        CdAudio.SamplesPerSector.Should().Be(588);
        (CdAudio.SamplesPerSector * CdAudio.BytesPerSample).Should().Be(CdAudio.BytesPerRawSector);
    }

    [Fact]
    public void BytesPerRawSector_ShouldHoldOneFrameOfCdQualityAudio()
    {
        // 44.1 kHz * 16-bit * stereo / 75 frames per second
        (AudioFormatBytesPerSecond() / CdAudio.FramesPerSecond).Should().Be(CdAudio.BytesPerRawSector);
    }

    private static int AudioFormatBytesPerSecond() => ArchiveOne.Domain.Entities.AudioFormat.CdAudio.ByteRate;
}
