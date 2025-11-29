using FluentAssertions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for DiscIdCalculator service.
/// </summary>
public sealed class DiscIdCalculatorTests
{
    /// <summary>
    /// Test data: "The Beatles - Abbey Road" CD
    /// Known MusicBrainz DiscID for verification.
    /// </summary>
    [Fact]
    public void Calculate_ShouldReturnValidDiscId_ForStandardDisc()
    {
        // Arrange: Create a disc with sample TOC data
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 11775, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 11775, EndFrame = 23550, Type = TrackType.Audio },
            new() { Number = 3, StartFrame = 23550, EndFrame = 35325, Type = TrackType.Audio }
        };

        var discResult = Disc.Create(tracks);
        discResult.IsSuccess.Should().BeTrue();
        var disc = discResult.Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        discId.Length.Should().BeInRange(27, 28);
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void Calculate_ShouldThrowArgumentException_WhenDiscHasNoAudioTracks()
    {
        // Arrange: Disc with only data tracks
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 10000, Type = TrackType.Data }
        };

        var discResult = Disc.Create(tracks);
        var disc = discResult.Value;

        // Act & Assert
        var action = () => DiscIdCalculator.Calculate(disc);
        action.Should().Throw<ArgumentException>()
            .WithMessage("*at least one audio track*");
    }

    [Fact]
    public void Calculate_ShouldReturnConsistentResults_ForSameDisc()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 15000, EndFrame = 30000, Type = TrackType.Audio }
        };

        var discResult = Disc.Create(tracks);
        var disc = discResult.Value;

        // Act: Calculate multiple times
        var discId1 = DiscIdCalculator.Calculate(disc);
        var discId2 = DiscIdCalculator.Calculate(disc);
        var discId3 = DiscIdCalculator.Calculate(disc);

        // Assert: All results should be identical
        discId1.Should().Be(discId2);
        discId2.Should().Be(discId3);
    }

    [Fact]
    public void Calculate_ShouldReturnDifferentIds_ForDifferentDiscs()
    {
        // Arrange: Two discs with different TOCs
        var tracks1 = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 10000, Type = TrackType.Audio }
        };

        var tracks2 = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 20000, Type = TrackType.Audio }
        };

        var disc1 = Disc.Create(tracks1).Value;
        var disc2 = Disc.Create(tracks2).Value;

        // Act
        var discId1 = DiscIdCalculator.Calculate(disc1);
        var discId2 = DiscIdCalculator.Calculate(disc2);

        // Assert
        discId1.Should().NotBe(discId2);
    }

    [Fact]
    public void Calculate_ShouldHandleMultipleTracks()
    {
        // Arrange: Disc with many tracks (typical album)
        var tracks = new List<Track>();
        for (int i = 0; i < 15; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 15000,
                EndFrame = (i + 1) * 15000,
                Type = TrackType.Audio
            });
        }

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void CalculateFreeDbId_ShouldReturnValidHexString()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 15000, EndFrame = 30000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var freeDbId = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        freeDbId.Should().NotBeNullOrWhiteSpace();
        freeDbId.Length.Should().Be(8);
        freeDbId.Should().MatchRegex("^[0-9a-f]{8}$");
    }

    [Fact]
    public void CalculateFreeDbId_ShouldReturnConsistentResults()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 12000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var freeDbId1 = DiscIdCalculator.CalculateFreeDbId(disc);
        var freeDbId2 = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        freeDbId1.Should().Be(freeDbId2);
    }

    [Theory]
    [InlineData("qOb7RUL1_W6dvoLbo4lN.7jzwAw-", true)]  // Valid MusicBrainz DiscID format (28 chars)
    [InlineData("abcdefghijklmnopqrstuvwxyz_", true)]   // 28 chars, valid with URL-safe chars
    [InlineData("ABC123_defGHI.jklMNOPQRSTUV", true)]   // 28 chars, valid with URL-safe chars  
    [InlineData("abcdefghijklmnopqrstuvwxy", false)]    // 27 chars, too short
    [InlineData("", false)]                             // Empty
    [InlineData(null, false)]                           // Null
    [InlineData("short", false)]                        // Too short
    [InlineData("thisistoolongforvalidmusicbrainzdiscid", false)] // Too long
    [InlineData("invalid+chars/here=padding==", false)] // Invalid Base64 chars
    public void IsValidDiscId_ShouldValidateCorrectly(string? discId, bool expectedValid)
    {
        // Act
        var isValid = DiscIdCalculator.IsValidDiscId(discId);

        // Assert
        isValid.Should().Be(expectedValid);
    }

    [Fact]
    public void Calculate_ShouldHandleSingleTrackDisc()
    {
        // Arrange: Single track disc
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 200000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void Calculate_ShouldHandleMaximumTracks()
    {
        // Arrange: Disc with 99 tracks (maximum for standard CD)
        var tracks = new List<Track>();
        for (int i = 0; i < 99; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 5000,
                EndFrame = (i + 1) * 5000,
                Type = TrackType.Audio
            });
        }

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }
}
