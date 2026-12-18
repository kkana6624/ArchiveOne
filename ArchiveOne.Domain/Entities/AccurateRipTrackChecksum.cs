namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The AccurateRip v1 and v2 checksums of one track, as computed from the ripped PCM.
/// </summary>
/// <remarks>
/// See ADR 003 section 1.1 and Spoon, "AccurateRip CRC Calculation", dBpoweramp forum
/// thread 20641 (post #1 for v1, post #2 for v2).
/// </remarks>
/// <param name="V1">The v1 checksum: the sum of the low 32 bits of sample x position.</param>
/// <param name="V2">The v2 checksum: the sum of the high and low 32 bits of sample x position.</param>
public readonly record struct AccurateRipTrackChecksum(uint V1, uint V2);
