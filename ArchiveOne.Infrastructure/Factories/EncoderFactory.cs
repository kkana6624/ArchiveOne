using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Infrastructure.Encoders;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Factories;

public class EncoderFactory : IEncoderFactory
{
    private readonly ILoggerFactory _loggerFactory;

    public EncoderFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public IEncoder Create(EncoderSettings settings)
    {
        return settings.EncoderName switch
        {
            "WAV" => new WavEncoder(_loggerFactory.CreateLogger<WavEncoder>()),
            "FLAC" => CreateFlacEncoder(settings),
            "MP3" => CreateMp3Encoder(settings),
            _ => throw new InvalidOperationException($"Unknown encoder: {settings.EncoderName}")
        };
    }

    private FlacEncoder CreateFlacEncoder(EncoderSettings settings)
    {
        var options = new FlacEncoderOptions
        {
            CompressionLevel = settings.FlacCompressionLevel,
            VerifyEncoding = settings.FlacVerifyEncoding
        };
        return new FlacEncoder(_loggerFactory.CreateLogger<FlacEncoder>(), options);
    }

    private Mp3Encoder CreateMp3Encoder(EncoderSettings settings)
    {
        var mode = settings.Mp3Mode switch
        {
            Application.DTOs.Mp3EncodingMode.CBR => Infrastructure.Encoders.Mp3EncodingMode.CBR,
            Application.DTOs.Mp3EncodingMode.VBR => Infrastructure.Encoders.Mp3EncodingMode.VBR,
            Application.DTOs.Mp3EncodingMode.ABR => Infrastructure.Encoders.Mp3EncodingMode.ABR,
            _ => Infrastructure.Encoders.Mp3EncodingMode.CBR
        };

        var options = new Mp3EncoderOptions
        {
            Mode = mode,
            Bitrate = settings.Mp3Bitrate,
            VbrQuality = settings.Mp3VbrQuality,
            UsePreset = settings.Mp3UsePreset
        };
        return new Mp3Encoder(_loggerFactory.CreateLogger<Mp3Encoder>(), options);
    }
}
