using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Common;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for TagLibWriter setup and basic validation.
/// Ensures file validation and format support work correctly.
/// </summary>
public sealed class TagLibWriterSetupTests : IDisposable
{
    private readonly TempDirectory _tempDirectory = new();
    private readonly TagLibWriter _writer = new(Substitute.For<ILogger<TagLibWriter>>());

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void Constructor_ShouldRequireLogger()
    {
        // Act
        Action act = () => new TagLibWriter(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("logger");
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".wav")]
    public void SupportedExtensions_ShouldInclude(string extension)
    {
        // Act & Assert
        _writer.SupportedExtensions.Should().Contain(extension);
    }

    [Fact]
    public void WriteMetadata_ShouldReturnError_WhenFileNotFound()
    {
        // Arrange
        var metadata = TagTestFiles.CreateSampleMetadata();
        var nonExistentPath = _tempDirectory.Combine("missing.mp3");

        // Act
        var result = _writer.WriteMetadata(nonExistentPath, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.FileNotFound);
    }

    [Fact]
    public void WriteMetadata_ShouldReturnError_WhenUnsupportedFormat()
    {
        // Arrange
        var metadata = TagTestFiles.CreateSampleMetadata();
        var tempPath = _tempDirectory.Combine("test.txt");
        File.WriteAllText(tempPath, "test");

        // Act
        var result = _writer.WriteMetadata(tempPath, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.UnsupportedFormat);
        result.Error.Value.Message.Should().Contain(".txt");
    }

    [Fact]
    public void ReadMetadata_ShouldReturnError_WhenFileNotFound()
    {
        // Arrange
        var nonExistentPath = _tempDirectory.Combine("missing.mp3");

        // Act
        var result = _writer.ReadMetadata(nonExistentPath);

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
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);
        var metadata = TagTestFiles.CreateSampleMetadata();

        // Act
        var writeResult = _writer.WriteMetadata(path, metadata);

        // Assert
        writeResult.IsSuccess.Should().BeTrue(writeResult.Error?.Message);
        var readResult = _writer.ReadMetadata(path);
        readResult.IsSuccess.Should().BeTrue(readResult.Error?.Message);
        readResult.Value.Title.Should().Be(metadata.Title);
        readResult.Value.ArchiveOneId.Should().Be(metadata.ArchiveOneId);
    }
}
