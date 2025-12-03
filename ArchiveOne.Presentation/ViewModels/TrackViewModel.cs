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

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string _status = "Ready";

    [ObservableProperty]
    private ObservableCollection<EncoderStatusViewModel> _encoderStatuses = new();

    [ObservableProperty]
    private TrackMetadata? _metadata;

    /// <summary>
    /// Initializes a new instance of the TrackViewModel class without metadata.
    /// </summary>
    /// <param name="track">The track entity.</param>
    public TrackViewModel(Track track)
    {
        _track = track;
        _isSelected = true; // Default: all tracks selected
        EncoderStatuses = new ObservableCollection<EncoderStatusViewModel>();
    }

    /// <summary>
    /// Initializes a new instance of the TrackViewModel class with metadata.
    /// </summary>
    /// <param name="track">The track entity.</param>
    /// <param name="metadata">The track metadata.</param>
    public TrackViewModel(Track track, TrackMetadata metadata)
        : this(track)
    {
        Metadata = metadata;
    }

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int TrackNumber => _track.Number;

    /// <summary>
    /// Gets the track title (uses metadata if available, otherwise defaults to "Track XX").
    /// </summary>
    public string Title => DisplayTitle;

    /// <summary>
    /// Gets or sets the display title.
    /// Uses lazy initialization to create metadata only when written to.
    /// </summary>
    public string DisplayTitle
    {
        get => Metadata?.Title ?? $"Track {_track.Number:D2}";
        set
        {
            if (DisplayTitle == value) return; // No change

            if (Metadata == null)
            {
                // Lazy Init: Create NEW instance
                Metadata = new TrackMetadata
                {
                    Title = value,
                    Artist = "Unknown Artist",
                    Album = "Unknown Album",
                    TrackNumber = this.TrackNumber,
                    ArchiveOneId = Guid.NewGuid(),
                    Duration = this.Duration
                };
            }
            else
            {
                // Immutability Update: Create COPY with modification
                Metadata = Metadata with { Title = value };
            }
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the display artist.
    /// Uses lazy initialization to create metadata only when written to.
    /// </summary>
    public string DisplayArtist
    {
        get => Metadata?.Artist ?? "Unknown Artist";
        set
        {
            if (DisplayArtist == value) return;

            if (Metadata == null)
            {
                // Lazy Init: Create NEW instance
                Metadata = new TrackMetadata
                {
                    Title = $"Track {TrackNumber:D2}",
                    Artist = value,
                    Album = "Unknown Album",
                    TrackNumber = this.TrackNumber,
                    ArchiveOneId = Guid.NewGuid(),
                    Duration = this.Duration
                };
            }
            else
            {
                // Immutability Update: Create COPY with modification
                Metadata = Metadata with { Artist = value };
            }
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the display album (metadata-aware).
    /// Uses lazy initialization to create metadata only when written to.
    /// </summary>
    public string DisplayAlbum
    {
        get => Metadata?.Album ?? "Unknown Album";
        set
        {
            if (DisplayAlbum == value) return;

            if (Metadata == null)
            {
                // Lazy Init: Create NEW instance
                Metadata = new TrackMetadata
                {
                    Title = $"Track {TrackNumber:D2}",
                    Artist = "Unknown Artist",
                    Album = value,
                    TrackNumber = this.TrackNumber,
                    ArchiveOneId = Guid.NewGuid(),
                    Duration = this.Duration
                };
            }
            else
            {
                // Immutability Update: Create COPY with modification
                Metadata = Metadata with { Album = value };
            }
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets whether this track has metadata.
    /// </summary>
    public bool HasMetadata => Metadata != null;

    /// <summary>
    /// Gets the track duration.
    /// </summary>
    public TimeSpan Duration => _track.Duration;

    /// <summary>
    /// Gets the formatted duration string.
    /// </summary>
    public string DurationString => _track.Duration.ToString(@"mm\:ss");

    /// <summary>
    /// Gets the start frame.
    /// </summary>
    public int StartFrame => _track.StartFrame;

    /// <summary>
    /// Gets the end frame.
    /// </summary>
    public int EndFrame => _track.EndFrame;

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
        OnPropertyChanged(nameof(DisplayAlbum));
        OnPropertyChanged(nameof(HasMetadata));
        OnPropertyChanged(nameof(Title));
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
    public void UpdateRippingProgress(double percent)
    {
        var rippingStatus = EncoderStatuses.FirstOrDefault(e => e.EncoderName == "Ripping");
        if (rippingStatus != null)
        {
            rippingStatus.Status = percent >= 100 ? "[OK] Complete" : $"[>>] {percent:F0}%";
        }
        
        Progress = percent / (EncoderStatuses.Count); // Divide by total stages
    }

    /// <summary>
    /// Updates a specific encoder's progress.
    /// </summary>
    /// <param name="encoderName">The encoder name (e.g., "WAV", "FLAC").</param>
    /// <param name="percent">Progress percentage (0-100).</param>
    public void UpdateEncoderProgress(string encoderName, double percent)
    {
        var encoderStatus = EncoderStatuses.FirstOrDefault(e => e.EncoderName == encoderName);
        if (encoderStatus != null)
        {
            encoderStatus.Status = percent >= 100 ? "[OK] Complete" : $"[>>] {percent:F0}%";
        }
        
        // Update overall progress: average of all encoder progresses
        UpdateOverallProgress();
    }

    /// <summary>
    /// Updates the overall progress based on all encoder statuses.
    /// </summary>
    private void UpdateOverallProgress()
    {
        var completedCount = EncoderStatuses.Count(e => e.Status.StartsWith("[OK]"));
        var totalCount = EncoderStatuses.Count;
        
        Progress = (completedCount / (double)totalCount) * 100;
        
        if (completedCount == totalCount)
        {
            Status = "[OK] Completed";
        }
        else
        {
            Status = $"{completedCount}/{totalCount} stages";
        }
    }

    /// <summary>
    /// Updates the ripping progress (legacy method).
    /// </summary>
    /// <param name="percent">Progress percentage (0-100).</param>
    public void UpdateProgress(double percent)
    {
        Progress = percent;
        
        if (percent >= 100)
        {
            Status = "Completed";
        }
        else if (percent > 0)
        {
            Status = $"Ripping: {percent:F1}%";
        }
    }

    /// <summary>
    /// Sets the status to error.
    /// </summary>
    /// <param name="errorMessage">The error message.</param>
    public void SetError(string errorMessage)
    {
        Status = $"[!!] Error: {errorMessage}";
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
        Status = "[--] Cancelled";
        
        // Mark all non-completed statuses as cancelled
        foreach (var encoderStatus in EncoderStatuses.Where(e => !e.Status.StartsWith("[OK]")))
        {
            encoderStatus.Status = "[--] Cancelled";
        }
    }

    /// <summary>
    /// Resets the track state.
    /// </summary>
    public void Reset()
    {
        Progress = 0;
        Status = "Ready";
        EncoderStatuses.Clear();
    }
}

/// <summary>
/// View model for an individual encoder's status.
/// </summary>
public partial class EncoderStatusViewModel : ObservableObject
{
    [ObservableProperty]
    private string _encoderName = string.Empty;

    [ObservableProperty]
    private string _status = "[ ] Pending";
}
