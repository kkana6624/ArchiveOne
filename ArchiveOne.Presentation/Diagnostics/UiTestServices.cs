#if DEBUG
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveOne.Presentation.Diagnostics;

/// <summary>Opt-in test dependencies; never compiled into Release builds.</summary>
internal static class UiTestServices
{
    public static void Configure(IServiceCollection services, string[] arguments)
    {
        if (!arguments.Contains("--ui-test", StringComparer.Ordinal)) return;
        var option = Array.IndexOf(arguments, "--settings-path");
        if (option < 0 || option + 1 >= arguments.Length || !Path.IsPathFullyQualified(arguments[option + 1]))
            throw new ArgumentException("--ui-test requires --settings-path with an absolute test profile path.");
        services.AddSingleton<IPreferencesStore>(new PreferencesStore(arguments[option + 1]));
        services.AddSingleton<IDriveDetectionService, TestDrives>();
        services.AddSingleton<ICdDriveFactory, TestDriveFactory>();
        services.AddSingleton<IMusicBrainzClient, TestMetadata>();
        // Never the network: AccurateRip lookups always report "disabled" in UI tests.
        services.AddSingleton<IAccurateRipClient, TestAccurateRip>();
    }

    private sealed class TestDrives : IDriveDetectionService
    {
        public Task<Result<IReadOnlyList<CdDriveInfo>>> GetAvailableDrivesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Result<IReadOnlyList<CdDriveInfo>>.Success((CdDriveInfo[])[new("ui-test", "UI test disc")]));
    }

    private sealed class TestDriveFactory : ICdDriveFactory
    {
        public ICdDrive Create(CdDriveInfo driveInfo) => driveInfo.DevicePath == "ui-test"
            ? new TestDrive() : throw new InvalidOperationException("Only the simulated test disc is available.");
    }

    private sealed class TestDrive : ICdDrive
    {
        public string DriveLetter => "Test";
        public Task<bool> IsDiscPresentAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> SupportsC2Async(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<Result<Disc>> ReadTocAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Disc.Create((Track[])[Track.Create(1, 0, 150).Value, Track.Create(2, 150, 300).Value]));
        public async Task<Result<byte[]>> ReadSectorsAsync(int startSector, int sectorCount, CancellationToken cancellationToken = default)
        {
            await Task.Delay(10, cancellationToken);
            return Result<byte[]>.Success(new byte[sectorCount * 2352]);
        }
        public void Dispose() { }
    }

    private sealed class TestAccurateRip : IAccurateRipClient
    {
        public Task<Result<AccurateRipLookup>> LookupAsync(AccurateRipDiscId id, CancellationToken cancellationToken)
            => Task.FromResult(Result<AccurateRipLookup>.Success(AccurateRipLookup.Disabled));
    }

    private sealed class TestMetadata : IMusicBrainzClient
    {
        public Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(string discId, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Recording> tracks = (Recording[])[
                new() { Id = "test-recording-1", Title = "First track", Artist = "Test artist", Position = 1 },
                new() { Id = "test-recording-2", Title = "Second track", Artist = "Test artist", Position = 2 }];
            IReadOnlyList<Release> releases = (Release[])[
                new() { Id = "test-release-1", Title = "Test album", Artist = "Test artist", DiscId = discId, Recordings = tracks },
                new() { Id = "test-release-2", Title = "Alternate album", Artist = "Test artist", DiscId = discId, Recordings = tracks }];
            return Task.FromResult(Result<IReadOnlyList<Release>>.Success(releases));
        }
        public Task<Result<string>> GetCoverArtUrlAsync(string releaseId, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<string>.Failure(new Error("TEST_NO_ART", "No test cover art")));
        public Task<Result<byte[]>> DownloadCoverArtAsync(string coverArtUrl, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<byte[]>.Failure(new Error("TEST_NO_ART", "No test cover art")));
    }
}
#endif
