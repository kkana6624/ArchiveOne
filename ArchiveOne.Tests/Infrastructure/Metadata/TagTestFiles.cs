using System.IO;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Shared fixtures for tag writer tests: minimal audio files TagLib# accepts
/// and a sample <see cref="TrackMetadata"/>.
/// </summary>
internal static class TagTestFiles
{
    /// <summary>
    /// Creates a minimal MP3 file (empty ID3v2.4 header and one frame header).
    /// </summary>
    public static string CreateEmptyMp3File(string directory, string extension = ".mp3")
    {
        var filePath = Path.Combine(directory, $"test_{Guid.NewGuid()}{extension}");

        var mp3Data = new byte[]
        {
            // ID3v2.4 header
            0x49, 0x44, 0x33, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            // Minimal MP3 frame header (MPEG 1 Layer 3, 128 kbps, 44.1 kHz)
            0xFF, 0xFB, 0x90, 0x00,
            // Padding to make it valid
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        };

        File.WriteAllBytes(filePath, mp3Data);
        return filePath;
    }

    /// <summary>
    /// Creates a minimal FLAC file: the "fLaC" marker and a single STREAMINFO
    /// block (44.1 kHz, stereo, 16-bit, zero samples) with no audio frames.
    /// </summary>
    public static string CreateEmptyFlacFile(string directory, string extension = ".flac")
    {
        var filePath = Path.Combine(directory, $"test_{Guid.NewGuid()}{extension}");

        var flacData = new byte[]
        {
            // Stream marker
            0x66, 0x4C, 0x61, 0x43,
            // Metadata block header: last block, STREAMINFO, length 34
            0x80, 0x00, 0x00, 0x22,
            // Min/max block size: 4096
            0x10, 0x00, 0x10, 0x00,
            // Min/max frame size: unknown
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            // 44100 Hz, 2 channels, 16 bits per sample, 0 total samples
            0x0A, 0xC4, 0x42, 0xF0, 0x00, 0x00, 0x00, 0x00,
            // MD5 signature (unknown)
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        };

        File.WriteAllBytes(filePath, flacData);
        return filePath;
    }

    /// <summary>
    /// Creates a minimal PCM WAV file (44.1 kHz, stereo, 16-bit) holding one
    /// silent sample frame.
    /// </summary>
    public static string CreateEmptyWavFile(string directory, string extension = ".wav")
    {
        var filePath = Path.Combine(directory, $"test_{Guid.NewGuid()}{extension}");

        var wavData = new byte[]
        {
            // "RIFF", chunk size 40 (36 + 4 data bytes), "WAVE"
            0x52, 0x49, 0x46, 0x46, 0x28, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45,
            // "fmt ", size 16, PCM, 2 channels, 44100 Hz, 176400 B/s, align 4, 16 bits
            0x66, 0x6D, 0x74, 0x20, 0x10, 0x00, 0x00, 0x00, 0x01, 0x00, 0x02, 0x00,
            0x44, 0xAC, 0x00, 0x00, 0x10, 0xB1, 0x02, 0x00, 0x04, 0x00, 0x10, 0x00,
            // "data", size 4, one silent stereo frame
            0x64, 0x61, 0x74, 0x61, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        };

        File.WriteAllBytes(filePath, wavData);
        return filePath;
    }

    /// <summary>
    /// Creates a minimal audio file of the format the extension names (compared
    /// case-insensitively); the file name keeps the extension exactly as given.
    /// </summary>
    public static string CreateEmptyAudioFile(string directory, string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".mp3" => CreateEmptyMp3File(directory, extension),
            ".flac" => CreateEmptyFlacFile(directory, extension),
            ".wav" => CreateEmptyWavFile(directory, extension),
            _ => throw new ArgumentOutOfRangeException(nameof(extension), extension, "No fixture for this format.")
        };

    /// <summary>
    /// Creates sample metadata with the common optional fields populated.
    /// </summary>
    public static TrackMetadata CreateSampleMetadata()
    {
        return new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            AlbumArtist = "The Beatles",
            TrackNumber = 1,
            TotalTracks = 17,
            Year = 1969,
            Genre = "Rock",
            ArchiveOneId = Guid.NewGuid()
        };
    }
}
