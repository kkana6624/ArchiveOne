using FluentAssertions;
using NSubstitute;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Tests for IMetadataService interface contract.
/// Ensures the service interface is properly defined and mockable.
/// </summary>
public class IMetadataServiceTests
{
    [Fact]
    public async Task SearchByDiscIdAsync_ShouldReturnReleases_WhenCalled()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var discId = "IeldkVfIh1wep_M8CMuDvMUWsqM-";
        var expectedReleases = CreateSampleReleases();

        service.SearchByDiscIdAsync(discId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(expectedReleases));

        // Act
        var result = await service.SearchByDiscIdAsync(discId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        await service.Received(1).SearchByDiscIdAsync(discId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchByDiscIdAsync_ShouldReturnError_WhenNotFound()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var discId = "unknown-disc-id";
        var error = new Error(ErrorCodes.MetadataNotFound, "No releases found");

        service.SearchByDiscIdAsync(discId, Arg.Any<CancellationToken>())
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
        var service = Substitute.For<IMetadataService>();
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(3);
        var expectedMetadata = CreateSampleMetadata(3);

        service.CreateTrackMetadata(release, tracks)
            .Returns(expectedMetadata);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        result.Should().HaveCount(3);
        result.Should().AllSatisfy(m =>
        {
            m.ArchiveOneId.Should().NotBe(Guid.Empty);
            m.Album.Should().Be("Abbey Road");
            m.Artist.Should().NotBeNullOrEmpty();
        });

        service.Received(1).CreateTrackMetadata(release, tracks);
    }

    [Fact]
    public void CreateTrackMetadata_ShouldAssignUniqueUuids()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var release = CreateSampleRelease();
        var tracks = CreateSampleTracks(5);
        var metadata = CreateSampleMetadata(5);

        service.CreateTrackMetadata(release, tracks)
            .Returns(metadata);

        // Act
        var result = service.CreateTrackMetadata(release, tracks);

        // Assert
        var uuids = result.Select(m => m.ArchiveOneId).ToList();
        uuids.Should().OnlyHaveUniqueItems("Each track should have a unique UUID");
    }

    [Fact]
    public async Task GetCoverArtAsync_ShouldReturnImageData()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var expectedImageData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPEG header

        service.GetCoverArtAsync(releaseId, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(expectedImageData));

        // Act
        var result = await service.GetCoverArtAsync(releaseId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(expectedImageData);
    }

    [Fact]
    public async Task GetCoverArtAsync_ShouldReturnError_WhenNotFound()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var error = new Error(ErrorCodes.CoverArtNotFound, "No cover art available");

        service.GetCoverArtAsync(releaseId, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(error));

        // Act
        var result = await service.GetCoverArtAsync(releaseId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtNotFound);
    }

    [Fact]
    public async Task SearchByDiscIdAsync_ShouldSupportCancellation()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var discId = "test-disc-id";
        var cts = new CancellationTokenSource();
        cts.Cancel();

        service.SearchByDiscIdAsync(discId, cts.Token)
            .Returns(Result<IReadOnlyList<Release>>.Failure(
                new Error(ErrorCodes.OperationCancelled, "Operation cancelled")));

        // Act
        var result = await service.SearchByDiscIdAsync(discId, cts.Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
    }

    [Fact]
    public async Task GetCoverArtAsync_ShouldSupportCancellation()
    {
        // Arrange
        var service = Substitute.For<IMetadataService>();
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";
        var cts = new CancellationTokenSource();
        cts.Cancel();

        service.GetCoverArtAsync(releaseId, cts.Token)
            .Returns(Result<byte[]>.Failure(
                new Error(ErrorCodes.OperationCancelled, "Operation cancelled")));

        // Act
        var result = await service.GetCoverArtAsync(releaseId, cts.Token);

        // Assert
        result.IsFailure.Should().BeTrue();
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

    private static IReadOnlyList<TrackMetadata> CreateSampleMetadata(int count)
    {
        var metadata = new List<TrackMetadata>();
        for (int i = 0; i < count; i++)
        {
            metadata.Add(new TrackMetadata
            {
                Title = $"Track {i + 1}",
                Artist = "The Beatles",
                Album = "Abbey Road",
                TrackNumber = i + 1,
                ArchiveOneId = Guid.NewGuid()
            });
        }
        return metadata.AsReadOnly();
    }
}
