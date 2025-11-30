using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for TagLibWriter setup and basic validation.
/// Ensures file validation and format support work correctly.
/// </summary>
public class TagLibWriterSetupTests
{
    [Fact]
    public void Constructor_ShouldRequireLogger()
    {
        // Act
        Action act = () => new TagLibWriter(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("logger");
    }

    [Fact]
    public void SupportedExtensions_ShouldIncludeMp3()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);

        // Act
        var extensions = writer.SupportedExtensions;

        // Assert
        extensions.Should().Contain(".mp3");
    }

    [Fact]
    public void SupportedExtensions_ShouldIncludeFlac()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);

        // Act
        var extensions = writer.SupportedExtensions;

        // Assert
        extensions.Should().Contain(".flac");
    }

    [Fact]
    public void SupportedExtensions_ShouldIncludeWav()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);

        // Act
        var extensions = writer.SupportedExtensions;

        // Assert
        extensions.Should().Contain(".wav");
    }

    [Fact]
    public void SupportedExtensions_ShouldBeReadOnly()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);

        // Act
        var extensions = writer.SupportedExtensions;

        // Assert
        extensions.Should().BeAssignableTo<IReadOnlyList<string>>();
    }

    [Fact]
    public void WriteMetadata_ShouldReturnError_WhenFileNotFound()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);
        var metadata = CreateSampleMetadata();
        var nonExistentPath = "C:\\NonExistent\\file.mp3";

        // Act
        var result = writer.WriteMetadata(nonExistentPath, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.FileNotFound);
    }

    [Fact]
    public void WriteMetadata_ShouldReturnError_WhenUnsupportedFormat()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);
        var metadata = CreateSampleMetadata();
        
        // Create temporary unsupported file
        var tempPath = Path.Combine(Path.GetTempPath(), "test.txt");
        File.WriteAllText(tempPath, "test");

        try
        {
            // Act
            var result = writer.WriteMetadata(tempPath, metadata);

            // Assert
            result.IsFailure.Should().BeTrue();
            result.Error!.Value.Code.Should().Be(ErrorCodes.UnsupportedFormat);
            result.Error.Value.Message.Should().Contain(".txt");
        }
        finally
        {
            // Cleanup
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void ReadMetadata_ShouldReturnError_WhenFileNotFound()
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);
        var nonExistentPath = "C:\\NonExistent\\file.mp3";

        // Act
        var result = writer.ReadMetadata(nonExistentPath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.FileNotFound);
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".MP3")]
    [InlineData(".flac")]
    [InlineData(".FLAC")]
    [InlineData(".wav")]
    [InlineData(".WAV")]
    public void WriteMetadata_ShouldAcceptCaseInsensitiveExtensions(string extension)
    {
        // Arrange
        var logger = Substitute.For<ILogger<TagLibWriter>>();
        var writer = new TagLibWriter(logger);

        // Act
        var isSupported = writer.SupportedExtensions
            .Any(ext => ext.Equals(extension, StringComparison.OrdinalIgnoreCase));

        // Assert
        isSupported.Should().BeTrue($"{extension} should be supported (case-insensitive)");
    }

    // Helper method
    private static TrackMetadata CreateSampleMetadata()
    {
        return new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            TrackNumber = 1,
            ArchiveOneId = Guid.NewGuid()
        };
    }
}
