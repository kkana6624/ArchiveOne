using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for MetadataSearchResult entity.
/// Ensures search results with confidence scoring are properly structured.
/// </summary>
public class MetadataSearchResultTests
{
    [Fact]
    public void Create_ShouldSucceed_WithValidRelease()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.95,
            IsExactMatch = true,
            MatchExplanation = "DiscID exact match"
        };

        // Assert
        result.Release.Should().Be(release);
        result.ConfidenceScore.Should().Be(0.95);
        result.IsExactMatch.Should().BeTrue();
        result.MatchExplanation.Should().Be("DiscID exact match");
    }

    [Fact]
    public void ConfidenceScore_ShouldBeInRange_0To1()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.5
        };

        // Assert
        result.ConfidenceScore.Should().BeInRange(0.0, 1.0);
    }

    [Fact]
    public void MetadataSearchResult_ShouldSupportLowConfidence()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.1,
            IsExactMatch = false,
            MatchExplanation = "Fuzzy match on album title only"
        };

        // Assert
        result.ConfidenceScore.Should().Be(0.1);
        result.IsExactMatch.Should().BeFalse();
    }

    [Fact]
    public void MetadataSearchResult_ShouldSupportHighConfidence()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 1.0,
            IsExactMatch = true
        };

        // Assert
        result.ConfidenceScore.Should().Be(1.0);
        result.IsExactMatch.Should().BeTrue();
    }

    [Fact]
    public void MetadataSearchResult_ShouldBeImmutable()
    {
        // Arrange
        var release1 = CreateSampleRelease();
        var release2 = CreateSampleRelease() with { Title = "Different Album" };

        var original = new MetadataSearchResult
        {
            Release = release1,
            ConfidenceScore = 0.8,
            IsExactMatch = false
        };

        // Act
        var modified = original with
        {
            Release = release2,
            ConfidenceScore = 0.9,
            IsExactMatch = true
        };

        // Assert
        original.Release.Title.Should().Be("Abbey Road");
        original.ConfidenceScore.Should().Be(0.8);
        original.IsExactMatch.Should().BeFalse();

        modified.Release.Title.Should().Be("Different Album");
        modified.ConfidenceScore.Should().Be(0.9);
        modified.IsExactMatch.Should().BeTrue();
    }

    [Fact]
    public void MetadataSearchResult_ShouldAllowNullMatchExplanation()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.75,
            MatchExplanation = null
        };

        // Assert
        result.MatchExplanation.Should().BeNull();
    }

    [Fact]
    public void MetadataSearchResult_ShouldSupportZeroConfidence()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.0,
            IsExactMatch = false,
            MatchExplanation = "No match"
        };

        // Assert
        result.ConfidenceScore.Should().Be(0.0);
        result.IsExactMatch.Should().BeFalse();
    }

    [Fact]
    public void MetadataSearchResult_ShouldCompareByConfidenceScore()
    {
        // Arrange
        var release = CreateSampleRelease();

        var lowConfidence = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.3
        };

        var highConfidence = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.9
        };

        // Act & Assert
        highConfidence.ConfidenceScore.Should().BeGreaterThan(lowConfidence.ConfidenceScore);
    }

    [Fact]
    public void MetadataSearchResult_ShouldContainCompleteReleaseData()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 0.95,
            IsExactMatch = true
        };

        // Assert
        result.Release.Id.Should().Be("123e4567-e89b-12d3-a456-426614174000");
        result.Release.Title.Should().Be("Abbey Road");
        result.Release.Artist.Should().Be("The Beatles");
        result.Release.Recordings.Should().HaveCount(2);
    }

    [Fact]
    public void MetadataSearchResult_ShouldHandleExactMatchWithFullExplanation()
    {
        // Arrange
        var release = CreateSampleRelease();

        // Act
        var result = new MetadataSearchResult
        {
            Release = release,
            ConfidenceScore = 1.0,
            IsExactMatch = true,
            MatchExplanation = "DiscID: IeldkVfIh1wep_M8CMuDvMUWsqM- matched exactly. All track offsets and count verified."
        };

        // Assert
        result.IsExactMatch.Should().BeTrue();
        result.ConfidenceScore.Should().Be(1.0);
        result.MatchExplanation.Should().Contain("DiscID");
        result.MatchExplanation.Should().Contain("matched exactly");
    }

    // Helper method to create sample Release
    private static Release CreateSampleRelease()
    {
        var recordings = new List<Recording>
        {
            new Recording
            {
                Id = "rec-1",
                Title = "Come Together",
                Artist = "The Beatles",
                Position = 1,
                Duration = TimeSpan.FromSeconds(259)
            },
            new Recording
            {
                Id = "rec-2",
                Title = "Something",
                Artist = "The Beatles",
                Position = 2,
                Duration = TimeSpan.FromSeconds(183)
            }
        };

        return new Release
        {
            Id = "123e4567-e89b-12d3-a456-426614174000",
            Title = "Abbey Road",
            Artist = "The Beatles",
            ReleaseDate = new DateTime(1969, 9, 26),
            Barcode = "5099969945250",
            Recordings = recordings.AsReadOnly()
        };
    }
}
