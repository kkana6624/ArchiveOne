using FluentAssertions;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Domain.Common;

/// <summary>
/// Tests for ErrorCodes class.
/// Pins the string values of the error codes, which appear in logs and results.
/// </summary>
public class ErrorCodesTests
{
    [Theory]
    [InlineData(ErrorCodes.MetadataNotFound, "METADATA_NOT_FOUND")]
    [InlineData(ErrorCodes.MetadataServiceError, "METADATA_SERVICE_ERROR")]
    [InlineData(ErrorCodes.CoverArtNotFound, "COVER_ART_NOT_FOUND")]
    [InlineData(ErrorCodes.CoverArtError, "COVER_ART_ERROR")]
    [InlineData(ErrorCodes.CoverArtDownloadError, "COVER_ART_DOWNLOAD_ERROR")]
    [InlineData(ErrorCodes.TagWriteError, "TAG_WRITE_ERROR")]
    [InlineData(ErrorCodes.TagReadError, "TAG_READ_ERROR")]
    [InlineData(ErrorCodes.UnsupportedFormat, "UNSUPPORTED_FORMAT")]
    [InlineData(ErrorCodes.NetworkError, "NETWORK_ERROR")]
    [InlineData(ErrorCodes.UnverifiableSector, "UNVERIFIABLE_SECTOR")]
    [InlineData(ErrorCodes.NoArchiveOneId, "NO_ARCHIVEONE_ID")]
    [InlineData(ErrorCodes.AccurateRipUnsupportedDisc, "ACCURATERIP_UNSUPPORTED_DISC")]
    [InlineData(ErrorCodes.AccurateRipInvalidResponse, "ACCURATERIP_INVALID_RESPONSE")]
    [InlineData(ErrorCodes.InvalidReadOffset, "INVALID_READ_OFFSET")]
    [InlineData(ErrorCodes.AccurateRipServiceError, "ACCURATERIP_SERVICE_ERROR")]
    public void ErrorCodes_ShouldHaveExpectedValue(string errorCode, string expected)
    {
        errorCode.Should().Be(expected);
    }
}
