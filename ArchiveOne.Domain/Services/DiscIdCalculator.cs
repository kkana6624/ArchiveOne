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

        // Debug logging
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] TOC String: {tocString}");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] TOC Length: {tocString.Length} (expected: 804)");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] First Track: {audioTracks[0].Number}");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] Last Track: {audioTracks[^1].Number}");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] Lead-out: {audioTracks[^1].EndFrame + 150}");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] Track 1 Offset: {audioTracks[0].StartFrame + 150}");

        // Calculate SHA-1 hash
        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(tocString));

        // Debug: Show raw hash
        var hashHex = BitConverter.ToString(hash).Replace("-", "");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] SHA-1 Hash (hex): {hashHex}");

        // Convert to Base64 and make URL-safe
        var base64 = Convert.ToBase64String(hash);
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] Base64 (before URL-safe): {base64}");

        var urlSafeBase64 = MakeUrlSafe(base64);
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] DiscID (URL-safe): {urlSafeBase64}");
        System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] DiscID Length: {urlSafeBase64.Length}");

        // Validate result
        if (!IsValidDiscId(urlSafeBase64))
        {
            System.Diagnostics.Debug.WriteLine($"[DiscIdCalculator] WARNING: Generated DiscID is invalid!");
        }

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
    /// Format: Fixed 804-character string without spaces.
    /// "01TrackCountLeadOutOffset1Offset2...Offset99" (all in hexadecimal)
    /// </summary>
    private static string BuildTocString(List<Track> audioTracks)
    {
        // MusicBrainz DiscID requires exactly 804 characters:
        // 2 (first track) + 2 (track count) + 8 (lead-out) + 99 * 8 (offsets) = 804
        var sb = new StringBuilder(804);

        // First track number (always 01 for standard CDs)
        sb.AppendFormat("{0:X2}", FIRST_TRACK_NUMBER);

        // Number of tracks
        sb.AppendFormat("{0:X2}", audioTracks.Count);

        // Lead-out offset (end of last track + 150 frames pregap)
        var lastTrack = audioTracks[^1];
        var leadOutOffset = lastTrack.EndFrame + 150; // Add standard pregap
        sb.AppendFormat("{0:X8}", leadOutOffset);

        // Track offsets (start frame + 150 frames pregap for each track)
        // Pad to exactly 99 tracks
        for (int i = 0; i < 99; i++)
        {
            if (i < audioTracks.Count)
            {
                var offset = audioTracks[i].StartFrame + 150;
                sb.AppendFormat("{0:X8}", offset);
            }
            else
            {
                // Pad remaining slots with zeros
                sb.Append("00000000");
            }
        }

        var result = sb.ToString();
        
        // Debug assertion: verify the string length is exactly 804
        System.Diagnostics.Debug.Assert(result.Length == 804, 
            $"TOC string length must be exactly 804 characters, got {result.Length}");

        return result;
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
