using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;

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

    /// <summary>
    /// Initializes a new instance of the TrackViewModel class.
    /// </summary>
    /// <param name="track">The track entity.</param>
    public TrackViewModel(Track track)
    {
        _track = track;
        _isSelected = true; // Default: all tracks selected
    }

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int TrackNumber => _track.Number;

    /// <summary>
    /// Gets the track title (default format for now).
    /// </summary>
    public string Title => $"Track {_track.Number:D2}";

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

    /// <summary>
    /// Updates the ripping progress.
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
        Status = $"Error: {errorMessage}";
        Progress = 0;
    }

    /// <summary>
    /// Resets the track state.
    /// </summary>
    public void Reset()
    {
        Progress = 0;
        Status = "Ready";
    }
}
