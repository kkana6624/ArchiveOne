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
    public static string CreateEmptyMp3File(string directory)
    {
        var filePath = Path.Combine(directory, $"test_{Guid.NewGuid()}.mp3");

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
    public static string CreateEmptyFlacFile(string directory)
    {
        var filePath = Path.Combine(directory, $"test_{Guid.NewGuid()}.flac");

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
