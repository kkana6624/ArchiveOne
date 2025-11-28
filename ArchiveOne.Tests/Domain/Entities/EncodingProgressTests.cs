using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class EncodingProgressTests
{
    [Fact]
    public void PercentComplete_ShouldCalculateCorrectly()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "WAV",
            ProcessedBytes = 1000,
            TotalBytes = 2000,
            IsComplete = false
        };

        // Act
        var percent = progress.PercentComplete;

        // Assert
        percent.Should().BeApproximately(50.0, 0.01);
    }

    [Fact]
    public void PercentComplete_ShouldBe100_WhenComplete()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "FLAC",
            ProcessedBytes = 5000,
            TotalBytes = 5000,
            IsComplete = true
        };

        // Act
        var percent = progress.PercentComplete;

        // Assert
        percent.Should().BeApproximately(100.0, 0.01);
    }

    [Fact]
    public void PercentComplete_ShouldBeZero_WhenTotalIsZero()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "MP3",
            ProcessedBytes = 0,
            TotalBytes = 0,
            IsComplete = false
        };

        // Act
        var percent = progress.PercentComplete;

        // Assert
        percent.Should().Be(0.0);
    }

    [Fact]
    public void HasError_ShouldBeTrue_WhenErrorMessageExists()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "AAC",
            ProcessedBytes = 500,
            TotalBytes = 1000,
            IsComplete = false,
            ErrorMessage = "Encoding failed"
        };

        // Act & Assert
        progress.HasError.Should().BeTrue();
    }

    [Fact]
    public void HasError_ShouldBeFalse_WhenErrorMessageIsNull()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "WAV",
            ProcessedBytes = 1000,
            TotalBytes = 2000,
            IsComplete = false,
            ErrorMessage = null
        };

        // Act & Assert
        progress.HasError.Should().BeFalse();
    }

    [Fact]
    public void EncodingProgress_ShouldBeImmutable()
    {
        // Arrange
        var progress = new EncodingProgress
        {
            EncoderName = "FLAC",
            ProcessedBytes = 1000,
            TotalBytes = 5000,
            IsComplete = false
        };

        // Act
        var modified = progress with { ProcessedBytes = 2000 };

        // Assert
        progress.ProcessedBytes.Should().Be(1000);
        modified.ProcessedBytes.Should().Be(2000);
        modified.EncoderName.Should().Be("FLAC");
        modified.TotalBytes.Should().Be(5000);
    }
}
