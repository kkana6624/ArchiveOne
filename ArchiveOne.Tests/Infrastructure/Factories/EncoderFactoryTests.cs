using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Infrastructure.Factories;

namespace ArchiveOne.Tests.Infrastructure.Factories;

/// <summary>
/// Tests for <see cref="EncoderFactory"/>. The encoder options are private, so the
/// settings mapping is verified through what the real lame.exe / flac.exe produce.
/// </summary>
public sealed class EncoderFactoryTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    // MPEG-1 Layer III bitrates (kbps) by header bitrate index.
    private static readonly int[] Mpeg1Layer3Bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    private readonly EncoderFactory _factory = new(NullLoggerFactory.Instance);
    private readonly TempDirectory _directory = new("EncoderFactoryTests");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Constructor_ShouldRequireLoggerFactory()
    {
        var act = () => new EncoderFactory(null!);

        act.Should().Throw<ArgumentNullException>().WithParameterName("loggerFactory");
    }

    [Fact]
    public void Create_ShouldCreateWavEncoder()
    {
        var encoder = _factory.Create(new EncoderSettings("WAV", ".wav"));

        encoder.Should().BeOfType<WavEncoder>();
        encoder.EncoderName.Should().Be("WAV");
        encoder.FileExtension.Should().Be(".wav");
    }

    [Theory]
    [InlineData("OGG")]
    [InlineData("wav")]
    [InlineData("")]
    public void Create_ShouldThrow_WhenEncoderNameIsUnknown(string encoderName)
    {
        var act = () => _factory.Create(new EncoderSettings(encoderName, ".x"));

        act.Should().Throw<InvalidOperationException>().WithMessage($"Unknown encoder: {encoderName}");
    }

    [RealEncoderFact("flac.exe")]
    public void Create_ShouldCreateFlacEncoder()
    {
        var encoder = _factory.Create(new EncoderSettings("FLAC", ".flac"));

        encoder.Should().BeOfType<FlacEncoder>();
        encoder.FileExtension.Should().Be(".flac");
    }

    [RealEncoderFact("lame.exe")]
    public void Create_ShouldCreateMp3Encoder()
    {
        var encoder = _factory.Create(new EncoderSettings("MP3", ".mp3"));

        encoder.Should().BeOfType<Mp3Encoder>();
        encoder.FileExtension.Should().Be(".mp3");
    }

    [RealEncoderFact("flac.exe")]
    public async Task Create_ShouldPassTheFlacCompressionLevel()
    {
        // flac uses 1152-sample blocks for levels 0-2 and 4096-sample blocks for levels 3-8.
        var fast = await EncodeStreamingAsync(new EncoderSettings("FLAC", ".flac", CompressionLevel: 0, Verify: false), "level0");
        var best = await EncodeStreamingAsync(new EncoderSettings("FLAC", ".flac", CompressionLevel: 8, Verify: true), "level8");

        ReadFlacMaxBlockSize(fast).Should().Be(1152);
        ReadFlacMaxBlockSize(best).Should().Be(4096);
    }

    [RealEncoderFact("lame.exe")]
    public async Task Create_ShouldPassTheMp3CbrBitrate()
    {
        var bytes = await EncodeStreamingAsync(
            new EncoderSettings("MP3", ".mp3", Bitrate: 192, Mp3Mode: Mp3EncodingMode.CBR, Mp3UsePreset: false), "cbr192");

        ReadFirstFrameBitrate(bytes).Should().Be(192);
        FirstFrameContains(bytes, "Info").Should().BeTrue("lame marks a constant bitrate stream with an Info tag");
    }

    [RealEncoderFact("lame.exe")]
    public async Task Create_ShouldPassTheMp3AbrMode()
    {
        var bytes = await EncodeStreamingAsync(
            new EncoderSettings("MP3", ".mp3", Bitrate: 128, Mp3Mode: Mp3EncodingMode.ABR, Mp3UsePreset: false), "abr128");

        FirstFrameContains(bytes, "Xing").Should().BeTrue("lame marks a variable bitrate stream with a Xing tag");
    }

    private async Task<byte[]> EncodeStreamingAsync(EncoderSettings settings, string name)
    {
        IEncoder encoder = _factory.Create(settings);
        var outputPath = _directory.Combine(name + settings.FileExtension);

        var result = await EncoderTestHelpers.EncodeStreamingAsync(encoder, outputPath, CreateSinePcm()).WaitAsync(Timeout);

        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return await File.ReadAllBytesAsync(outputPath);
    }

    private static int ReadFlacMaxBlockSize(byte[] flac)
    {
        flac.AsSpan(0, 4).ToArray().Should().Equal("fLaC"u8.ToArray());
        // STREAMINFO follows the 4-byte block header: min block size (2 bytes), max block size (2 bytes).
        return (flac[10] << 8) | flac[11];
    }

    private static int FirstFrameOffset(byte[] mp3)
    {
        var offset = 0;
        if (mp3.Length > 10 && mp3[0] == 'I' && mp3[1] == 'D' && mp3[2] == '3')
        {
            // Skip the ID3v2 tag: 10-byte header plus a syncsafe size.
            offset = 10 + ((mp3[6] << 21) | (mp3[7] << 14) | (mp3[8] << 7) | mp3[9]);
        }
        (mp3[offset] == 0xFF && (mp3[offset + 1] & 0xE0) == 0xE0).Should().BeTrue("an MPEG frame sync is expected");
        return offset;
    }

    private static int ReadFirstFrameBitrate(byte[] mp3)
    {
        var offset = FirstFrameOffset(mp3);
        (mp3[offset + 1] & 0x1E).Should().Be(0x1A, "the stream is MPEG-1 Layer III");
        return Mpeg1Layer3Bitrates[mp3[offset + 2] >> 4];
    }

    private static bool FirstFrameContains(byte[] mp3, string tag)
    {
        var offset = FirstFrameOffset(mp3);
        var length = Math.Min(200, mp3.Length - offset);
        return Encoding.ASCII.GetString(mp3, offset, length).Contains(tag);
    }

    /// <summary>One second of 16-bit stereo 44.1 kHz PCM: 440 Hz left, 660 Hz right.</summary>
    private static byte[] CreateSinePcm()
    {
        var format = AudioFormat.CdAudio;
        var frames = format.SampleRate;
        var data = new byte[frames * format.BlockAlign];
        for (var i = 0; i < frames; i++)
        {
            var t = (double)i / format.SampleRate;
            BitConverter.TryWriteBytes(data.AsSpan(i * 4, 2), (short)(Math.Sin(2 * Math.PI * 440 * t) * short.MaxValue * 0.5));
            BitConverter.TryWriteBytes(data.AsSpan(i * 4 + 2, 2), (short)(Math.Sin(2 * Math.PI * 660 * t) * short.MaxValue * 0.5));
        }
        return data;
    }
}
