namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a music release (album) from MusicBrainz.
/// </summary>
public record Release
{
    /// <summary>
    /// Gets the MusicBrainz release ID (UUID).
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the release title (album name).
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// Gets the primary artist name.
    /// </summary>
    public required string Artist { get; init; }

    /// <summary>
    /// Gets the list of artist credits (for various artists compilations).
    /// </summary>
    public IReadOnlyList<string>? ArtistCredits { get; init; }

    /// <summary>
    /// Gets the barcode (EAN/UPC) if available.
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Gets the release date.
    /// </summary>
    public DateTime? ReleaseDate { get; init; }

    /// <summary>
    /// Gets the release country (ISO 3166-1 alpha-2 code).
    /// </summary>
    public string? Country { get; init; }

    /// <summary>
    /// Gets the release status (Official, Promotion, Bootleg, etc.).
    /// </summary>
    public string? Status { get; init; }

    /// <summary>
    /// Gets the packaging type (Jewel Case, Digipak, etc.).
    /// </summary>
    public string? Packaging { get; init; }

    /// <summary>
    /// Gets the label name.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>
    /// Gets the catalog number.
    /// </summary>
    public string? CatalogNumber { get; init; }

    /// <summary>
    /// Gets the list of recordings (tracks) on this release.
    /// </summary>
    public required IReadOnlyList<Recording> Recordings { get; init; }

    /// <summary>
    /// Gets the disc ID that was used for the lookup.
    /// </summary>
    public string? DiscId { get; init; }

    /// <summary>
    /// Gets the total number of discs in this release.
    /// </summary>
    public int? TotalDiscs { get; init; }

    /// <summary>
    /// Gets the disc number (for multi-disc releases).
    /// </summary>
    public int? DiscNumber { get; init; }
}
