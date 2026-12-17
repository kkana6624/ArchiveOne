using System.Security.Cryptography;
using System.Text;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Domain.Services;

/// <summary>
/// Calculates MusicBrainz DiscID from CD TOC information.
/// Implements the MusicBrainz DiscID specification version 2.
/// </summary>
/// <remarks>
/// Specification: https://musicbrainz.org/doc/Disc_ID_Calculation
/// </remarks>
public static class DiscIdCalculator
{
    private const int CD_FRAMES_PER_SECOND = 75;

    /// <summary>
    /// Number of frames (2 seconds) before LBA 0; absolute positions are LBA + 150.
    /// </summary>
    private const int LBA_OFFSET_FRAMES = 150;

    /// <summary>
    /// Number of track offset slots in the MusicBrainz TOC string.
    /// </summary>
    private const int MAX_TRACK_NUMBER = 99;

    /// <summary>
    /// Length of the MusicBrainz TOC string:
    /// 2 (first track) + 2 (last track) + 8 (lead-out) + 99 * 8 (track offsets).
    /// </summary>
    private const int TOC_STRING_LENGTH = 2 + 2 + 8 + (MAX_TRACK_NUMBER * 8);

    /// <summary>
    /// Calculates the MusicBrainz DiscID from disc information.
    /// </summary>
    /// <remarks>
    /// Follows libdiscid: the first track number is the number of the disc's first track
    /// (a leading data track of a Mixed Mode CD is included), the last track number is the
    /// number of the last audio track (trailing data tracks of a CD-Extra are excluded), and
    /// the lead-out is <see cref="Disc.AudioLeadOutFrame"/> + 150.
    /// </remarks>
    /// <param name="disc">The disc containing TOC information.</param>
    /// <returns>The URL-safe Base64-encoded MusicBrainz DiscID (28 characters, ending with '-').</returns>
    /// <exception cref="ArgumentException">Thrown when disc has no audio tracks.</exception>
    public static string Calculate(Disc disc)
    {
        var tracks = disc.Tracks ?? [];
        var audioTracks = tracks.Where(t => t.IsAudioTrack).ToList();

        if (audioTracks.Count == 0)
        {
            throw new ArgumentException("Disc must contain at least one audio track", nameof(disc));
        }

        var firstTrackNumber = tracks[0].Number;
        var lastTrackNumber = audioTracks[^1].Number;
        var leadOutOffset = disc.AudioLeadOutFrame + LBA_OFFSET_FRAMES;

        var tocString = BuildTocString(tracks, firstTrackNumber, lastTrackNumber, leadOutOffset);

        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(tocString));

        return MakeUrlSafe(Convert.ToBase64String(hash));
    }

    /// <summary>
    /// Calculates the FreeDB DiscID (legacy CDDB format).
    /// </summary>
    /// <remarks>
    /// Follows the classic CDDB algorithm (cddb howto, Appendix A / cd-discid): every track,
    /// including data tracks, is counted and contributes to the checksum, and the disc length
    /// is measured up to the disc's real lead-out (the end of the last track). All positions
    /// are absolute (LBA + 150).
    /// </remarks>
    /// <param name="disc">The disc containing TOC information.</param>
    /// <returns>The 8-character hexadecimal FreeDB DiscID.</returns>
    /// <exception cref="ArgumentException">Thrown when disc has no audio tracks.</exception>
    public static string CalculateFreeDbId(Disc disc)
    {
        var tracks = disc.Tracks ?? [];

        if (!tracks.Any(t => t.IsAudioTrack))
        {
            throw new ArgumentException("Disc must contain at least one audio track", nameof(disc));
        }

        // Checksum: sum of the digits of each track's absolute start position in seconds
        uint checksum = 0;
        foreach (var track in tracks)
        {
            checksum += SumDigits(ToAbsoluteSeconds(track.StartFrame));
        }

        // Total length: real lead-out seconds minus first track seconds (absolute positions)
        var totalSeconds = ToAbsoluteSeconds(tracks[^1].EndFrame) - ToAbsoluteSeconds(tracks[0].StartFrame);

        // FreeDB ID = (checksum % 0xFF) << 24 | length << 8 | tracks
        var discId = ((checksum % 0xFF) << 24) | ((uint)totalSeconds << 8) | (uint)tracks.Count;

        return discId.ToString("x8");
    }

    /// <summary>
    /// Builds the TOC string for MusicBrainz DiscID calculation.
    /// Format: fixed 804-character string without spaces, all values in upper-case hexadecimal:
    /// first track number (2), last track number (2), lead-out offset (8), then 99 track
    /// offsets (8 each) indexed by track number, with unused slots set to zero.
    /// </summary>
    private static string BuildTocString(
        IReadOnlyList<Track> tracks, int firstTrackNumber, int lastTrackNumber, int leadOutOffset)
    {
        var offsets = new int[MAX_TRACK_NUMBER + 1];
        foreach (var track in tracks)
        {
            if (track.Number >= firstTrackNumber && track.Number <= lastTrackNumber
                && track.Number <= MAX_TRACK_NUMBER)
            {
                offsets[track.Number] = track.StartFrame + LBA_OFFSET_FRAMES;
            }
        }

        var sb = new StringBuilder(TOC_STRING_LENGTH);
        sb.AppendFormat("{0:X2}", firstTrackNumber);
        sb.AppendFormat("{0:X2}", lastTrackNumber);
        sb.AppendFormat("{0:X8}", leadOutOffset);

        for (int number = 1; number <= MAX_TRACK_NUMBER; number++)
        {
            sb.AppendFormat("{0:X8}", offsets[number]);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Converts an LBA to whole seconds of the absolute position (LBA + 150).
    /// </summary>
    private static int ToAbsoluteSeconds(int lba)
    {
        return (lba + LBA_OFFSET_FRAMES) / CD_FRAMES_PER_SECOND;
    }

    /// <summary>
    /// Makes a Base64 string URL-safe by replacing + with ., / with _, and = with -.
    /// This follows the MusicBrainz DiscID specification.
    /// </summary>
    private static string MakeUrlSafe(string base64)
    {
        return base64
            .Replace('+', '.')
            .Replace('/', '_')
            .Replace('=', '-'); // Convert padding to hyphen (MusicBrainz spec)
    }

    /// <summary>
    /// Sums the digits of a number (used for FreeDB checksum).
    /// </summary>
    private static uint SumDigits(int number)
    {
        uint sum = 0;
        while (number > 0)
        {
            sum += (uint)(number % 10);
            number /= 10;
        }
        return sum;
    }

    /// <summary>
    /// Validates if a string is a valid MusicBrainz DiscID format.
    /// </summary>
    /// <remarks>
    /// A MusicBrainz DiscID is always 28 characters: a SHA-1 hash (20 bytes) encodes to
    /// 27 Base64 characters plus one '=' padding character, which becomes '-'.
    /// For leniency, 27 characters (padding omitted) are also accepted.
    /// </remarks>
    /// <param name="discId">The DiscID string to validate.</param>
    /// <returns>True if the format is valid.</returns>
    public static bool IsValidDiscId(string? discId)
    {
        if (string.IsNullOrWhiteSpace(discId))
        {
            return false;
        }

        // 28 characters (27 Base64 characters + '-' padding); 27 accepted leniently
        if (discId.Length < 27 || discId.Length > 28)
        {
            return false;
        }

        // Check for valid URL-safe Base64 characters
        foreach (var c in discId)
        {
            if (!char.IsLetterOrDigit(c) && c != '.' && c != '_' && c != '-')
            {
                return false;
            }
        }

        return true;
    }
}
