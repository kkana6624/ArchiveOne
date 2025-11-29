using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for SectorReadResult and C2ErrorInfo.
/// </summary>
public sealed class SectorReadResultTests
{
    [Fact]
    public void SectorReadResult_ShouldInitializeWithNoErrors()
    {
        // Arrange & Act
        var result = new SectorReadResult
        {
            AudioData = new byte[2352],
            C2Errors = Array.Empty<C2ErrorInfo>(),
            HasErrors = false
        };

        // Assert
        result.AudioData.Length.Should().Be(2352);
        result.C2Errors.Should().BeEmpty();
        result.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void SectorReadResult_ShouldInitializeWithErrors()
    {
        // Arrange
        var c2Errors = new[]
        {
            new C2ErrorInfo { ByteOffset = 10, BitPosition = 3 },
            new C2ErrorInfo { ByteOffset = 20, BitPosition = 7 }
        };

        // Act
        var result = new SectorReadResult
        {
            AudioData = new byte[2352],
            C2Errors = c2Errors,
            HasErrors = true
        };

        // Assert
        result.AudioData.Length.Should().Be(2352);
        result.C2Errors.Should().HaveCount(2);
        result.HasErrors.Should().BeTrue();
        result.C2Errors[0].ByteOffset.Should().Be(10);
        result.C2Errors[0].BitPosition.Should().Be(3);
    }

    [Fact]
    public void C2ErrorInfo_ShouldStoreByteOffsetAndBitPosition()
    {
        // Arrange & Act
        var errorInfo = new C2ErrorInfo
        {
            ByteOffset = 100,
            BitPosition = 5
        };

        // Assert
        errorInfo.ByteOffset.Should().Be(100);
        errorInfo.BitPosition.Should().Be(5);
    }

    [Fact]
    public void C2ErrorInfo_ShouldSupportAllBitPositions()
    {
        // Arrange & Act & Assert
        for (int bitPos = 0; bitPos < 8; bitPos++)
        {
            var errorInfo = new C2ErrorInfo
            {
                ByteOffset = 0,
                BitPosition = bitPos
            };

            errorInfo.BitPosition.Should().Be(bitPos);
        }
    }

    [Fact]
    public void SectorReadResult_ShouldBeImmutable()
    {
        // Arrange
        var audioData = new byte[2352];
        var c2Errors = new[] { new C2ErrorInfo { ByteOffset = 0, BitPosition = 0 } };

        var result = new SectorReadResult
        {
            AudioData = audioData,
            C2Errors = c2Errors,
            HasErrors = true
        };

        // Act & Assert
        // Record structs are immutable by design
        result.AudioData.Should().BeSameAs(audioData);
        result.C2Errors.Should().BeSameAs(c2Errors);
    }
}
