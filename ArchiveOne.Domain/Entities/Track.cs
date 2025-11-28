namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a single track on a CD.
/// </summary>
public readonly record struct Track(
    int Number,
    int StartFrame,
    int EndFrame,
    TrackType Type = TrackType.Audio)
{
    private const double FramesPerSecond = 75.0; // CD Red Book standard

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int Number { get; init; } = Number;

    /// <summary>
    /// Gets the starting frame position of the track.
    /// </summary>
    public int StartFrame { get; init; } = StartFrame;

    /// <summary>
    /// Gets the ending frame position of the track.
    /// </summary>
    public int EndFrame { get; init; } = EndFrame;

    /// <summary>
    /// Gets the track type (Audio or Data).
    /// </summary>
    public TrackType Type { get; init; } = Type;

    /// <summary>
    /// Gets the duration of the track.
    /// </summary>
    public TimeSpan Duration => FramesToTimeSpan(EndFrame - StartFrame);

    /// <summary>
    /// Gets a value indicating whether this track is an audio track.
    /// </summary>
    public bool IsAudioTrack => Type == TrackType.Audio;

    /// <summary>
    /// Gets a value indicating whether this track is a data track.
    /// </summary>
    public bool IsDataTrack => Type == TrackType.Data;

    /// <summary>
    /// Converts frame count to TimeSpan using CD Red Book standard (75 frames per second).
    /// </summary>
    /// <param name="frames">The number of frames.</param>
    /// <returns>The equivalent TimeSpan.</returns>
    private static TimeSpan FramesToTimeSpan(int frames)
    {
        return TimeSpan.FromSeconds(frames / FramesPerSecond);
    }
}
