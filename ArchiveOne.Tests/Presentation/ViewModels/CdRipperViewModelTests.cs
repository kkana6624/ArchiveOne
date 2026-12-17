using ArchiveOne.Application.DTOs;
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
    private readonly IRipDiscUseCase _rip = Substitute.For<IRipDiscUseCase>();
    private readonly IPreferencesStore _store = Substitute.For<IPreferencesStore>();
    private readonly SettingsViewModel _settings;
    private readonly CdRipperViewModel _session;
    private readonly MetadataViewModel _editor;

    public CdRipperViewModelTests()
    {
        _settings = new SettingsViewModel(_store) { OutputDirectory = Path.GetTempPath() };
        var drives = Substitute.For<IDriveDetectionService>();
        var factory = Substitute.For<ICdDriveFactory>();
        factory.Create(Arg.Any<CdDriveInfo>()).Returns(_drive);
        var metadata = Substitute.For<IMetadataService>();
        metadata.CalculateDiscId(Arg.Any<Disc>()).Returns("test-disc-id");
        metadata.SearchByDiscIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<Release>>.Success(Array.Empty<Release>()));
        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(true);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Disc.Create([Track.Create(1, 0, 26).Value]));
        _session = new CdRipperViewModel(drives, factory, metadata, _rip, _settings, NullLogger<CdRipperViewModel>.Instance);
        _session.SelectedDrive = new CdDriveInfo("D:", "Test");
        _editor = new MetadataViewModel(_session);
    }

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
        _rip.ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Any<string>(), Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>()).Returns(Result.Success());
        await _session.StartRipCommand.ExecuteAsync(null);
        await _rip.Received(1).ExecuteAsync(Arg.Any<CdDriveInfo>(), Arg.Any<IEnumerable<Track>>(), Arg.Any<IEnumerable<EncoderSettings>>(),
            Arg.Is<string>(p => p.StartsWith(_settings.OutputDirectory) && p != _settings.OutputDirectory),
            Arg.Any<IProgress<(int, PipelineProgress)>>(), Arg.Any<CancellationToken>(),
            Arg.Is<IReadOnlyDictionary<int, TrackMetadata>>(m => m[1].Title == "Edited title" && m[1].ArchiveOneId == edit.ArchiveOneId));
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
            Arg.Any<IReadOnlyDictionary<int, TrackMetadata>>()).Returns(async call =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return Result.Success();
            });
        var running = _session.StartRipCommand.ExecuteAsync(null);
        await started.Task;
        _settings.CanEdit.Should().BeFalse();
        _session.LoadDrivesCommand.CanExecute(null).Should().BeFalse();
        _session.CancelRipCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(2));
        _settings.CanEdit.Should().BeTrue();
        _session.IsRipping.Should().BeFalse();
    }

    [Fact]
    public async Task SavedPreferencesRestoreTheThemePathAndEncoderSettings()
    {
        _settings.ThemeIndex = 2;
        var flac = _settings.EncoderConfigs.Single(e => e.EncoderName == "FLAC");
        flac.FlacCompressionLevel = 8;
        await _settings.SaveCommand.ExecuteAsync(null);
        var saved = (AppPreferences)_store.ReceivedCalls().Single(c => c.GetMethodInfo().Name == "SaveAsync").GetArguments()[0]!;
        var store = Substitute.For<IPreferencesStore>(); store.LoadAsync().Returns(saved);
        var restored = new SettingsViewModel(store);
        await restored.InitializeAsync();
        restored.OutputDirectory.Should().Be(_settings.OutputDirectory);
        restored.ThemeIndex.Should().Be(2);
        restored.EncoderConfigs.Single(e => e.EncoderName == "FLAC").FlacCompressionLevel.Should().Be(8);
    }

    [Fact]
    public void CompletedTrackIgnoresLateProgressAndCanBeResetForANewAttempt()
    {
        var track = new TrackViewModel(Track.Create(1, 0, 26).Value);
        track.InitializeEncoderStatuses(["WAV"]);
        track.MarkCompleted();
        var completedStatus = track.Status;
        track.UpdateRippingProgress(50);
        track.UpdateEncoderProgress("WAV", 20);
        track.Status.Should().Be(completedStatus);
        track.Progress.Should().Be(100);
        track.Reset();
        track.IsCompleted.Should().BeFalse();
        track.Progress.Should().Be(0);
    }

    public void Dispose() { _editor.Dispose(); _session.Dispose(); }
}
