using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using FluentAssertions;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class CdRipperViewModelTests : IDisposable
{
    private readonly ICdDrive _drive = Substitute.For<ICdDrive>();
    private readonly IDriveDetectionService _drives = Substitute.For<IDriveDetectionService>();
    private readonly IMetadataService _metadata = Substitute.For<IMetadataService>();
    private readonly IRipDiscUseCase _rip = Substitute.For<IRipDiscUseCase>();
    private readonly IPreferencesStore _store = Substitute.For<IPreferencesStore>();
    private readonly SettingsViewModel _settings;
    private readonly CdRipperViewModel _session;
    private readonly MetadataViewModel _editor;

    public CdRipperViewModelTests()
    {
        _settings = new SettingsViewModel(_store, _drives) { OutputDirectory = Path.GetTempPath() };
        var factory = Substitute.For<ICdDriveFactory>();
        factory.Create(Arg.Any<CdDriveInfo>()).Returns(_drive);
        _metadata.CalculateDiscId(Arg.Any<Disc>()).Returns("test-disc-id");
        _metadata.SearchByDiscIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(Array.Empty<Release>()));
        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(true);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Disc.Create([Track.Create(1, 0, 26).Value]));
        _session = new CdRipperViewModel(_drives, factory, _metadata, _rip, _settings, NullLogger<CdRipperViewModel>.Instance);
        _session.SelectedDrive = new CdDriveInfo("D:", "Test");
        _editor = new MetadataViewModel(_session);
    }

    public void Dispose() { _editor.Dispose(); _session.Dispose(); }

    private static Release CreateRelease(string id) =>
        new() { Id = id, Title = $"Album {id}", Artist = "Artist", Recordings = [] };

    private static TrackMetadata CreateTrackMetadata(int trackNumber, string title, IReadOnlyDictionary<int, Guid>? ids = null) =>
        new()
        {
            Title = title, Artist = "Artist", Album = "Album", TrackNumber = trackNumber,
            ArchiveOneId = ids != null && ids.TryGetValue(trackNumber, out var id) ? id : Guid.NewGuid()
        };

    /// <summary>Makes the disc hold two tracks and the search return the given releases.</summary>
    private void SetUpTwoTrackDiscWithReleases(params Release[] releases)
    {
        _drive.ReadTocAsync(Arg.Any<CancellationToken>())
            .Returns(Disc.Create([Track.Create(1, 0, 26).Value, Track.Create(2, 26, 52).Value]));
        _metadata.SearchByDiscIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(releases));
        foreach (var release in releases)
        {
            // Like the real service, reuse the UUIDs the view model passes in.
            _metadata.CreateTrackMetadata(release, Arg.Any<IReadOnlyList<Track>>(), Arg.Any<IReadOnlyDictionary<int, Guid>?>(), Arg.Any<int?>())
                .Returns(call =>
                {
                    var ids = call.ArgAt<IReadOnlyDictionary<int, Guid>?>(2);
                    return new[] { CreateTrackMetadata(1, $"{release.Id} one", ids), CreateTrackMetadata(2, $"{release.Id} two", ids) };
                });
        }
    }

    private static Result<RipDiscReport> EmptyReport => new RipDiscReport([]);

    private void SetUpRipResult(Result<RipDiscReport> result) =>
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(), Arg.Any<Disc?>(), Arg.Any<ReadOffset?>()).Returns(result);

    [Fact]
    public async Task ReloadFailureClearsThePreviousDiscAndDisablesRipping()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        _session.CanStartRip.Should().BeTrue();
        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(false);
        await _session.LoadDiscCommand.ExecuteAsync(null);
        _session.Tracks.Should().BeEmpty();
        _session.LoadedDisc.Should().BeNull();
        _session.CanStartRip.Should().BeFalse();
        _editor.TrackMetadata.Should().BeEmpty();
    }

    [Fact]
    public async Task IndividualTrackSelectionUpdatesCommandAvailability()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        _session.Tracks[0].IsSelected = false;
        _session.StartRipCommand.CanExecute(null).Should().BeFalse();
        _session.Tracks[0].IsSelected = true;
        _session.StartRipCommand.CanExecute(null).Should().BeTrue();
        foreach (var encoder in _settings.EncoderConfigs) encoder.IsEnabled = false;
        _session.StartRipCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task EditingBlocksDiscChangesAndApplyPassesTheSameUuidToTheRip()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var edit = _editor.TrackMetadata.Single();
        edit.Title = "Edited title"; edit.Artist = "Artist"; edit.Album = "Album";
        _session.CanStartRip.Should().BeFalse();
        _session.LoadDiscCommand.CanExecute(null).Should().BeFalse();
        _editor.ApplyEditsCommand.Execute(null);
        _session.Tracks.Single().Metadata!.ArchiveOneId.Should().Be(edit.ArchiveOneId);
        _session.CanStartRip.Should().BeTrue();
        SetUpRipResult(EmptyReport);
        await _session.StartRipCommand.ExecuteAsync(null);
        await _rip.Received(1).ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Is<string>(p => p.StartsWith(_settings.OutputDirectory) && p != _settings.OutputDirectory),
            Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Is<IReadOnlyDictionary<int, TrackMetadata>>(m => m[1].Title == "Edited title" && m[1].ArchiveOneId == edit.ArchiveOneId),
            Arg.Any<Disc?>(), Arg.Any<ReadOffset?>());
        _session.OverallProgress.Should().Be(100);
    }

    [Fact]
    public async Task InvalidEditsStayPendingAndCanBeDiscarded()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        _editor.TrackMetadata[0].Title = string.Empty;
        _editor.ApplyEditsCommand.Execute(null);
        _editor.IsDirty.Should().BeTrue();
        _session.CanStartRip.Should().BeFalse();
        _editor.DiscardEditsCommand.Execute(null);
        _editor.IsDirty.Should().BeFalse();
        _session.CanStartRip.Should().BeTrue();
    }

    [Fact]
    public async Task RunningOperationLocksSettingsAndSupportsCancellation()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(), Arg.Any<Disc?>(), Arg.Any<ReadOffset?>()).Returns(async call =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return EmptyReport;
            });
        var running = _session.StartRipCommand.ExecuteAsync(null);
        await started.Task;
        _settings.CanEdit.Should().BeFalse();
        _session.LoadDrivesCommand.CanExecute(null).Should().BeFalse();
        _session.CancelRipCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        _settings.CanEdit.Should().BeTrue();
        _session.IsRipping.Should().BeFalse();
    }

    [Fact]
    public async Task SelectingAnotherReleaseReplacesMetadataButKeepsEachTracksUuid()
    {
        // Arrange
        var first = CreateRelease("r1");
        var second = CreateRelease("r2");
        SetUpTwoTrackDiscWithReleases(first, second);
        await _session.LoadDiscCommand.ExecuteAsync(null);
        _session.SelectedRelease!.Release.Should().Be(first);
        var uuids = _session.Tracks.Select(t => t.Metadata!.ArchiveOneId).ToArray();

        // Act
        _session.SelectedRelease = _session.ReleaseCandidates[1];

        // Assert
        _session.Tracks.Select(t => t.Metadata!.Title).Should().Equal("r2 one", "r2 two");
        _session.Tracks.Select(t => t.Metadata!.ArchiveOneId).Should().Equal(uuids);
        uuids.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task SelectingAnotherReleasePassesEachTracksUuidToTheMetadataService()
    {
        // Arrange
        var first = CreateRelease("r1");
        var second = CreateRelease("r2");
        SetUpTwoTrackDiscWithReleases(first, second);
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var uuids = _session.Tracks.Select(t => t.Metadata!.ArchiveOneId).ToArray();

        // Act
        _session.SelectedRelease = _session.ReleaseCandidates[1];

        // Assert: the UUID anchor rule lives in the service, not the view model
        _metadata.Received(1).CreateTrackMetadata(second, Arg.Any<IReadOnlyList<Track>>(),
            Arg.Is<IReadOnlyDictionary<int, Guid>?>(ids => ids != null && ids.Count == 2
                && ids[1] == uuids[0] && ids[2] == uuids[1]), Arg.Any<int?>());
    }

    [Fact]
    public async Task SelectingAReleasePassesTheDiscsFirstTrackNumberIncludingALeadingDataTrack()
    {
        // Arrange: a Mixed Mode disc, track 1 is data and only tracks 2-3 are listed
        var release = CreateRelease("r1");
        SetUpTwoTrackDiscWithReleases(release);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Disc.Create([
            Track.Create(1, 0, 26, TrackType.Data).Value,
            Track.Create(2, 26, 52).Value,
            Track.Create(3, 52, 78).Value]));

        // Act
        await _session.LoadDiscCommand.ExecuteAsync(null);

        // Assert
        _session.Tracks.Select(t => t.TrackNumber).Should().Equal(2, 3);
        _metadata.Received(1).CreateTrackMetadata(release,
            Arg.Is<IReadOnlyList<Track>>(tracks => tracks.Select(t => t.Number).SequenceEqual(new[] { 2, 3 })),
            Arg.Any<IReadOnlyDictionary<int, Guid>?>(), 1);
    }

    [Fact]
    public async Task SelectingAnotherReleaseWhileRippingIsIgnored()
    {
        // Arrange
        var first = CreateRelease("r1");
        var second = CreateRelease("r2");
        SetUpTwoTrackDiscWithReleases(first, second);
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(), Arg.Any<Disc?>(), Arg.Any<ReadOffset?>()).Returns(async call =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return EmptyReport;
            });
        var running = _session.StartRipCommand.ExecuteAsync(null);
        await started.Task;

        // Act
        _session.SelectedRelease = _session.ReleaseCandidates[1];

        // Assert
        _session.Tracks.Select(t => t.Metadata!.Title).Should().Equal("r1 one", "r1 two");
        _metadata.DidNotReceive().CreateTrackMetadata(second, Arg.Any<IReadOnlyList<Track>>(), Arg.Any<IReadOnlyDictionary<int, Guid>?>(), Arg.Any<int?>());
        _session.CancelRipCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task FailedMetadataRefreshKeepsAppliedEditsAndCandidates()
    {
        // Arrange
        SetUpTwoTrackDiscWithReleases(CreateRelease("r1"));
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var edited = _session.Tracks[0].Metadata! with { Title = "Edited title" };
        _session.ApplyEdits([edited]);
        _metadata.SearchByDiscIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Failure(new Error("TEST_ERROR", "offline")));

        // Act
        await _session.RefreshMetadataCommand.ExecuteAsync(null);

        // Assert
        _session.HasError.Should().BeTrue();
        _session.StatusMessage.Should().Be(UiText.Get("MetadataUnavailable", "offline"));
        _session.Tracks[0].Metadata.Should().Be(edited);
        _session.Tracks[1].Metadata!.Title.Should().Be("r1 two");
        _session.ReleaseCandidates.Should().ContainSingle();
    }

    [Fact]
    public async Task LoadingDrivesWithNoDrivesLeavesNothingSelected()
    {
        // Arrange
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Success(Array.Empty<CdDriveInfo>()));

        // Act
        await _session.LoadDrivesCommand.ExecuteAsync(null);

        // Assert
        _session.AvailableDrives.Should().BeEmpty();
        _session.SelectedDrive.Should().BeNull();
        _session.HasError.Should().BeFalse();
        _session.StatusMessage.Should().Be(UiText.Get("NoDrives", 0));
        _session.LoadDiscCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task LoadingDrivesFailureReportsTheErrorAndClearsTheSelection()
    {
        // Arrange
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Failure(new Error("TEST_ERROR", "no access")));

        // Act
        await _session.LoadDrivesCommand.ExecuteAsync(null);

        // Assert
        _session.AvailableDrives.Should().BeEmpty();
        _session.SelectedDrive.Should().BeNull();
        _session.HasError.Should().BeTrue();
        _session.StatusMessage.Should().Be("no access");
        _session.IsLoading.Should().BeFalse();
    }

    [Fact]
    public async Task LoadingDrivesSelectsTheFirstDrive()
    {
        // Arrange
        var drives = new[] { new CdDriveInfo("E:", "First"), new CdDriveInfo("F:", "Second") };
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Success(drives));

        // Act
        await _session.LoadDrivesCommand.ExecuteAsync(null);

        // Assert
        _session.AvailableDrives.Should().Equal(drives);
        _session.SelectedDrive.Should().Be(drives[0]);
        _session.StatusMessage.Should().Be(UiText.Get("DrivesFound", 2));
    }

    [Fact]
    public async Task RipFailureMarksEveryUnfinishedTrackFailed()
    {
        // Arrange
        SetUpTwoTrackDiscWithReleases(CreateRelease("r1"));
        await _session.LoadDiscCommand.ExecuteAsync(null);
        SetUpRipResult(Result<RipDiscReport>.Failure(new Error(ErrorCodes.EncodingError, "disk full")));

        // Act
        await _session.StartRipCommand.ExecuteAsync(null);

        // Assert
        _session.HasError.Should().BeTrue();
        _session.StatusMessage.Should().Be("disk full");
        _session.IsRipping.Should().BeFalse();
        _session.Tracks.Should().AllSatisfy(t =>
        {
            t.IsCompleted.Should().BeFalse();
            t.Progress.Should().Be(0);
            t.Status.Should().Be(UiText.Get("TrackFailed", "disk full"));
        });
    }

    [Fact]
    public async Task CancelledRipMarksEveryUnfinishedTrackCancelledWithoutAnError()
    {
        // Arrange
        SetUpTwoTrackDiscWithReleases(CreateRelease("r1"));
        await _session.LoadDiscCommand.ExecuteAsync(null);
        SetUpRipResult(Result<RipDiscReport>.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled")));

        // Act
        await _session.StartRipCommand.ExecuteAsync(null);

        // Assert
        _session.HasError.Should().BeFalse();
        _session.StatusMessage.Should().Be(UiText.Get("Cancelled"));
        _session.Tracks.Should().AllSatisfy(t =>
        {
            t.IsCompleted.Should().BeFalse();
            t.Status.Should().Be(UiText.Get("TrackCancelled"));
        });
    }

    [Fact]
    public async Task StartRipPassesTheEnabledEncoderSettingsToTheUseCase()
    {
        // Arrange
        await _session.LoadDiscCommand.ExecuteAsync(null);
        var flac = _settings.EncoderConfigs.Single(e => e.EncoderName == "FLAC");
        flac.FlacCompressionLevel = 8;
        flac.FlacVerifyEncoding = false;
        var mp3 = _settings.EncoderConfigs.Single(e => e.EncoderName == "MP3");
        mp3.IsEnabled = true;
        mp3.Mp3Mode = Mp3EncodingMode.ABR;
        mp3.Mp3Bitrate = 256;
        _settings.EncoderConfigs.Single(e => e.EncoderName == "WAV").IsEnabled = false;
        EncoderSettings[]? passed = null;
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(),
            Arg.Do<IEnumerable<EncoderSettings>>(s => passed = s.ToArray()),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(), Arg.Any<Disc?>(), Arg.Any<ReadOffset?>()).Returns(EmptyReport);

        // Act
        await _session.StartRipCommand.ExecuteAsync(null);

        // Assert
        passed.Should().Equal(
            new EncoderSettings("FLAC", ".flac", Bitrate: 320, CompressionLevel: 8, Verify: false,
                Mp3Mode: Mp3EncodingMode.CBR, Mp3VbrQuality: 2),
            new EncoderSettings("MP3", ".mp3", Bitrate: 256, CompressionLevel: 5, Verify: true,
                Mp3Mode: Mp3EncodingMode.ABR, Mp3VbrQuality: 2));
        await _rip.Received(1).ExecuteAsync(new CdDriveInfo("D:", "Test"),
            Arg.Is<IEnumerable<Track>>(t => t.Select(x => x.Number).SequenceEqual(new[] { 1 })),
            Arg.Any<IEnumerable<EncoderSettings>>(), Arg.Any<string>(),
            Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(),
            Arg.Is<Disc?>(d => d.HasValue && d.Value.Tracks.Count == 1 && d.Value.AudioLeadOutFrame == 26),
            Arg.Any<ReadOffset?>());
    }

    private static readonly CdDriveInfo PlextorDrive = new(@"\\.\E:", "E: - PLEXTOR DVDR   PX-716A")
    { Model = DriveModel.TryCreate("PLEXTOR", "DVDR   PX-716A", "1.11") };

    private async Task<ReadOffset?> RipAndCaptureReadOffsetAsync()
    {
        ReadOffset? passed = default;
        var called = false;
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>(), Arg.Any<Disc?>(),
            Arg.Do<ReadOffset?>(o => { passed = o; called = true; })).Returns(EmptyReport);
        _session.SelectedDrive = PlextorDrive;
        await _session.LoadDiscCommand.ExecuteAsync(null);

        await _session.StartRipCommand.ExecuteAsync(null);

        called.Should().BeTrue();
        return passed;
    }

    [Fact]
    public async Task TheReadOffsetSetForTheDriveModelIsPassedToTheRip()
    {
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Success([PlextorDrive]));
        await _settings.DetectDrivesCommand.ExecuteAsync(null);
        _settings.ReadOffsetInput = 30;

        var passed = await RipAndCaptureReadOffsetAsync();

        passed.Should().Be(ReadOffset.Create(30).Value);
    }

    [Fact]
    public async Task AnOffsetThatIsNotSetIsPassedAsNullNotZero()
    {
        var passed = await RipAndCaptureReadOffsetAsync();

        passed.Should().BeNull();
    }

    [Fact]
    public async Task RipReportShowsAccurateRipStatusPerTrack()
    {
        _drive.ReadTocAsync(Arg.Any<CancellationToken>())
            .Returns(Disc.Create([Track.Create(1, 0, 26).Value, Track.Create(2, 26, 52).Value]));
        await _session.LoadDiscCommand.ExecuteAsync(null);
        SetUpRipResult(new RipDiscReport([
            new TrackVerificationReport { TrackNumber = 1, Verdict = AccurateRipVerdict.Match, Confidence = 12,
                MatchedVersion = AccurateRipChecksumVersion.V2, Computed = new AccurateRipTrackChecksum(1, 2) },
            new TrackVerificationReport { TrackNumber = 2, Verdict = AccurateRipVerdict.NotVerified,
                Reason = AccurateRipNotVerifiedReason.OffsetNotSet, Computed = new AccurateRipTrackChecksum(3, 4) }]));

        await _session.StartRipCommand.ExecuteAsync(null);

        _session.Tracks[0].AccurateRipStatus.Should().Be(UiText.Get("AccurateRipMatch", 12, "v2"));
        _session.Tracks[0].AccurateRipStatus.Should().Be("AccurateRip 一致（信頼度 12, v2）");
        _session.Tracks[1].AccurateRipStatus.Should().Be("未照合（オフセット未設定）");
        _session.Tracks.Should().OnlyContain(t => !t.HasAccurateRipWarning && t.HasNeutralAccurateRipStatus);
        _session.HasVerificationWarning.Should().BeFalse();
        _session.HasError.Should().BeFalse();
        _session.StatusMessage.Should().StartWith(UiText.Get("RipCompletedVerified", 2, 1, 1, "").TrimEnd());
    }

    [Fact]
    public async Task RipMismatchIsShownAsWarning_WhileTheRipStillCompletes()
    {
        await _session.LoadDiscCommand.ExecuteAsync(null);
        SetUpRipResult(new RipDiscReport([
            new TrackVerificationReport { TrackNumber = 1, Verdict = AccurateRipVerdict.Mismatch, Confidence = 9,
                Computed = new AccurateRipTrackChecksum(1, 2) }]));

        await _session.StartRipCommand.ExecuteAsync(null);

        var track = _session.Tracks.Single();
        track.AccurateRipStatus.Should().Be("AccurateRip 不一致（登録件数 9）");
        track.HasAccurateRipWarning.Should().BeTrue();
        track.HasNeutralAccurateRipStatus.Should().BeFalse();
        track.IsCompleted.Should().BeTrue();
        _session.HasVerificationWarning.Should().BeTrue();
        _session.HasError.Should().BeFalse();
        _session.StatusMessage.Should().Contain("1 曲が AccurateRip と一致しませんでした（ファイルは保存済み）");
    }

    [Theory]
    [InlineData(AccurateRipNotVerifiedReason.LookupDisabled, "未照合（照合無効）")]
    [InlineData(AccurateRipNotVerifiedReason.NotInDatabase, "未照合（データベース未登録）")]
    [InlineData(AccurateRipNotVerifiedReason.LookupFailed, "未照合（取得失敗）")]
    [InlineData(AccurateRipNotVerifiedReason.UnsupportedDisc, "未照合（未対応のディスク）")]
    [InlineData(AccurateRipNotVerifiedReason.NoDiscInfo, "未照合（ディスク情報なし）")]
    public void NotVerifiedReasonsHaveTheirOwnText(AccurateRipNotVerifiedReason reason, string expected)
    {
        var track = new TrackViewModel(Track.Create(1, 0, 26).Value);

        track.SetVerification(new TrackVerificationReport
            { TrackNumber = 1, Verdict = AccurateRipVerdict.NotVerified, Reason = reason });

        track.AccurateRipStatus.Should().Be(expected);
        track.Reset();
        track.HasAccurateRipStatus.Should().BeFalse();
    }
}
