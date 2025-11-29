using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class PipelineProgressTests
{
    [Fact]
    public void OverallPercentComplete_ShouldAverage_RippingAndEncoding()
    {
        // Arrange
        var rippingProgress = new RippingProgress
        {
            CurrentSector = 5000,
            TotalSectors = 10000,
            ErrorCount = 0,
            RetryCount = 0,
            C2Supported = false,
            RippingStrategy = "Test"
        };

        var encodingProgress = new List<EncodingProgress>
        {
            new()
            {
                EncoderName = "WAV",
                ProcessedBytes = 3000,
                TotalBytes = 10000,
                IsComplete = false
            }
        };

        var pipelineProgress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Encoding,
            RippingProgress = rippingProgress,
            EncodingProgress = encodingProgress
        };

        // Act
        var percent = pipelineProgress.OverallPercentComplete;

        // Assert
        // Ripping: 50%, Encoding: 30% Å® (50 * 0.5) + (30 * 0.5) = 40%
        percent.Should().BeApproximately(40.0, 0.01);
    }

    [Fact]
    public void OverallPercentComplete_ShouldAverageMultipleEncoders()
    {
        // Arrange
        var rippingProgress = new RippingProgress
        {
            CurrentSector = 10000,
            TotalSectors = 10000,
            ErrorCount = 0,
            RetryCount = 0,
            C2Supported = false,
            RippingStrategy = "Test"
        };

        var encodingProgress = new List<EncodingProgress>
        {
            new()
            {
                EncoderName = "WAV",
                ProcessedBytes = 5000,
                TotalBytes = 10000,
                IsComplete = false
            },
            new()
            {
                EncoderName = "FLAC",
                ProcessedBytes = 7000,
                TotalBytes = 10000,
                IsComplete = false
            },
            new()
            {
                EncoderName = "MP3",
                ProcessedBytes = 9000,
                TotalBytes = 10000,
                IsComplete = false
            }
        };

        var pipelineProgress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Encoding,
            RippingProgress = rippingProgress,
            EncodingProgress = encodingProgress
        };

        // Act
        var percent = pipelineProgress.OverallPercentComplete;

        // Assert
        // Ripping: 100%, Encoding: (50 + 70 + 90) / 3 = 70%
        // Overall: (100 * 0.5) + (70 * 0.5) = 85%
        percent.Should().BeApproximately(85.0, 0.01);
    }

    [Fact]
    public void HasError_ShouldBeTrue_WhenPipelineErrorExists()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Failed,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>(),
            ErrorMessage = "Pipeline failed"
        };

        // Act & Assert
        progress.HasError.Should().BeTrue();
    }

    [Fact]
    public void HasError_ShouldBeTrue_WhenEncodingErrorExists()
    {
        // Arrange
        var encodingProgress = new List<EncodingProgress>
        {
            new()
            {
                EncoderName = "WAV",
                ProcessedBytes = 1000,
                TotalBytes = 5000,
                IsComplete = false,
                ErrorMessage = "Encoding failed"
            }
        };

        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Encoding,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = encodingProgress
        };

        // Act & Assert
        progress.HasError.Should().BeTrue();
    }

    [Fact]
    public void HasError_ShouldBeFalse_WhenNoErrors()
    {
        // Arrange
        var encodingProgress = new List<EncodingProgress>
        {
            new()
            {
                EncoderName = "WAV",
                ProcessedBytes = 1000,
                TotalBytes = 5000,
                IsComplete = false
            }
        };

        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Encoding,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = encodingProgress
        };

        // Act & Assert
        progress.HasError.Should().BeFalse();
    }

    [Fact]
    public void IsComplete_ShouldBeTrue_WhenStageIsCompleted()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Completed,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>()
        };

        // Act & Assert
        progress.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void IsComplete_ShouldBeTrue_WhenStageIsFailed()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Failed,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>()
        };

        // Act & Assert
        progress.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void IsComplete_ShouldBeTrue_WhenStageIsCancelled()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Cancelled,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>()
        };

        // Act & Assert
        progress.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void IsComplete_ShouldBeFalse_WhenStageIsRipping()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Ripping,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>()
        };

        // Act & Assert
        progress.IsComplete.Should().BeFalse();
    }

    [Fact]
    public void PipelineProgress_ShouldBeImmutable()
    {
        // Arrange
        var progress = new PipelineProgress
        {
            CurrentStage = PipelineStage.Ripping,
            RippingProgress = CreateDefaultRippingProgress(),
            EncodingProgress = Array.Empty<EncodingProgress>()
        };

        // Act
        var modified = progress with { CurrentStage = PipelineStage.Encoding };

        // Assert
        progress.CurrentStage.Should().Be(PipelineStage.Ripping);
        modified.CurrentStage.Should().Be(PipelineStage.Encoding);
    }

    private static RippingProgress CreateDefaultRippingProgress() => new()
    {
        CurrentSector = 0,
        TotalSectors = 1000,
        ErrorCount = 0,
        RetryCount = 0,
        C2Supported = false,
        RippingStrategy = "Test"
    };
}
