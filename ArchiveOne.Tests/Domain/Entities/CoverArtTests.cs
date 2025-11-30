using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for CoverArt entity.
/// Ensures cover art data is properly validated and created.
/// </summary>
public class CoverArtTests
{
    [Fact]
    public void Create_ShouldSucceed_WithValidData()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var url = "https://coverartarchive.org/release/123e4567-e89b-12d3-a456-426614174000/front-500";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ReleaseId.Should().Be(releaseId);
        result.Value.Url.Should().Be(url);
        result.Value.IsFront.Should().BeTrue();
        result.Value.ImageData.Should().BeNull();
    }

    [Fact]
    public void Create_ShouldSucceed_WithImageData()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var url = "https://coverartarchive.org/release/123/front-500";
        var imageData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPEG header

        // Act
        var result = CoverArt.Create(releaseId, url, imageData);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ImageData.Should().NotBeNull();
        result.Value.ImageData.Should().BeEquivalentTo(imageData);
        result.Value.ImageData.Should().HaveCount(4);
    }

    [Fact]
    public void Create_ShouldFail_WithEmptyReleaseId()
    {
        // Arrange
        var releaseId = "";
        var url = "https://coverartarchive.org/release/123/front-500";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().NotBeNull();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidMetadata);
        result.Error.Value.Message.Should().Contain("Release ID");
    }

    [Fact]
    public void Create_ShouldFail_WithNullReleaseId()
    {
        // Arrange
        string releaseId = null!;
        var url = "https://coverartarchive.org/release/123/front-500";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidMetadata);
        result.Error.Value.Message.Should().Contain("Release ID");
    }

    [Fact]
    public void Create_ShouldFail_WithWhitespaceReleaseId()
    {
        // Arrange
        var releaseId = "   ";
        var url = "https://coverartarchive.org/release/123/front-500";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidMetadata);
    }

    [Fact]
    public void Create_ShouldFail_WithEmptyUrl()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var url = "";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidMetadata);
        result.Error.Value.Message.Should().Contain("URL");
    }

    [Fact]
    public void Create_ShouldFail_WithNullUrl()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        string url = null!;

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidMetadata);
        result.Error.Value.Message.Should().Contain("URL");
    }

    [Fact]
    public void CoverArt_ShouldBeImmutable()
    {
        // Arrange
        var originalResult = CoverArt.Create(
            "123e4567-e89b-12d3-a456-426614174000",
            "https://coverartarchive.org/release/123/front-500"
        );
        var original = originalResult.Value;

        // Act
        var modified = original with
        {
            MimeType = "image/jpeg",
            Width = 500,
            Height = 500
        };

        // Assert
        original.MimeType.Should().BeNull();
        original.Width.Should().BeNull();
        original.Height.Should().BeNull();

        modified.MimeType.Should().Be("image/jpeg");
        modified.Width.Should().Be(500);
        modified.Height.Should().Be(500);
        modified.ReleaseId.Should().Be(original.ReleaseId);
        modified.Url.Should().Be(original.Url);
    }

    [Fact]
    public void CoverArt_ShouldHaveDefaultIsFrontValue()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var url = "https://coverartarchive.org/release/123/front-500";

        // Act
        var result = CoverArt.Create(releaseId, url);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.IsFront.Should().BeTrue("IsFront should default to true");
    }

    [Fact]
    public void CoverArt_ShouldAllowModifyingIsFront()
    {
        // Arrange
        var result = CoverArt.Create(
            "123e4567-e89b-12d3-a456-426614174000",
            "https://coverartarchive.org/release/123/back-500"
        );
        var original = result.Value;

        // Act
        var backCover = original with { IsFront = false };

        // Assert
        original.IsFront.Should().BeTrue();
        backCover.IsFront.Should().BeFalse();
    }

    [Fact]
    public void CoverArt_ShouldSupportAllOptionalFields()
    {
        // Arrange
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var url = "https://coverartarchive.org/release/123/front-500";
        var imageData = new byte[] { 0xFF, 0xD8, 0xFF };

        // Act
        var result = CoverArt.Create(releaseId, url, imageData);
        var coverArt = result.Value with
        {
            MimeType = "image/jpeg",
            Width = 500,
            Height = 500,
            IsFront = true
        };

        // Assert
        coverArt.ReleaseId.Should().Be(releaseId);
        coverArt.Url.Should().Be(url);
        coverArt.ImageData.Should().BeEquivalentTo(imageData);
        coverArt.MimeType.Should().Be("image/jpeg");
        coverArt.Width.Should().Be(500);
        coverArt.Height.Should().Be(500);
        coverArt.IsFront.Should().BeTrue();
    }
}
