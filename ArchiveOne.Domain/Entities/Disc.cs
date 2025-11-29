using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a CD disc with its tracks.
/// </summary>
public readonly record struct Disc
{
    /// <summary>
    /// Gets the list of tracks on the disc.
    /// </summary>
    public IReadOnlyList<Track> Tracks { get; init; }

    /// <summary>
    /// Gets the total duration of all audio tracks.
    /// Data tracks are excluded from the total duration calculation.
    /// </summary>
    public TimeSpan TotalDuration { get; init; }

    /// <summary>
    /// Gets the barcode of the disc (optional).
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Creates a new Disc instance with validation.
    /// </summary>
    /// <param name="tracks">The collection of tracks.</param>
    /// <param name="barcode">The optional barcode.</param>
    /// <returns>A Result containing the Disc or an error.</returns>
    public static Result<Disc> Create(IEnumerable<Track> tracks, string? barcode = null)
    {
        if (tracks is null)
        {
            return Result<Disc>.Failure(
                new Error("INVALID_DISC", "Tracks collection cannot be null")
            );
        }

        var trackList = tracks.ToList();

        if (trackList.Count == 0)
        {
            return Result<Disc>.Failure(
                new Error("INVALID_DISC", "Disc must contain at least one track")
            );
        }

        // Calculate total duration from audio tracks only
        var totalDuration = TimeSpan.Zero;
        foreach (var track in trackList.Where(t => t.IsAudioTrack))
        {
            totalDuration += track.Duration;
        }

        var disc = new Disc
        {
            Tracks = trackList.AsReadOnly(),
            TotalDuration = totalDuration,
            Barcode = barcode
        };

        return Result<Disc>.Success(disc);
    }
}
