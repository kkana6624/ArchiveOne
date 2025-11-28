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
    /// Gets the duration of the track.
    /// </summary>
    public TimeSpan Duration => FramesToTimeSpan(EndFrame - StartFrame);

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
