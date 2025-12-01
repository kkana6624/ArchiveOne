namespace ArchiveOne.Application.DTOs;

/// <summary>
/// Configuration settings for creating encoders.
/// </summary>
public record EncoderSettings(
    string EncoderName,
    string FileExtension,
    int FlacCompressionLevel = 5,
    bool FlacVerifyEncoding = true,
    Mp3EncodingMode Mp3Mode = Mp3EncodingMode.CBR,
    int Mp3Bitrate = 320,
    int Mp3VbrQuality = 2,
    bool Mp3UsePreset = true
);
