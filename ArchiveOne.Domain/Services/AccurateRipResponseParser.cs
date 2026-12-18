using System.Buffers.Binary;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Domain.Services;

/// <summary>
/// Parses an AccurateRip dBAR file.
/// </summary>
/// <remarks>
/// <para>
/// Written from ADR 003 section 1.6 (reference: Spoon, dBpoweramp forum thread 20641 post #1).
/// The file is a packed, little-endian concatenation of chunks read until the end:
/// a 13-byte header (u8 track count, u32 disc ID 1, u32 disc ID 2, u32 CDDB ID) followed by
/// track count × 9-byte entries (u8 confidence, u32 CRC, u32 CRC450).
/// </para>
/// <para>
/// An empty input is rejected as invalid: "not in the database" is signalled by HTTP 404
/// (ADR 003 section 1.5), so a successful response without any chunk is malformed. A chunk cut
/// short anywhere is rejected too.
/// </para>
/// </remarks>
public static class AccurateRipResponseParser
{
    /// <summary>
    /// Size of a chunk header: u8 + 3 × u32.
    /// </summary>
    private const int HeaderSize = 1 + (3 * sizeof(uint));

    /// <summary>
    /// Size of a track entry: u8 + 2 × u32.
    /// </summary>
    private const int TrackEntrySize = 1 + (2 * sizeof(uint));

    /// <summary>
    /// Parses a dBAR file.
    /// </summary>
    /// <param name="data">The whole file.</param>
    /// <returns>The chunks, or <see cref="ErrorCodes.AccurateRipInvalidResponse"/> for an empty or truncated file.</returns>
    public static Result<AccurateRipResponse> Parse(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return new Error(ErrorCodes.AccurateRipInvalidResponse, "AccurateRip response is empty.");
        }

        var chunks = new List<AccurateRipChunk>();
        int position = 0;

        while (position < data.Length)
        {
            if (data.Length - position < HeaderSize)
            {
                return Truncated(chunks.Count, position);
            }

            var header = data.Slice(position, HeaderSize);
            int trackCount = header[0];
            uint id1 = BinaryPrimitives.ReadUInt32LittleEndian(header[1..]);
            uint id2 = BinaryPrimitives.ReadUInt32LittleEndian(header[5..]);
            uint cddb = BinaryPrimitives.ReadUInt32LittleEndian(header[9..]);
            position += HeaderSize;

            if (data.Length - position < trackCount * TrackEntrySize)
            {
                return Truncated(chunks.Count, position);
            }

            var tracks = new AccurateRipTrackEntry[trackCount];
            for (int i = 0; i < trackCount; i++)
            {
                var entry = data.Slice(position, TrackEntrySize);
                tracks[i] = new AccurateRipTrackEntry(
                    entry[0],
                    BinaryPrimitives.ReadUInt32LittleEndian(entry[1..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(entry[5..]));
                position += TrackEntrySize;
            }

            chunks.Add(new AccurateRipChunk
            {
                TrackCount = trackCount,
                Id1 = id1,
                Id2 = id2,
                CddbId = cddb,
                Tracks = tracks
            });
        }

        return new AccurateRipResponse(chunks);
    }

    private static Error Truncated(int chunkIndex, int position) =>
        new(ErrorCodes.AccurateRipInvalidResponse,
            $"AccurateRip response is truncated in chunk {chunkIndex} at byte {position}.");
}
