using System.Globalization;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Domain.Services;

/// <summary>
/// Calculates the AccurateRip disc identity (track count, disc ID 1, disc ID 2, CDDB ID) from the TOC.
/// </summary>
/// <remarks>
/// <para>
/// Written from ADR 003 section 1.4. References: Spoon, "AccurateRip CRC Calculation",
/// dBpoweramp forum thread 20641 post #1; arver <c>doc/data_track.md</c> (Enhanced CD example
/// verified with EAC).
/// </para>
/// <para>
/// Positions are LBAs without the 150-frame lead-in (<see cref="Track.StartFrame"/>). With
/// <c>audio</c> the start LBAs of the audio tracks in TOC order and <c>leadout</c> the disc's
/// real lead-out:
/// <c>id1 = Σ audio[j] + leadout</c> and
/// <c>id2 = Σ max(audio[j], 1) × (j + 1) + max(leadout, 1) × (count + 1)</c>, modulo 2^32, where
/// <c>j</c> counts audio tracks only (0-based). The lead-out is the end of the disc's last track,
/// including a trailing data track of a CD-Extra, not <see cref="Disc.AudioLeadOutFrame"/>.
/// The CDDB ID is <see cref="DiscIdCalculator.CalculateFreeDbId"/>.
/// </para>
/// <para>
/// A disc whose first track is a data track (Mixed Mode) is not supported yet: the layout of its
/// database entries is unconfirmed (ADR 003 section 1.4), so it is reported as unverifiable.
/// </para>
/// </remarks>
public static class AccurateRipDiscIdCalculator
{
    /// <summary>
    /// Calculates the AccurateRip disc identity.
    /// </summary>
    /// <param name="disc">The disc with its full TOC (audio and data tracks).</param>
    /// <returns>
    /// The identity; <see cref="ErrorCodes.AccurateRipUnsupportedDisc"/> when the first track is a
    /// data track; <see cref="ErrorCodes.NoAudioTracks"/> when the disc has no audio track.
    /// </returns>
    public static Result<AccurateRipDiscId> Calculate(Disc disc)
    {
        var tracks = disc.Tracks ?? [];
        var audioTracks = tracks.Where(t => t.IsAudioTrack).ToList();

        if (audioTracks.Count == 0)
        {
            return new Error(ErrorCodes.NoAudioTracks, "Disc must contain at least one audio track");
        }

        if (tracks[0].IsDataTrack)
        {
            return new Error(ErrorCodes.AccurateRipUnsupportedDisc,
                "AccurateRip verification is not supported for discs whose first track is a data track (Mixed Mode).");
        }

        int leadOut = tracks[^1].EndFrame;

        uint id1 = 0;
        uint id2 = 0;
        unchecked
        {
            for (int j = 0; j < audioTracks.Count; j++)
            {
                uint start = (uint)audioTracks[j].StartFrame;
                id1 += start;
                id2 += Math.Max(start, 1u) * (uint)(j + 1);
            }

            id1 += (uint)leadOut;
            id2 += Math.Max((uint)leadOut, 1u) * (uint)(audioTracks.Count + 1);
        }

        uint cddb = uint.Parse(DiscIdCalculator.CalculateFreeDbId(disc), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        return new AccurateRipDiscId(audioTracks.Count, id1, id2, cddb);
    }
}
