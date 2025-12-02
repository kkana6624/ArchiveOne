using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Strategies;
using FluentAssertions;

namespace ArchiveOne.Tests.Infrastructure.Strategies;

public class StandardOutputPathStrategyTests
{
    private readonly StandardOutputPathStrategy _strategy;

    public StandardOutputPathStrategyTests()
    {
        _strategy = new StandardOutputPathStrategy();
    }

    [Fact]
    public void GenerateRelativePath_WithMetadata_ReturnsFormattedPath()
    {
        // Arrange
        // Input: Track 1, Title="Song", Album="Album", Ext=".flac"
        // Expect: "Album{sep}01. Song.flac"
        var trackResult = Track.Create(1, 0, 100);
        var track = trackResult.Value;
        var metadata = new TrackMetadata
        {
            Title = "Song",
            Album = "Album",
            Artist = "Artist", // Required
            TrackNumber = 1, // Required
            ArchiveOneId = Guid.NewGuid() // Required
        };
        var ext = ".flac";

        // Act
        var result = _strategy.GenerateRelativePath(track, metadata, ext);

        // Assert
        var expected = Path.Combine("Album", "01. Song.flac");
        result.Should().Be(expected);
    }

    [Fact]
    public void GenerateRelativePath_WithoutMetadata_ReturnsFallbackPath()
    {
        // Arrange
        // Input: Track 2, Metadata=null, Ext=".wav"
        // Expect: "Unknown Album{sep}Track02.wav"
        var trackResult = Track.Create(2, 100, 200);
        var track = trackResult.Value;
        TrackMetadata? metadata = null;
        var ext = ".wav";

        // Act
        var result = _strategy.GenerateRelativePath(track, metadata, ext);

        // Assert
        var expected = Path.Combine("Unknown Album", "Track02.wav");
        result.Should().Be(expected);
    }

    [Fact]
    public void GenerateRelativePath_WithSanitization_ReturnsSanitizedPath()
    {
        // Arrange
        // Input: Title="Love/Hate", Album="AC:DC"
        // Expect: "AC_DC{sep}01. Love_Hate.flac" (Invalid chars replaced by '_')
        var trackResult = Track.Create(1, 0, 100);
        var track = trackResult.Value;
        var metadata = new TrackMetadata
        {
            Title = "Love/Hate",
            Album = "AC:DC",
            Artist = "Artist", // Required
            TrackNumber = 1, // Required
            ArchiveOneId = Guid.NewGuid() // Required
        };
        var ext = ".flac";

        // Act
        var result = _strategy.GenerateRelativePath(track, metadata, ext);

        // Assert
        var expected = Path.Combine("AC_DC", "01. Love_Hate.flac");
        result.Should().Be(expected);
    }
}
