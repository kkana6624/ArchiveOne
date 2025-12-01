namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a music recording (track) from MusicBrainz.
/// </summary>
public record Recording
{
    /// <summary>
    /// Gets the MusicBrainz recording ID (UUID).
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the recording title (track name).
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// Gets the artist name (may differ from album artist).
    /// </summary>
    public required string Artist { get; init; }

    /// <summary>
    /// Gets the track position on the release.
    /// </summary>
    public required int Position { get; init; }

    /// <summary>
    /// Gets the track duration.
    /// </summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>
    /// Gets the ISRC (International Standard Recording Code) if available.
    /// </summary>
    public string? Isrc { get; init; }

    /// <summary>
    /// Gets the disc number for multi-disc releases.
    /// </summary>
    public int DiscNumber { get; init; } = 1;
}
