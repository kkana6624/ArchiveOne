using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;
using ArchiveOne.Presentation.Services;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>The current disc, selection and running operation, shared across pages.</summary>
public partial class CdRipperViewModel : ObservableObject, IDisposable
{
    private readonly IDriveDetectionService _drives;
    private readonly ICdDriveFactory _driveFactory;
    private readonly IMetadataService _metadata;
    private readonly IRipDiscUseCase _rip;
    private readonly ILogger<CdRipperViewModel> _logger;
    private CancellationTokenSource? _operation;
    private bool _disposed;

    public SettingsViewModel Settings { get; }
    public ObservableCollection<CdDriveInfo> AvailableDrives { get; } = [];
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    public ObservableCollection<ReleaseViewModel> ReleaseCandidates { get; } = [];
    public event EventHandler? MetadataChanged;

    [ObservableProperty] public partial string StatusMessage { get; set; } = UiText.Get("Ready");
    [ObservableProperty] public partial bool HasError { get; set; }
    /// <summary>Whether the last rip had AccurateRip mismatches (files saved anyway, ADR 003 decision 4).</summary>
    [ObservableProperty] public partial bool HasVerificationWarning { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool IsRipping { get; set; }
    [ObservableProperty] public partial CdDriveInfo? SelectedDrive { get; set; }
    [ObservableProperty] public partial Disc? LoadedDisc { get; set; }
    [ObservableProperty] public partial double OverallProgress { get; set; }
    [ObservableProperty] public partial bool HasPendingMetadataEdits { get; set; }
    [ObservableProperty] public partial string DiscId { get; set; } = string.Empty;
    [ObservableProperty] public partial ReleaseViewModel? SelectedRelease { get; set; }

    public bool IsPreparing => IsLoading && !IsRipping;
    public bool CanEdit => !IsLoading && !IsRipping;
    public bool CanChangeDisc => CanEdit && !HasPendingMetadataEdits;
    public bool CanCancel => IsLoading || IsRipping;
    public bool CanLoadDisc => CanChangeDisc && SelectedDrive is not null;
    public bool CanSearchMetadata => CanChangeDisc && LoadedDisc is not null;
    public bool CanStartRip => CanLoadDisc && LoadedDisc is not null && SelectedTrackCount > 0
        && Settings.EncoderConfigs.Any(e => e.IsEnabled) && !string.IsNullOrWhiteSpace(Settings.OutputDirectory);
    public bool HasDisc => Tracks.Count > 0;
    public int SelectedTrackCount => Tracks.Count(t => t.IsSelected && t.IsAudioTrack);
    public string SelectionSummary => UiText.Get("SelectionSummary", Tracks.Count, SelectedTrackCount);
    public string AlbumDisplayText => Tracks.FirstOrDefault()?.Metadata is { } m
        ? $"{m.Album} / {m.AlbumArtist ?? m.Artist}" : UiText.Get("NoAlbum");
    public string FormatSummary => string.Join(" / ", Settings.EncoderConfigs.Where(e => e.IsEnabled).Select(e => e.EncoderName));

    public CdRipperViewModel(IDriveDetectionService drives, ICdDriveFactory driveFactory,
        IMetadataService metadata, IRipDiscUseCase rip, SettingsViewModel settings, ILogger<CdRipperViewModel> logger)
    {
        _drives = drives; _driveFactory = driveFactory; _metadata = metadata;
        _rip = rip; Settings = settings; _logger = logger;
        Settings.PropertyChanged += SettingsChanged;
        foreach (var encoder in Settings.EncoderConfigs) encoder.PropertyChanged += SettingsChanged;
    }

    [RelayCommand(CanExecute = nameof(CanChangeDisc))]
    private async Task LoadDrivesAsync()
    {
        BeginOperation();
        try
        {
            StatusMessage = UiText.Get("FindingDrives");
            ClearDisc(); SelectedDrive = null; AvailableDrives.Clear();
            var result = await _drives.GetAvailableDrivesAsync(_operation!.Token);
            if (result.IsFailure) { Fail(result.Error!.Value.Message); return; }
            foreach (var drive in result.Value) AvailableDrives.Add(drive);
            SelectedDrive = AvailableDrives.FirstOrDefault();
            StatusMessage = UiText.Get(AvailableDrives.Count == 0 ? "NoDrives" : "DrivesFound", AvailableDrives.Count);
        }
        catch (OperationCanceledException) { StatusMessage = UiText.Get("Cancelled"); }
        catch (Exception ex) { Fail(ex.Message); }
        finally { EndOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanLoadDisc))]
    private async Task LoadDiscAsync()
    {
        var driveInfo = SelectedDrive;
        if (driveInfo is null) return;
        BeginOperation(); ClearDisc();
        try
        {
            StatusMessage = UiText.Get("ReadingDisc");
            using var drive = _driveFactory.Create(driveInfo);
            if (!await drive.IsDiscPresentAsync(_operation!.Token))
            { StatusMessage = UiText.Get("NoDisc"); return; }
            var result = await drive.ReadTocAsync(_operation.Token);
            if (result.IsFailure) { Fail(result.Error!.Value.Message); return; }
            LoadedDisc = result.Value;
            foreach (var track in result.Value.Tracks.Where(t => t.IsAudioTrack))
            {
                var vm = new TrackViewModel(track);
                vm.PropertyChanged += TrackChanged;
                Tracks.Add(vm);
            }
            DiscId = _metadata.CalculateDiscId(result.Value);
            NotifyTracks();
            await SearchMetadataCoreAsync(_operation.Token);
        }
        catch (OperationCanceledException) { ClearDisc(); StatusMessage = UiText.Get("Cancelled"); }
        catch (Exception ex) { ClearDisc(); Fail(ex.Message); }
        finally { EndOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanSearchMetadata))]
    private async Task RefreshMetadataAsync()
    {
        BeginOperation();
        try { await SearchMetadataCoreAsync(_operation!.Token); }
        catch (OperationCanceledException) { StatusMessage = UiText.Get("Cancelled"); }
        catch (Exception ex) { Fail(ex.Message); }
        finally { EndOperation(); }
    }

    private async Task SearchMetadataCoreAsync(CancellationToken token)
    {
        StatusMessage = UiText.Get("SearchingMetadata");
        var result = await _metadata.SearchByDiscIdAsync(DiscId, token);
        token.ThrowIfCancellationRequested();
        // Keep loaded tracks and user edits on a failed refresh.
        if (result.IsFailure) { Fail(UiText.Get("MetadataUnavailable", result.Error!.Value.Message)); return; }
        ReleaseCandidates.Clear();
        foreach (var release in result.Value) ReleaseCandidates.Add(new ReleaseViewModel(release));
        SelectedRelease = ReleaseCandidates.FirstOrDefault();
        StatusMessage = UiText.Get(ReleaseCandidates.Count == 0 ? "NoMetadata" : "MetadataFound", ReleaseCandidates.Count);
    }

    partial void OnSelectedReleaseChanged(ReleaseViewModel? value)
    {
        if (value is null || LoadedDisc is null || IsRipping) return;
        var existingIds = Tracks.Where(t => t.Metadata is not null)
            .ToDictionary(t => t.TrackNumber, t => t.Metadata!.ArchiveOneId);
        var metadata = _metadata.CreateTrackMetadata(value.Release, Tracks.Select(t => t.Track).ToArray(), existingIds,
            firstTrackNumber: LoadedDisc.Value.Tracks[0].Number);
        for (var i = 0; i < Math.Min(metadata.Count, Tracks.Count); i++)
            Tracks[i].Metadata = metadata[i];
        NotifyTracks();
    }

    [RelayCommand(CanExecute = nameof(CanStartRip))]
    private async Task StartRipAsync()
    {
        if (!CanStartRip || SelectedDrive is null) return;
        if (!Path.IsPathFullyQualified(Settings.OutputDirectory)) { Fail(UiText.Get("OutputPathError")); return; }
        var tracks = Tracks.Where(t => t.IsSelected && t.IsAudioTrack).ToArray();
        var encoders = Settings.EncoderConfigs.Where(e => e.IsEnabled).ToArray();
        // A fresh session directory keeps different discs and repeated attempts distinct.
        var output = Path.Combine(Settings.OutputDirectory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        BeginOperation(); IsRipping = true; OverallProgress = 0;
        StatusMessage = UiText.Get("RippingTracks", tracks.Length);
        foreach (var track in tracks) { track.Reset(); track.InitializeEncoderStatuses(encoders.Select(e => e.EncoderName)); }
        try
        {
            var progress = new Progress<(int TrackNumber, PipelineProgress Progress)>(update =>
            {
                if (!IsRipping) return;
                var track = tracks.FirstOrDefault(t => t.TrackNumber == update.TrackNumber);
                if (track is null) return;
                var p = update.Progress;
                track.UpdateRippingProgress(p.RippingProgress.PercentComplete);
                foreach (var e in p.EncodingProgress) track.UpdateEncoderProgress(e.EncoderName, e.PercentComplete);
                if (p.CurrentStage == PipelineStage.Completed) track.MarkCompleted();
                OverallProgress = tracks.Average(t => t.Progress);
            });
            var settings = encoders.Select(c => new EncoderSettings(c.EncoderName, c.FileExtension, c.Mp3Bitrate,
                c.FlacCompressionLevel, c.FlacVerifyEncoding, c.Mp3Mode, c.Mp3VbrQuality)).ToArray();
            var metadata = tracks.Where(t => t.Metadata is not null).ToDictionary(t => t.TrackNumber, t => t.Metadata!);
            // Null (not set) is read as 0 by the use case but kept distinct from 0 (ADR 003 section 2.3).
            ReadOffset? readOffset = Settings.GetReadOffset(SelectedDrive) is { } samples ? ReadOffset.Create(samples).Value : null;
            var result = await _rip.ExecuteAsync(SelectedDrive, tracks.Select(t => t.Track), settings, output,
                progress, _operation!.Token, metadata, LoadedDisc, readOffset);
            if (result.IsSuccess)
            {
                foreach (var track in tracks) track.MarkCompleted();
                OverallProgress = 100;
                var report = result.Value;
                foreach (var item in report.Tracks)
                    tracks.FirstOrDefault(t => t.TrackNumber == item.TrackNumber)?.SetVerification(item);
                // A mismatch is a warning only: the files are saved (ADR 003 decision 4).
                HasVerificationWarning = report.MismatchCount > 0;
                StatusMessage = report.Tracks.Count == 0
                    ? UiText.Get("RipCompleted", tracks.Length, output)
                    : HasVerificationWarning
                        ? UiText.Get("RipCompletedWithMismatch", tracks.Length, report.MismatchCount, report.MatchCount, report.NotVerifiedCount, output)
                        : UiText.Get("RipCompletedVerified", tracks.Length, report.MatchCount, report.NotVerifiedCount, output);
            }
            else
            {
                var cancelled = result.Error!.Value.Code == ErrorCodes.OperationCancelled;
                foreach (var track in tracks.Where(t => !t.IsCompleted))
                    if (cancelled) track.SetCancelled(); else track.SetError(result.Error.Value.Message);
                if (cancelled) StatusMessage = UiText.Get("Cancelled"); else Fail(result.Error.Value.Message);
            }
        }
        catch (OperationCanceledException)
        {
            foreach (var track in tracks.Where(t => !t.IsCompleted)) track.SetCancelled();
            StatusMessage = UiText.Get("Cancelled");
        }
        catch (Exception ex)
        {
            foreach (var track in tracks.Where(t => !t.IsCompleted)) track.SetError(ex.Message);
            Fail(ex.Message);
        }
        finally { IsRipping = false; EndOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void CancelRip() { _operation?.Cancel(); StatusMessage = UiText.Get("Cancelling"); }
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void SelectAllTracks() { foreach (var track in Tracks) track.IsSelected = true; }
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void DeselectAllTracks() { foreach (var track in Tracks) track.IsSelected = false; }

    public void ApplyEdits(IReadOnlyList<TrackMetadata> metadata)
    {
        if (!CanEdit || LoadedDisc is null) return;
        foreach (var item in metadata)
        {
            var track = Tracks.FirstOrDefault(t => t.TrackNumber == item.TrackNumber);
            if (track is not null) track.Metadata = item;
        }
        NotifyTracks(); StatusMessage = UiText.Get("MetadataApplied");
    }

    private void BeginOperation()
    { _operation = new CancellationTokenSource(); HasError = false; HasVerificationWarning = false; IsLoading = true; }
    private void EndOperation()
    { _operation?.Dispose(); _operation = null; IsLoading = false; }
    private void Fail(string message)
    { HasError = true; StatusMessage = message; _logger.LogWarning("Session operation: {Message}", message); }
    private void ClearDisc()
    {
        foreach (var track in Tracks) track.PropertyChanged -= TrackChanged;
        LoadedDisc = null; Tracks.Clear(); ReleaseCandidates.Clear(); SelectedRelease = null;
        DiscId = string.Empty; OverallProgress = 0; HasVerificationWarning = false; NotifyTracks();
    }
    private void NotifyTracks()
    {
        OnPropertyChanged(nameof(HasDisc)); OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(AlbumDisplayText)); OnPropertyChanged(nameof(SelectedTrackCount));
        RefreshCommands(); MetadataChanged?.Invoke(this, EventArgs.Empty);
    }
    private void TrackChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(TrackViewModel.IsSelected)) { OnPropertyChanged(nameof(SelectionSummary)); RefreshCommands(); } }
    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    { OnPropertyChanged(nameof(FormatSummary)); RefreshCommands(); }
    partial void OnSelectedDriveChanged(CdDriveInfo? value) { ClearDisc(); RefreshCommands(); }
    partial void OnHasPendingMetadataEditsChanged(bool value) => RefreshCommands();
    partial void OnIsLoadingChanged(bool value) => RefreshCommands();
    partial void OnIsRippingChanged(bool value) => RefreshCommands();
    private void RefreshCommands()
    {
        Settings.IsLocked = !CanEdit;
        OnPropertyChanged(nameof(IsPreparing));
        OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(CanChangeDisc)); OnPropertyChanged(nameof(CanLoadDisc));
        OnPropertyChanged(nameof(CanSearchMetadata)); OnPropertyChanged(nameof(CanStartRip));
        LoadDrivesCommand.NotifyCanExecuteChanged(); LoadDiscCommand.NotifyCanExecuteChanged();
        RefreshMetadataCommand.NotifyCanExecuteChanged(); StartRipCommand.NotifyCanExecuteChanged();
        CancelRipCommand.NotifyCanExecuteChanged(); SelectAllTracksCommand.NotifyCanExecuteChanged(); DeselectAllTracksCommand.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _operation?.Cancel();
        Settings.PropertyChanged -= SettingsChanged;
        foreach (var encoder in Settings.EncoderConfigs) encoder.PropertyChanged -= SettingsChanged;
        foreach (var track in Tracks) track.PropertyChanged -= TrackChanged;
    }
}
