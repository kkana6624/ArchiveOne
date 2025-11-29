namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents the type of a CD track.
/// </summary>
public enum TrackType
{
    /// <summary>
    /// Audio track (CD-DA).
    /// </summary>
    Audio = 0,

    /// <summary>
    /// Data track (CD-ROM).
    /// </summary>
    Data = 1
}
