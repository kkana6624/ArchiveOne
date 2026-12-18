namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The AccurateRip checksum algorithm that matched a database entry.
/// </summary>
public enum AccurateRipChecksumVersion
{
    /// <summary>
    /// AccurateRip v1 (low 32 bits of sample x position).
    /// </summary>
    V1 = 1,

    /// <summary>
    /// AccurateRip v2 (high + low 32 bits of sample x position).
    /// </summary>
    V2 = 2
}
