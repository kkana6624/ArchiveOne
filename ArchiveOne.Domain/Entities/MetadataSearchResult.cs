namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a metadata search result with confidence score.
/// Used to rank and present multiple matches from MusicBrainz.
/// </summary>
public readonly record struct MetadataSearchResult
{
    /// <summary>
    /// Gets the release information.
    /// </summary>
    public required Release Release { get; init; }

    /// <summary>
    /// Gets the confidence score (0.0 - 1.0).
    /// Higher score means better match.
    /// 1.0 = exact DiscID match
    /// 0.8-0.99 = high confidence (multiple criteria matched)
    /// 0.5-0.79 = medium confidence (some criteria matched)
    /// 0.0-0.49 = low confidence (fuzzy match)
    /// </summary>
    public double ConfidenceScore { get; init; }

    /// <summary>
    /// Gets the matching criteria explanation.
    /// </summary>
    public string? MatchExplanation { get; init; }

    /// <summary>
    /// Gets whether this is an exact match (DiscID matched).
    /// When true, ConfidenceScore should be 1.0.
    /// </summary>
    public bool IsExactMatch { get; init; }
}
