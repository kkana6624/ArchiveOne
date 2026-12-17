using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for MusicBrainzClient JSON parsing.
/// Uses sample JSON responses from MusicBrainz API.
/// </summary>
public class MusicBrainzClientJsonTests
{
    [Fact]
    public async Task LookupDiscAsync_ShouldParseValidJson()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("IeldkVfIh1wep_M8CMuDvMUWsqM-");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeEmpty();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldParseReleaseTitle()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        result.IsSuccess.Should().BeTrue();
        var release = result.Value.First();
        release.Title.Should().Be("Abbey Road");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldParseArtistName()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        var release = result.Value.First();
        release.Artist.Should().Be("The Beatles");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldParseReleaseDate()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        var release = result.Value.First();
        release.ReleaseDate.Should().Be(new DateTime(1969, 9, 26));
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldParseRecordings()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        var release = result.Value.First();
        release.Recordings.Should().HaveCount(2);
        release.Recordings.First().Title.Should().Be("Come Together");
        release.Recordings.Last().Title.Should().Be("Something");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldParseRecordingDuration()
    {
        // Arrange
        var sampleJson = GetAbbeyRoadSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, sampleJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        var recordings = result.Value.First().Recordings;
        recordings.First().Duration.Should().Be(TimeSpan.FromMilliseconds(259000));
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldHandleEmptyReleases()
    {
        // Arrange
        var emptyJson = @"{""releases"":[]}";
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, emptyJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldHandleMultipleReleases()
    {
        // Arrange
        var multipleReleasesJson = GetMultipleReleasesSampleJson();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, multipleReleasesJson);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value.First().Title.Should().Be("Abbey Road");
        result.Value.Last().Title.Should().Be("Abbey Road (Remastered)");
    }

    [Fact]
    public async Task LookupDiscAsync_UsesOnlyTheMatchingDiscAndKeepsTrackArtists()
    {
        const string json = """
        { "releases": [{ "id": "release", "title": "Two discs", "artist-credit": [{"name":"Album artist"}],
          "media": [
            {"position":1,"discs":[{"id":"disc-one"}],"tracks":[{"position":1,"title":"Wrong disc","recording":{"id":"rec1"}}]},
            {"position":2,"discs":[{"id":"disc-two"}],"tracks":[{"position":1,"title":"Correct disc","artist-credit":[{"name":"Guest artist"}],"recording":{"id":"rec2"}}]}
          ] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());
        var result = await client.LookupDiscAsync("disc-two");
        result.IsSuccess.Should().BeTrue();
        var release = result.Value.Single();
        release.Recordings.Should().ContainSingle();
        release.Recordings[0].Title.Should().Be("Correct disc");
        release.Recordings[0].Artist.Should().Be("Guest artist");
        release.DiscNumber.Should().Be(2);
        release.TotalDiscs.Should().Be(2);
    }

    [Fact]
    public async Task LookupDiscAsync_DoesNotGuessAMediumWhenDiscIdsAreMissing()
    {
        const string json = """
        { "releases": [{ "id":"release", "title":"Ambiguous", "media":[
            {"tracks":[{"position":1,"title":"First","recording":{"id":"rec1"}}]},
            {"tracks":[{"position":1,"title":"Second","recording":{"id":"rec2"}}]}
        ] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());
        var result = await client.LookupDiscAsync("unknown");
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldMapFirstIsrcToRecording()
    {
        const string json = """
        { "releases": [{ "id": "release", "title": "With ISRCs", "media": [
            {"tracks":[{"position":1,"title":"Track","recording":{"id":"rec1","isrcs":["GBAYE0601690","GBAYE0601691"]}}]}
        ] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());

        var result = await client.LookupDiscAsync("test-disc-id");

        result.IsSuccess.Should().BeTrue();
        result.Value.Single().Recordings.Single().Isrc.Should().Be("GBAYE0601690");
    }

    [Theory]
    [InlineData("""{"id":"rec1"}""")]
    [InlineData("""{"id":"rec1","isrcs":[]}""")]
    public async Task LookupDiscAsync_ShouldLeaveIsrcNull_WhenRecordingHasNoIsrc(string recordingJson)
    {
        var json = $$"""
        { "releases": [{ "id": "release", "title": "Without ISRCs", "media": [
            {"tracks":[{"position":1,"title":"Track","recording":{{recordingJson}}}]}
        ] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());

        var result = await client.LookupDiscAsync("test-disc-id");

        result.IsSuccess.Should().BeTrue();
        result.Value.Single().Recordings.Single().Isrc.Should().BeNull();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldKeepRecordingsInOrder_WhenNullableFieldsAreNull()
    {
        // MusicBrainz returns "length": null for tracks of unknown duration. Dropping such a
        // recording would shift every later title, because recordings are mapped by index.
        const string json = """
        { "releases": [{ "id": "release", "title": "Nulls", "artist-credit": null, "date": null,
          "barcode": null, "country": null, "media": [
            {"position": null, "tracks": [
              {"position":1,"title":"First","length":1000,"recording":{"id":"rec1"}},
              {"position":2,"title":"Second","length":null,"artist-credit":null,"recording":{"id":"rec2","isrcs":null}},
              {"position":3,"title":"Third","length":3000,"recording":{"id":"rec3"}}
            ]}
        ] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());

        var result = await client.LookupDiscAsync("test-disc-id");

        result.IsSuccess.Should().BeTrue();
        var release = result.Value.Single();
        release.Artist.Should().Be("Unknown Artist");
        release.ReleaseDate.Should().BeNull();
        release.DiscNumber.Should().Be(1);
        release.Recordings.Select(r => r.Title).Should().Equal("First", "Second", "Third");
        release.Recordings[1].Duration.Should().BeNull();
        release.Recordings[1].Artist.Should().BeEmpty();
        release.Recordings[2].Duration.Should().Be(TimeSpan.FromMilliseconds(3000));
    }

    [Theory]
    [InlineData("1969", 1969, 1, 1)]
    [InlineData("1969-09", 1969, 9, 1)]
    [InlineData("1969-09-26", 1969, 9, 26)]
    public async Task LookupDiscAsync_ShouldParsePartialReleaseDates(
        string date, int year, int month, int day)
    {
        var json = $$"""
        { "releases": [{ "id": "release", "title": "Dated", "date": "{{date}}", "media": [{"tracks": []}] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());

        var result = await client.LookupDiscAsync("test-disc-id");

        result.IsSuccess.Should().BeTrue();
        result.Value.Single().ReleaseDate.Should().Be(new DateTime(year, month, day));
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("1969-13")]
    public async Task LookupDiscAsync_ShouldLeaveReleaseDateNull_WhenDateIsEmptyOrInvalid(string date)
    {
        var json = $$"""
        { "releases": [{ "id": "release", "title": "Dated", "date": "{{date}}", "media": [{"tracks": []}] }] }
        """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, json));
        var client = new MusicBrainzClient(http, Substitute.For<ILogger<MusicBrainzClient>>());

        var result = await client.LookupDiscAsync("test-disc-id");

        result.IsSuccess.Should().BeTrue();
        result.Value.Single().ReleaseDate.Should().BeNull();
    }

    // Sample JSON data
    private static string GetAbbeyRoadSampleJson()
    {
        return @"{
            ""releases"": [
                {
                    ""id"": ""123e4567-e89b-12d3-a456-426614174000"",
                    ""title"": ""Abbey Road"",
                    ""date"": ""1969-09-26"",
                    ""country"": ""GB"",
                    ""barcode"": ""5099969945250"",
                    ""artist-credit"": [
                        {
                            ""name"": ""The Beatles"",
                            ""artist"": {
                                ""id"": ""b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d"",
                                ""name"": ""The Beatles""
                            }
                        }
                    ],
                    ""media"": [
                        {
                            ""format"": ""CD"",
                            ""track-count"": 2,
                            ""tracks"": [
                                {
                                    ""id"": ""track-1"",
                                    ""position"": 1,
                                    ""title"": ""Come Together"",
                                    ""length"": 259000,
                                    ""recording"": {
                                        ""id"": ""rec-1"",
                                        ""title"": ""Come Together"",
                                        ""length"": 259000
                                    }
                                },
                                {
                                    ""id"": ""track-2"",
                                    ""position"": 2,
                                    ""title"": ""Something"",
                                    ""length"": 183000,
                                    ""recording"": {
                                        ""id"": ""rec-2"",
                                        ""title"": ""Something"",
                                        ""length"": 183000
                                    }
                                }
                            ]
                        }
                    ]
                }
            ]
        }";
    }

    private static string GetMultipleReleasesSampleJson()
    {
        return @"{
            ""releases"": [
                {
                    ""id"": ""123e4567-e89b-12d3-a456-426614174000"",
                    ""title"": ""Abbey Road"",
                    ""date"": ""1969-09-26"",
                    ""artist-credit"": [{""name"": ""The Beatles""}],
                    ""media"": [{""tracks"": []}]
                },
                {
                    ""id"": ""different-release-id"",
                    ""title"": ""Abbey Road (Remastered)"",
                    ""date"": ""2009-09-09"",
                    ""artist-credit"": [{""name"": ""The Beatles""}],
                    ""media"": [{""tracks"": []}]
                }
            ]
        }";
    }
}
