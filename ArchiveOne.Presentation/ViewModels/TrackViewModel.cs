using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// View model for a single track.
/// </summary>
public partial class TrackViewModel : ObservableObject
{
    private readonly Track _track;
    public bool IsCompleted { get; private set; }
    public string SelectionAutomationId => $"SelectTrack{TrackNumber}";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = ArchiveOne.Presentation.Services.UiText.Get("TrackReady");

    [ObservableProperty]
    public partial TrackMetadata? Metadata { get; set; }

    /// <summary>
    /// Gets the AccurateRip result text of the last rip, or empty before any result.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccurateRipStatus))]
    [NotifyPropertyChangedFor(nameof(HasNeutralAccurateRipStatus))]
    public partial string AccurateRipStatus { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the AccurateRip verdict of the last rip, or null before any result.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccurateRipWarning))]
    [NotifyPropertyChangedFor(nameof(HasNeutralAccurateRipStatus))]
    public partial AccurateRipVerdict? AccurateRipVerdict { get; private set; }

    public string AccurateRipAutomationId => $"AccurateRipStatus{TrackNumber}";

    public bool HasAccurateRipStatus => AccurateRipStatus.Length > 0;

    /// <summary>
    /// Gets whether the track did not match AccurateRip; the file was saved anyway (ADR 003 decision 4).
    /// </summary>
    public bool HasAccurateRipWarning => AccurateRipVerdict == ArchiveOne.Application.DTOs.AccurateRipVerdict.Mismatch;

    /// <summary>Gets whether a result other than a mismatch is shown.</summary>
    public bool HasNeutralAccurateRipStatus => HasAccurateRipStatus && !HasAccurateRipWarning;

    /// <summary>
    /// Percent complete of each stage (ripping and every enabled encoder); Progress is their average.
    /// </summary>
    private readonly Dictionary<string, double> _stagePercents = [];

    private const string RippingStage = "Ripping";

    /// <summary>
    /// Initializes a new instance of the TrackViewModel class without metadata.
    /// </summary>
    /// <param name="track">The track entity.</param>
    public TrackViewModel(Track track)
    {
        _track = track;
        IsSelected = true; // Default: all tracks selected
    }

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int TrackNumber => _track.Number;

    /// <summary>
    /// Gets the display title (metadata-aware).
    /// </summary>
    public string DisplayTitle => Metadata?.Title ?? ArchiveOne.Presentation.Services.UiText.Get("TrackTitle", _track.Number);

    /// <summary>
    /// Gets the display artist (metadata-aware).
    /// </summary>
    public string DisplayArtist => Metadata?.Artist ?? ArchiveOne.Presentation.Services.UiText.Get("UnknownArtist");

    /// <summary>
    /// Gets the track duration.
    /// </summary>
    public TimeSpan Duration => _track.Duration;

    /// <summary>
    /// Gets the formatted duration string.
    /// </summary>
    public string DurationString => _track.Duration.ToString(@"mm\:ss");

    /// <summary>
    /// Gets whether this is an audio track.
    /// </summary>
    public bool IsAudioTrack => _track.IsAudioTrack;

    /// <summary>
    /// Gets the underlying track entity.
    /// </summary>
    public Track Track => _track;

    partial void OnMetadataChanged(TrackMetadata? value)
    {
        // Notify display properties that metadata has changed
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(DisplayArtist));
    }

    /// <summary>
    /// Initializes encoder status tracking for enabled encoders.
    /// </summary>
    /// <param name="enabledEncoders">List of enabled encoder names.</param>
    public void InitializeEncoderStatuses(IEnumerable<string> enabledEncoders)
    {
        _stagePercents.Clear();
        _stagePercents[RippingStage] = 0;
        foreach (var encoderName in enabledEncoders)
        {
            _stagePercents[encoderName] = 0;
        }
    }

    /// <summary>
    /// Updates the ripping progress.
    /// </summary>
    /// <param name="percent">Progress percentage (0-100).</param>
    public void UpdateRippingProgress(double percent) => UpdateStage(RippingStage, percent);

    public void UpdateEncoderProgress(string encoderName, double percent) => UpdateStage(encoderName, percent);

    private void UpdateStage(string name, double percent)
    {
        if (IsCompleted) return;
        if (!_stagePercents.TryGetValue(name, out var current)) return;
        _stagePercents[name] = Math.Max(current, Math.Clamp(percent, 0, 100));
        Progress = _stagePercents.Values.Average();
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackProgress", Progress);
    }

    public void MarkCompleted()
    {
        IsCompleted = true;
        Progress = 100;
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackCompleted");
    }

    /// <summary>
    /// Sets the status to error.
    /// </summary>
    /// <param name="errorMessage">The error message.</param>
    public void SetError(string errorMessage)
    {
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackFailed", errorMessage);
        Progress = 0;
    }

    /// <summary>
    /// Sets the status to cancelled.
    /// </summary>
    public void SetCancelled()
    {
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackCancelled");
    }

    /// <summary>
    /// Shows the AccurateRip result of the track.
    /// </summary>
    public void SetVerification(TrackVerificationReport report)
    {
        AccurateRipVerdict = report.Verdict;
        AccurateRipStatus = report.Verdict switch
        {
            ArchiveOne.Application.DTOs.AccurateRipVerdict.Match => UiText.Get("AccurateRipMatch", report.Confidence,
                report.MatchedVersion == AccurateRipChecksumVersion.V1 ? "v1" : "v2"),
            ArchiveOne.Application.DTOs.AccurateRipVerdict.Mismatch => UiText.Get("AccurateRipMismatch", report.Confidence),
            _ => UiText.Get("AccurateRipNotVerified" + (report.Reason ?? AccurateRipNotVerifiedReason.NoDiscInfo))
        };
    }

    /// <summary>
    /// Resets the track state.
    /// </summary>
    public void Reset()
    {
        IsCompleted = false;
        Progress = 0;
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackReady");
        AccurateRipStatus = string.Empty;
        AccurateRipVerdict = null;
        _stagePercents.Clear();
    }
}
