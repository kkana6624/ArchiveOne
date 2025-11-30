using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents album cover artwork.
/// </summary>
public readonly record struct CoverArt
{
    /// <summary>
    /// Gets the MusicBrainz release ID this cover art belongs to.
    /// </summary>
    public required string ReleaseId { get; init; }

    /// <summary>
    /// Gets the cover art URL.
    /// </summary>
    public required string Url { get; init; }

    /// <summary>
    /// Gets the image MIME type (e.g., "image/jpeg", "image/png").
    /// </summary>
    public string? MimeType { get; init; }

    /// <summary>
    /// Gets the image data.
    /// </summary>
    public byte[]? ImageData { get; init; }

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    /// Gets whether this is a front cover.
    /// Defaults to true.
    /// </summary>
    public bool IsFront { get; init; }

    /// <summary>
    /// Creates a CoverArt with validation.
    /// </summary>
    /// <param name="releaseId">The MusicBrainz release ID.</param>
    /// <param name="url">The cover art URL.</param>
    /// <param name="imageData">Optional image data.</param>
    /// <returns>A Result containing the CoverArt or an error.</returns>
    public static Result<CoverArt> Create(
        string releaseId,
        string url,
        byte[]? imageData = null)
    {
        if (string.IsNullOrWhiteSpace(releaseId))
        {
            return Result<CoverArt>.Failure(
                new Error(
                    ErrorCodes.InvalidMetadata,
                    "Release ID cannot be empty")
            );
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            return Result<CoverArt>.Failure(
                new Error(
                    ErrorCodes.InvalidMetadata,
                    "Cover art URL cannot be empty")
            );
        }

        return Result<CoverArt>.Success(new CoverArt
        {
            ReleaseId = releaseId,
            Url = url,
            ImageData = imageData,
            IsFront = true  // Explicitly set default value
        });
    }
}
