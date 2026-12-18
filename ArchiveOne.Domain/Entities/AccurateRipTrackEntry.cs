namespace ArchiveOne.Domain.Entities;

/// <summary>
/// One track entry of an AccurateRip dBAR chunk (9 bytes: u8 confidence, u32 CRC, u32 CRC450).
/// </summary>
/// <remarks>
/// See ADR 003 section 1.6 and Spoon, dBpoweramp forum thread 20641 post #1. A CRC of 0 means
/// "no data". CRC450 is the offset-finding checksum of sector 450 (ADR 003 section 1.3); it is
/// parsed but not used for verification.
/// </remarks>
/// <param name="Confidence">The number of submissions with this CRC (200 means 200 or more).</param>
/// <param name="Crc">The track checksum (a v1 or a v2 value; the file does not say which).</param>
/// <param name="Crc450">The checksum of sector 450 of the track.</param>
public readonly record struct AccurateRipTrackEntry(int Confidence, uint Crc, uint Crc450);
