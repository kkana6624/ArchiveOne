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
    private const int FIRST_TRACK_NUMBER = 1;
    private const int LEAD_OUT_TRACK_NUMBER = 0xAA; // 170 in decimal

    /// <summary>
    /// Calculates the MusicBrainz DiscID from disc information.
    /// </summary>
    /// <param name="disc">The disc containing TOC information.</param>
    /// <returns>The Base64-encoded MusicBrainz DiscID (22 characters).</returns>
    /// <exception cref="ArgumentException">Thrown when disc has no audio tracks.</exception>
    public static string Calculate(Disc disc)
    {
        var audioTracks = disc.Tracks.Where(t => t.IsAudioTrack).ToList();
        
        if (audioTracks.Count == 0)
        {
            throw new ArgumentException("Disc must contain at least one audio track", nameof(disc));
        }

        // Build the TOC string for SHA-1 hashing
        var tocString = BuildTocString(audioTracks);

        // Calculate SHA-1 hash
        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(tocString));

        // Convert to Base64 and make URL-safe
        var base64 = Convert.ToBase64String(hash);
        var urlSafeBase64 = MakeUrlSafe(base64);

        return urlSafeBase64;
    }

    /// <summary>
    /// Calculates the FreeDB DiscID (legacy format).
    /// </summary>
    /// <param name="disc">The disc containing TOC information.</param>
    /// <returns>The 8-character hexadecimal FreeDB DiscID.</returns>
    public static string CalculateFreeDbId(Disc disc)
    {
        var audioTracks = disc.Tracks.Where(t => t.IsAudioTrack).ToList();
        
        if (audioTracks.Count == 0)
        {
            throw new ArgumentException("Disc must contain at least one audio track", nameof(disc));
        }

        // Calculate checksum
        uint checksum = 0;
        foreach (var track in audioTracks)
        {
            var seconds = track.StartFrame / CD_FRAMES_PER_SECOND;
            checksum += SumDigits(seconds);
        }

        // Calculate total length in seconds
        var firstTrack = audioTracks[0];
        var lastTrack = audioTracks[^1];
        var totalSeconds = (lastTrack.EndFrame - firstTrack.StartFrame) / CD_FRAMES_PER_SECOND;

        // FreeDB ID = (checksum % 0xFF) << 24 | length << 8 | tracks
        var discId = ((checksum % 0xFF) << 24) | ((uint)totalSeconds << 8) | (uint)audioTracks.Count;

        return discId.ToString("x8");
    }

    /// <summary>
    /// Builds the TOC string for MusicBrainz DiscID calculation.
    /// Format: "01 TrackCount LeadOut Offset1 Offset2 ... OffsetN"
    /// </summary>
    private static string BuildTocString(List<Track> audioTracks)
    {
        var sb = new StringBuilder();

        // First track number (always 1 for standard CDs)
        sb.Append($"{FIRST_TRACK_NUMBER:X2} ");

        // Number of tracks
        sb.Append($"{audioTracks.Count:X2} ");

        // Lead-out offset (end of last track + 150 frames pregap)
        var lastTrack = audioTracks[^1];
        var leadOutOffset = lastTrack.EndFrame + 150; // Add standard pregap
        sb.Append($"{leadOutOffset:X8} ");

        // Track offsets (start frame + 150 frames pregap for each track)
        foreach (var track in audioTracks)
        {
            var offset = track.StartFrame + 150;
            sb.Append($"{offset:X8} ");
        }

        // Pad with zeros to exactly 100 entries (99 possible tracks + lead-out)
        var remainingSlots = 100 - audioTracks.Count;
        for (int i = 0; i < remainingSlots; i++)
        {
            sb.Append("00000000 ");
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Makes a Base64 string URL-safe by replacing + with ., / with _, and removing =.
    /// </summary>
    private static string MakeUrlSafe(string base64)
    {
        return base64
            .Replace('+', '.')
            .Replace('/', '_')
            .Replace("=", string.Empty);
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
    /// <param name="discId">The DiscID string to validate.</param>
    /// <returns>True if the format is valid.</returns>
    public static bool IsValidDiscId(string? discId)
    {
        if (string.IsNullOrWhiteSpace(discId))
        {
            return false;
        }

        // MusicBrainz DiscID is 27-28 characters
        // (SHA-1 = 20 bytes Å® Base64 = 27-28 chars after removing padding)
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
