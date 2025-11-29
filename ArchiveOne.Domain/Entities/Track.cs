using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a single track on a CD.
/// </summary>
public readonly record struct Track
{
    private const double FramesPerSecond = 75.0; // CD Red Book standard

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int Number { get; init; }

    /// <summary>
    /// Gets the starting frame position of the track.
    /// </summary>
    public int StartFrame { get; init; }

    /// <summary>
    /// Gets the ending frame position of the track.
    /// </summary>
    public int EndFrame { get; init; }

    /// <summary>
    /// Gets the track type (Audio or Data).
    /// </summary>
    public TrackType Type { get; init; }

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

    // Internal constructor to be used by the factory method
    private Track(int number, int startFrame, int endFrame, TrackType type)
    {
        Number = number;
        StartFrame = startFrame;
        EndFrame = endFrame;
        Type = type;
    }

    /// <summary>
    /// Creates a new Track instance with validation.
    /// </summary>
    /// <param name="number">The track number.</param>
    /// <param name="startFrame">The starting frame.</param>
    /// <param name="endFrame">The ending frame.</param>
    /// <param name="type">The track type.</param>
    /// <returns>A Result containing the Track or an error.</returns>
    public static Result<Track> Create(int number, int startFrame, int endFrame, TrackType type = TrackType.Audio)
    {
        if (number <= 0)
        {
            return Result<Track>.Failure(new Error("INVALID_TRACK", "Track number must be positive."));
        }

        if (startFrame < 0)
        {
            return Result<Track>.Failure(new Error("INVALID_TRACK", "Start frame must be non-negative."));
        }

        if (endFrame <= startFrame)
        {
            return Result<Track>.Failure(new Error("INVALID_TRACK", "End frame must be greater than start frame."));
        }

        return new Track(number, startFrame, endFrame, type);
    }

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
