using System.Globalization;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The AccurateRip identity of a disc: audio track count, disc ID 1, disc ID 2 and CDDB ID.
/// </summary>
/// <remarks>
/// See ADR 003 section 1.4 / 1.5 and Spoon, "AccurateRip CRC Calculation", dBpoweramp forum
/// thread 20641 post #1.
/// </remarks>
/// <param name="AudioTrackCount">The number of audio tracks (data tracks excluded).</param>
/// <param name="Id1">Disc ID 1: the sum of the audio track start LBAs and the lead-out LBA.</param>
/// <param name="Id2">Disc ID 2: the weighted sum of the audio track start LBAs and the lead-out LBA.</param>
/// <param name="CddbId">The CDDB (FreeDB) disc ID.</param>
public readonly record struct AccurateRipDiscId(int AudioTrackCount, uint Id1, uint Id2, uint CddbId)
{
    /// <summary>
    /// Returns the database path of the disc's dBAR file, relative to the AccurateRip server root:
    /// <c>accuraterip/{id1 &amp; 0xF}/{(id1 &gt;&gt; 4) &amp; 0xF}/{(id1 &gt;&gt; 8) &amp; 0xF}/dBAR-{count:000}-{id1:x8}-{id2:x8}-{cddb:x8}.bin</c>
    /// with lower-case, zero-padded hexadecimal (ADR 003 section 1.5).
    /// </summary>
    /// <returns>The relative path, e.g. <c>accuraterip/9/1/4/dBAR-010-00164419-00b9f6e2-9e11600b.bin</c>.</returns>
    public string ToDatabasePath()
    {
        var invariant = CultureInfo.InvariantCulture;
        return string.Format(invariant,
            "accuraterip/{0:x}/{1:x}/{2:x}/dBAR-{3:D3}-{4:x8}-{5:x8}-{6:x8}.bin",
            Id1 & 0xF, (Id1 >> 4) & 0xF, (Id1 >> 8) & 0xF,
            AudioTrackCount, Id1, Id2, CddbId);
    }
}
