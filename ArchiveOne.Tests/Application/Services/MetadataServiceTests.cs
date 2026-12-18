using FluentAssertions;
using NSubstitute;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Tests for MetadataService implementation.
/// Ensures metadata retrieval and TrackMetadata creation work correctly.
/// </summary>
public class MetadataServiceTests
{
    [Fact]
    public async Task SearchByDiscIdAsync_ShouldCallMusicBrainzClient()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var discId = "IeldkVfIh1wep_M8CMuDvMUWsqM-";
        var expectedReleases = CreateSampleReleases();

        musicBrainzClient.LookupDiscAsync(discId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(expectedReleases));

        // Act
        var result = await service.SearchByDiscIdAsync(discId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await musicBrainzClient.Received(1).LookupDiscAsync(discId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchByDiscIdAsync_ShouldReturnReleases()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var discId = "test-disc-id";
        var expectedReleases = CreateSampleReleases();

        musicBrainzClient.LookupDiscAsync(discId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(expectedReleases));

        // Act
        var result = await service.SearchByDiscIdAsync(discId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value.First().Title.Should().Be("Abbey Road");
    }

    [Fact]
    public async Task SearchByDiscIdAsync_ShouldPropagateError()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var discId = "unknown-disc-id";
        var error = new Error(ErrorCodes.MetadataNotFound, "No releases found");

        musicBrainzClient.LookupDiscAsync(discId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Failure(error));

        // Act
        var result = await service.SearchByDiscIdAsync(discId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataNotFound);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldGenerateMetadataForEachTrack()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(3);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Should().HaveCount(3);
        result.Should().AllSatisfy(m =>
        {
            m.ArchiveOneId.Should().NotBe(Guid.Empty);
            m.Album.Should().Be("Abbey Road");
            m.Artist.Should().Be("The Beatles");
        });
    }

    [Fact]
    public void CreateTrackMetadata_ShouldAssignUniqueUuids()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(5);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        var uuids = result.Select(m => m.ArchiveOneId).ToList();
        uuids.Should().OnlyHaveUniqueItems("Each track should have a unique UUID");
    }

    [Fact]
    public void CreateTrackMetadata_ShouldMapRecordingToTrack()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(2);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result[0].Title.Should().Be("Come Together");
        result[0].TrackNumber.Should().Be(1);
        result[1].Title.Should().Be("Something");
        result[1].TrackNumber.Should().Be(2);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldSetMusicBrainzIds()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(2);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result[0].MusicBrainzReleaseId.Should().Be(release.Id);
        result[0].MusicBrainzRecordingId.Should().Be("rec-1");
        result[1].MusicBrainzRecordingId.Should().Be("rec-2");
    }

    [Fact]
    public void CreateTrackMetadata_ShouldCarryReleaseCatalogNumberAndLabel()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease() with
        {
            CatalogNumber = "PCS 7088",
            Label = "Apple Records"
        };
        var tracks = CreateSampleTracks(2);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Should().AllSatisfy(m =>
        {
            m.CatalogNumber.Should().Be("PCS 7088");
            m.Label.Should().Be("Apple Records");
            m.Barcode.Should().Be("5099969945250");
        });
    }

    [Fact]
    public void CreateTrackMetadata_ShouldUseDiscTrackNumberAndTrackCount()
    {
        // Arrange: the disc's track numbering wins over the recording position
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = new List<Track>
        {
            new() { Number = 5, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new() { Number = 6, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 7, StartFrame = 15000, EndFrame = 22500, Type = TrackType.Audio }
        }.AsReadOnly();

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result[0].TrackNumber.Should().Be(5);
        result[1].TrackNumber.Should().Be(6);
        result.Should().AllSatisfy(m => m.TotalTracks.Should().Be(3));
    }

    [Fact]
    public void CreateTrackMetadata_ShouldMatchRecordingsByPosition_WhenARecordingIsMissing()
    {
        // Arrange: the release lacks the recording at position 2
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var sample = CreateSampleRelease();
        var release = sample with
        {
            Recordings = new[]
            {
                sample.Recordings[0],
                sample.Recordings[1] with { Id = "rec-3", Title = "Maxwell's Silver Hammer", Position = 3 }
            }
        };
        var tracks = CreateSampleTracks(3);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Select(m => m.Title).Should().Equal("Come Together", "Track 2", "Maxwell's Silver Hammer");
        result[1].MusicBrainzRecordingId.Should().BeNull();
        result[2].MusicBrainzRecordingId.Should().Be("rec-3");
        result[2].TrackNumber.Should().Be(3);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldMatchRecordingsByPosition_WhenRecordingsAreOutOfOrder()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var sample = CreateSampleRelease();
        var release = sample with { Recordings = sample.Recordings.Reverse().ToArray() };
        var tracks = CreateSampleTracks(2);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Select(m => m.MusicBrainzRecordingId).Should().Equal("rec-1", "rec-2");
    }

    [Fact]
    public void CreateTrackMetadata_ShouldMapTheFirstTocTrackToPositionOne_WhenTheDiscStartsAtTrack3()
    {
        // Arrange: MusicBrainz medium positions start at 1 whatever the TOC numbering
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = new[]
        {
            new Track { Number = 3, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new Track { Number = 4, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio }
        };

        // Act
        var result = service.CreateTrackMetadata(release, tracks, firstTrackNumber: 3);

        // Assert
        result.Select(m => m.Title).Should().Equal("Come Together", "Something");
        result.Select(m => m.TrackNumber).Should().Equal(3, 4);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldCountALeadingDataTrack_ForMixedModeDiscs()
    {
        // Arrange: track 1 is data, so audio track 2 is medium position 2
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var sample = CreateSampleRelease();
        var release = sample with
        {
            Recordings = new[]
            {
                sample.Recordings[0] with { Id = "rec-data", Title = "Data", Position = 1 },
                sample.Recordings[0] with { Position = 2 },
                sample.Recordings[1] with { Position = 3 }
            }
        };
        var audioTracks = new[]
        {
            new Track { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio },
            new Track { Number = 3, StartFrame = 15000, EndFrame = 22500, Type = TrackType.Audio }
        };

        // Act
        var result = service.CreateTrackMetadata(release, audioTracks, firstTrackNumber: 1);

        // Assert
        result.Select(m => m.Title).Should().Equal("Come Together", "Something");
        result.Select(m => m.TrackNumber).Should().Equal(2, 3);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldMapTrackNumberToPosition_WhenTheDiscStartsAtTrack1()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(2);

        // Act
        var result = service.CreateTrackMetadata(release, tracks, firstTrackNumber: 1);

        // Assert
        result.Select(m => m.MusicBrainzRecordingId).Should().Equal("rec-1", "rec-2");
        result.Select(m => m.TrackNumber).Should().Equal(1, 2);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldReuseExistingUuids_ForMatchedAndMissingRecordings()
    {
        // Arrange: track 3 has no recording; the ids anchor tracks across release changes
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(3);
        var existing = new Dictionary<int, Guid>
        {
            [1] = Guid.NewGuid(),
            [2] = Guid.NewGuid(),
            [3] = Guid.NewGuid()
        };

        // Act
        var result = service.CreateTrackMetadata(release, tracks, existing);

        // Assert
        result.Select(m => m.ArchiveOneId).Should().Equal(existing[1], existing[2], existing[3]);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldGenerateUuid_OnlyForTracksWithoutAnExistingOne()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(2);
        var kept = Guid.NewGuid();
        var existing = new Dictionary<int, Guid> { [2] = kept, [9] = Guid.NewGuid() };

        // Act
        var result = service.CreateTrackMetadata(release, tracks, existing);

        // Assert
        result[1].ArchiveOneId.Should().Be(kept);
        result[0].ArchiveOneId.Should().NotBeEmpty().And.NotBe(kept);
        result[0].ArchiveOneId.Should().NotBe(existing[9]);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldFillReleaseFields_WhenThereAreFewerRecordingsThanTracks()
    {
        // Arrange: the release has 2 recordings, the disc has 3 tracks
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var release = CreateSampleRelease() with
        {
            CatalogNumber = "PCS 7088",
            Label = "Apple Records",
            DiscNumber = 1,
            TotalDiscs = 2
        };
        var tracks = CreateSampleTracks(3);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Should().HaveCount(3);
        var fallback = result[2];
        fallback.Title.Should().Be("Track 3");
        fallback.TrackNumber.Should().Be(3);
        fallback.TotalTracks.Should().Be(3);
        fallback.DiscNumber.Should().Be(1);
        fallback.TotalDiscs.Should().Be(2);
        fallback.CatalogNumber.Should().Be("PCS 7088");
        fallback.Label.Should().Be("Apple Records");
        fallback.MusicBrainzReleaseId.Should().Be(release.Id);
        fallback.MusicBrainzRecordingId.Should().BeNull();
        fallback.ArchiveOneId.Should().NotBeEmpty();
    }

    [Fact]
    public void CreateTrackMetadata_ShouldFallBackToReleaseArtist_WhenRecordingArtistIsBlank()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var sample = CreateSampleRelease();
        var release = sample with
        {
            Recordings = new[] { sample.Recordings[0] with { Artist = "" } }
        };
        var tracks = CreateSampleTracks(1);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result[0].Artist.Should().Be("The Beatles");
    }

    [Fact]
    public async Task GetCoverArtAsync_ShouldCallMusicBrainzClient()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var imageData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        musicBrainzClient.GetCoverArtUrlAsync(releaseId, Arg.Any<CancellationToken>())
            .Returns(Result<string>.Success("https://coverartarchive.org/release/123/front-500"));
        musicBrainzClient.DownloadCoverArtAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(imageData));

        // Act
        var result = await service.GetCoverArtAsync(releaseId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(imageData);
        await musicBrainzClient.Received(1).GetCoverArtUrlAsync(releaseId, Arg.Any<CancellationToken>());
        await musicBrainzClient.Received(1).DownloadCoverArtAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCoverArtAsync_ShouldReturnError_WhenUrlFetchFails()
    {
        // Arrange
        var musicBrainzClient = Substitute.For<IMusicBrainzClient>();
        var service = new MetadataService(musicBrainzClient);
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var error = new Error(ErrorCodes.CoverArtNotFound, "No cover art available");

        musicBrainzClient.GetCoverArtUrlAsync(releaseId, Arg.Any<CancellationToken>())
            .Returns(Result<string>.Failure(error));

        // Act
        var result = await service.GetCoverArtAsync(releaseId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtNotFound);
    }

    [Fact]
    public void Constructor_ShouldRequireMusicBrainzClient()
    {
        // Act
        Action act = () => new MetadataService(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("musicBrainzClient");
    }

    // Helper methods
    private static IReadOnlyList<Release> CreateSampleReleases()
    {
        return new List<Release>
        {
            CreateSampleRelease(),
            CreateSampleRelease() with { Title = "Let It Be", Id = "different-id" }
        }.AsReadOnly();
    }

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

    private static IReadOnlyList<Track> CreateSampleTracks(int count)
    {
        var tracks = new List<Track>();
        for (int i = 0; i < count; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 7500,
                EndFrame = (i + 1) * 7500,
                Type = TrackType.Audio
            });
        }
        return tracks.AsReadOnly();
    }
}
