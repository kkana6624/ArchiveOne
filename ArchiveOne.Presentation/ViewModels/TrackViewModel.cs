using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;
using System.Collections.ObjectModel;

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
    public partial ObservableCollection<EncoderStatusViewModel> EncoderStatuses { get; set; } = new();

    [ObservableProperty]
    public partial TrackMetadata? Metadata { get; set; }

    /// <summary>
    /// Initializes a new instance of the TrackViewModel class without metadata.
    /// </summary>
    /// <param name="track">The track entity.</param>
    public TrackViewModel(Track track)
    {
        _track = track;
        IsSelected = true; // Default: all tracks selected
        EncoderStatuses = new ObservableCollection<EncoderStatusViewModel>();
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
        EncoderStatuses.Clear();
        
        // Always add Ripping status first
        EncoderStatuses.Add(new EncoderStatusViewModel { EncoderName = "Ripping", Status = "[ ] Pending" });
        
        // Add enabled encoders
        foreach (var encoderName in enabledEncoders)
        {
            EncoderStatuses.Add(new EncoderStatusViewModel 
            { 
                EncoderName = encoderName, 
                Status = "[ ] Pending" 
            });
        }
    }

    /// <summary>
    /// Updates the ripping progress.
    /// </summary>
    /// <param name="percent">Progress percentage (0-100).</param>
    public void UpdateRippingProgress(double percent) => UpdateStage("Ripping", percent);

    public void UpdateEncoderProgress(string encoderName, double percent) => UpdateStage(encoderName, percent);

    private void UpdateStage(string name, double percent)
    {
        if (IsCompleted) return;
        var stage = EncoderStatuses.FirstOrDefault(e => e.EncoderName == name);
        if (stage is null) return;
        stage.Percent = Math.Max(stage.Percent, Math.Clamp(percent, 0, 100));
        stage.Status = $"{stage.Percent:F0}%";
        Progress = EncoderStatuses.Average(e => e.Percent);
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackProgress", Progress);
    }

    public void MarkCompleted()
    {
        IsCompleted = true;
        foreach (var stage in EncoderStatuses) { stage.Percent = 100; stage.Status = "100%"; }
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
        
        // Mark all pending statuses as failed
        foreach (var encoderStatus in EncoderStatuses.Where(e => !e.Status.StartsWith("[OK]")))
        {
            encoderStatus.Status = "[!!] Failed";
        }
    }

    /// <summary>
    /// Sets the status to cancelled.
    /// </summary>
    public void SetCancelled()
    {
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackCancelled");
        
        // Mark all non-completed statuses as cancelled
        foreach (var encoderStatus in EncoderStatuses.Where(e => !e.Status.StartsWith("[OK]")))
        {
            encoderStatus.Status = ArchiveOne.Presentation.Services.UiText.Get("TrackCancelled");
        }
    }

    /// <summary>
    /// Resets the track state.
    /// </summary>
    public void Reset()
    {
        IsCompleted = false;
        Progress = 0;
        Status = ArchiveOne.Presentation.Services.UiText.Get("TrackReady");
        EncoderStatuses.Clear();
    }
}

/// <summary>
/// View model for an individual encoder's status.
/// </summary>
public partial class EncoderStatusViewModel : ObservableObject
{
    [ObservableProperty] public partial double Percent { get; set; }
    [ObservableProperty]
    public partial string EncoderName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Status { get; set; } = "[ ] Pending";
}
