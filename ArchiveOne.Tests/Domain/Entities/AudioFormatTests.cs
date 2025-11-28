using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class AudioFormatTests
{
    [Fact]
    public void CdAudio_ShouldHaveStandardValues()
    {
        // Arrange & Act
        var format = AudioFormat.CdAudio;

        // Assert
        format.SampleRate.Should().Be(44100);
        format.Channels.Should().Be(2);
        format.BitsPerSample.Should().Be(16);
    }

    [Fact]
    public void ByteRate_ShouldCalculateCorrectly()
    {
        // Arrange
        var format = AudioFormat.CdAudio;

        // Act
        var byteRate = format.ByteRate;

        // Assert
        // 44100 Hz * 2 channels * 2 bytes (16 bits) = 176,400 bytes/sec
        byteRate.Should().Be(176400);
    }

    [Fact]
    public void BlockAlign_ShouldCalculateCorrectly()
    {
        // Arrange
        var format = AudioFormat.CdAudio;

        // Act
        var blockAlign = format.BlockAlign;

        // Assert
        // 2 channels * 2 bytes (16 bits) = 4 bytes per sample frame
        blockAlign.Should().Be(4);
    }

    [Fact]
    public void AudioFormat_ShouldBeImmutable()
    {
        // Arrange
        var format = AudioFormat.CdAudio;

        // Act
        var modified = format with { SampleRate = 48000 };

        // Assert
        format.SampleRate.Should().Be(44100);
        modified.SampleRate.Should().Be(48000);
        modified.Channels.Should().Be(2);
        modified.BitsPerSample.Should().Be(16);
    }

    [Fact]
    public void CustomFormat_ShouldCalculateCorrectly()
    {
        // Arrange
        var format = new AudioFormat
        {
            SampleRate = 48000,
            Channels = 1,
            BitsPerSample = 24
        };

        // Act & Assert
        // 48000 Hz * 1 channel * 3 bytes (24 bits) = 144,000 bytes/sec
        format.ByteRate.Should().Be(144000);
        // 1 channel * 3 bytes (24 bits) = 3 bytes per sample frame
        format.BlockAlign.Should().Be(3);
    }
}
