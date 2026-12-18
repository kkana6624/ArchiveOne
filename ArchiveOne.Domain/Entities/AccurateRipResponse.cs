namespace ArchiveOne.Domain.Entities;

/// <summary>
/// A parsed AccurateRip dBAR file: the concatenation of one or more chunks.
/// </summary>
/// <param name="Chunks">The chunks in file order.</param>
public sealed record AccurateRipResponse(IReadOnlyList<AccurateRipChunk> Chunks);
