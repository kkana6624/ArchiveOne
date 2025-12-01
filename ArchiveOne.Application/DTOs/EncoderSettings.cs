using ArchiveOne.Application.Enums;

namespace ArchiveOne.Application.DTOs;

/// <summary>
/// Configuration settings for creating an encoder.
/// </summary>
public record EncoderSettings(
    string EncoderName,
    string FileExtension,
    int Bitrate = 320,
    int CompressionLevel = 5,
    bool Verify = true,
    Mp3EncodingMode Mp3Mode = Mp3EncodingMode.CBR,
    int Mp3VbrQuality = 2,
    bool Mp3UsePreset = true
);
