using FluentAssertions;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Domain.Common;

/// <summary>
/// Tests for ErrorCodes class.
/// Ensures all metadata-related error codes are properly defined.
/// </summary>
public class ErrorCodesTests
{
    [Fact]
    public void ErrorCodes_ShouldHaveMetadataNotFound()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.MetadataNotFound;

        // Assert
        errorCode.Should().Be("METADATA_NOT_FOUND");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveMetadataServiceError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.MetadataServiceError;

        // Assert
        errorCode.Should().Be("METADATA_SERVICE_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveInvalidMetadata()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.InvalidMetadata;

        // Assert
        errorCode.Should().Be("INVALID_METADATA");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveCoverArtNotFound()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.CoverArtNotFound;

        // Assert
        errorCode.Should().Be("COVER_ART_NOT_FOUND");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveCoverArtError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.CoverArtError;

        // Assert
        errorCode.Should().Be("COVER_ART_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveCoverArtDownloadError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.CoverArtDownloadError;

        // Assert
        errorCode.Should().Be("COVER_ART_DOWNLOAD_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveTagWriteError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.TagWriteError;

        // Assert
        errorCode.Should().Be("TAG_WRITE_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveTagReadError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.TagReadError;

        // Assert
        errorCode.Should().Be("TAG_READ_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveUnsupportedFormat()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.UnsupportedFormat;

        // Assert
        errorCode.Should().Be("UNSUPPORTED_FORMAT");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveNetworkError()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.NetworkError;

        // Assert
        errorCode.Should().Be("NETWORK_ERROR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveUnverifiableSector()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.UnverifiableSector;

        // Assert
        errorCode.Should().Be("UNVERIFIABLE_SECTOR");
    }

    [Fact]
    public void ErrorCodes_ShouldHaveNoArchiveOneId()
    {
        // Arrange & Act
        var errorCode = ErrorCodes.NoArchiveOneId;

        // Assert
        errorCode.Should().Be("NO_ARCHIVEONE_ID");
    }
}
