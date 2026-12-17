using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Infrastructure.Encoders;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Factories;

/// <summary>
/// Factory implementation for creating encoders.
/// </summary>
public sealed class EncoderFactory : IEncoderFactory
{
    private readonly ILoggerFactory _loggerFactory;

    public EncoderFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public IEncoder Create(EncoderSettings settings)
    {
        return settings.EncoderName switch
        {
            "WAV" => new WavEncoder(_loggerFactory.CreateLogger<WavEncoder>()),

            "FLAC" => new FlacEncoder(
                _loggerFactory.CreateLogger<FlacEncoder>(),
                new FlacEncoderOptions
                {
                    CompressionLevel = settings.CompressionLevel,
                    VerifyEncoding = settings.Verify
                }),

            "MP3" => new Mp3Encoder(
                _loggerFactory.CreateLogger<Mp3Encoder>(),
                new Mp3EncoderOptions
                {
                    Mode = settings.Mp3Mode,
                    Bitrate = settings.Bitrate,
                    VbrQuality = settings.Mp3VbrQuality,
                    UsePreset = settings.Mp3UsePreset
                }),

            _ => throw new InvalidOperationException($"Unknown encoder: {settings.EncoderName}")
        };
    }
}
