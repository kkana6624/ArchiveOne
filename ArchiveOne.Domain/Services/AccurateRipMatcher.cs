using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Domain.Services;

/// <summary>
/// Compares the computed AccurateRip checksums of a disc with a parsed database response.
/// </summary>
/// <remarks>
/// <para>
/// Written from ADR 003 section 1.6 / 4.1. Only chunks whose header identifies the disc (track
/// count, disc ID 1, disc ID 2 and CDDB ID all equal) are considered. The file does not mark
/// which entries hold v1 and which v2 values (Spoon, dBpoweramp forum thread 20641 post #2), so
/// both computed checksums are compared with every entry. An entry with CRC 0 means "no data"
/// (post #1) and is ignored.
/// </para>
/// <para>
/// When several entries match, the one with the highest confidence is reported; on a tie the
/// earliest chunk wins. When one entry equals both computed values (v1 == v2), v2 is reported.
/// Confidences of separate matching entries are not summed.
/// </para>
/// </remarks>
public static class AccurateRipMatcher
{
    /// <summary>
    /// Matches every audio track.
    /// </summary>
    /// <param name="discId">The disc's AccurateRip identity.</param>
    /// <param name="trackChecksums">The computed checksums, one per audio track in TOC order.</param>
    /// <param name="response">The parsed dBAR file.</param>
    /// <returns>One verdict per audio track, or an InvalidOperation error when the number of
    /// checksums differs from <see cref="AccurateRipDiscId.AudioTrackCount"/>.</returns>
    public static Result<IReadOnlyList<AccurateRipTrackVerdict>> Match(
        AccurateRipDiscId discId,
        IReadOnlyList<AccurateRipTrackChecksum> trackChecksums,
        AccurateRipResponse response)
    {
        if (trackChecksums.Count != discId.AudioTrackCount)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"Expected {discId.AudioTrackCount} track checksums, but got {trackChecksums.Count}.");
        }

        var chunks = IdentifyingChunks(discId, response);

        var verdicts = new AccurateRipTrackVerdict[trackChecksums.Count];
        for (int track = 0; track < trackChecksums.Count; track++)
        {
            verdicts[track] = MatchTrack(track, trackChecksums[track], chunks);
        }

        return verdicts;
    }

    /// <summary>
    /// Matches one audio track, for a rip of only some of the disc's tracks. The verdict is the
    /// same as that track's entry in <see cref="Match"/>.
    /// </summary>
    /// <param name="discId">The disc's AccurateRip identity.</param>
    /// <param name="audioTrackIndex">The zero-based position of the track among the disc's audio
    /// tracks in TOC order (not the TOC track number).</param>
    /// <param name="computed">The checksums computed for the track.</param>
    /// <param name="response">The parsed dBAR file.</param>
    /// <returns>The verdict, or an InvalidOperation error when the index is outside the disc.</returns>
    public static Result<AccurateRipTrackVerdict> MatchTrack(
        AccurateRipDiscId discId,
        int audioTrackIndex,
        AccurateRipTrackChecksum computed,
        AccurateRipResponse response)
    {
        if (audioTrackIndex < 0 || audioTrackIndex >= discId.AudioTrackCount)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"Audio track index {audioTrackIndex} is outside the disc's {discId.AudioTrackCount} audio tracks.");
        }

        return MatchTrack(audioTrackIndex, computed, IdentifyingChunks(discId, response));
    }

    private static List<(AccurateRipChunk Chunk, int Index)> IdentifyingChunks(
        AccurateRipDiscId discId, AccurateRipResponse response) =>
        response.Chunks
            .Select((chunk, index) => (Chunk: chunk, Index: index))
            .Where(c => c.Chunk.Identifies(discId))
            .ToList();

    private static AccurateRipTrackVerdict MatchTrack(
        int track,
        AccurateRipTrackChecksum computed,
        IReadOnlyList<(AccurateRipChunk Chunk, int Index)> chunks)
    {
        bool present = false;
        int highestPresent = 0;
        AccurateRipTrackVerdict? best = null;

        foreach (var (chunk, index) in chunks)
        {
            if (track >= chunk.Tracks.Count)
            {
                continue;
            }

            var entry = chunk.Tracks[track];
            if (entry.Crc == 0)
            {
                continue; // CRC 0: no data for this track in this chunk
            }

            present = true;
            highestPresent = Math.Max(highestPresent, entry.Confidence);

            AccurateRipChecksumVersion? version =
                entry.Crc == computed.V2 ? AccurateRipChecksumVersion.V2
                : entry.Crc == computed.V1 ? AccurateRipChecksumVersion.V1
                : null;

            if (version is not null && (best is null || entry.Confidence > best.Value.Confidence))
            {
                best = new AccurateRipTrackVerdict
                {
                    Status = AccurateRipTrackStatus.Match,
                    Computed = computed,
                    Confidence = entry.Confidence,
                    Version = version,
                    ChunkIndex = index
                };
            }
        }

        if (best is not null)
        {
            return best.Value;
        }

        return new AccurateRipTrackVerdict
        {
            Status = present ? AccurateRipTrackStatus.Mismatch : AccurateRipTrackStatus.NotPresent,
            Computed = computed,
            Confidence = present ? highestPresent : 0
        };
    }
}
