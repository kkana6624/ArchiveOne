using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Pins the command lines passed to lame.exe / flac.exe, for both the one-shot
/// <see cref="IEncoder.EncodeAsync"/> path and the streaming path.
/// Uses ArchiveOne.Tests.FakeEncoder.exe with "recordArgs=true", which writes its
/// raw command line to "&lt;output&gt;.args". These tests only run on Windows.
/// </summary>
public sealed class ExternalEncoderArgumentTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static readonly string FakeEncoderPath =
        Path.Combine(AppContext.BaseDirectory, "ArchiveOne.Tests.FakeEncoder.exe");

    private const string Mp3Prefix = "-r -s 44.1 --bitwidth 16 --signed --little-endian ";
    private const string FlacPrefix = "--endian=little --channels=2 --bps=16 --sample-rate=44100 --sign=signed ";

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"ExternalEncoderArgumentTests_{Guid.NewGuid():N}");

    public ExternalEncoderArgumentTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    public static TheoryData<string, Mp3EncodingMode, int, int, bool, string> Mp3Cases => new()
    {
        { "cbr-preset", Mp3EncodingMode.CBR, 320, 2, true, "-b 320 --cbr --preset standard --silent - \"{0}\"" },
        { "cbr", Mp3EncodingMode.CBR, 192, 2, false, "-b 192 --cbr --silent - \"{0}\"" },
        { "vbr", Mp3EncodingMode.VBR, 320, 4, false, "-V 4 --silent - \"{0}\"" },
        { "abr-preset", Mp3EncodingMode.ABR, 256, 2, true, "--abr 256 --preset standard --silent - \"{0}\"" }
    };

    [Theory]
    [MemberData(nameof(Mp3Cases))]
    public async Task Mp3_EncodeAndStream_ShouldPassTheSameLameArguments(
        string name, Mp3EncodingMode mode, int bitrate, int vbrQuality, bool usePreset, string expectedTail)
    {
        if (!OperatingSystem.IsWindows()) return;

        var options = new Mp3EncoderOptions
        {
            Mode = mode,
            Bitrate = bitrate,
            VbrQuality = vbrQuality,
            UsePreset = usePreset
        };
        var encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance, options, FakeEncoderPath);

        await AssertArgumentsAsync(encoder, name, Mp3Prefix + expectedTail);
    }

    public static TheoryData<string, int, bool, string> FlacCases => new()
    {
        { "default", 5, true, "-5 --verify --silent --force -o \"{0}\" -" },
        { "max-noverify", 8, false, "-8 --silent --force -o \"{0}\" -" }
    };

    [Theory]
    [MemberData(nameof(FlacCases))]
    public async Task Flac_EncodeAndStream_ShouldPassTheSameFlacArguments(
        string name, int compressionLevel, bool verify, string expectedTail)
    {
        if (!OperatingSystem.IsWindows()) return;

        var options = new FlacEncoderOptions { CompressionLevel = compressionLevel, VerifyEncoding = verify };
        var encoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance, options, FakeEncoderPath);

        await AssertArgumentsAsync(encoder, name, FlacPrefix + expectedTail);
    }

    private async Task AssertArgumentsAsync(IEncoder encoder, string name, string expectedFormat)
    {
        var pcm = new byte[4 * 1024];

        var encodePath = CreateOutputPath(encoder, name + "-encode");
        var encode = await encoder.EncodeAsync(pcm, encodePath, AudioFormat.CdAudio).WaitAsync(Timeout);
        encode.IsSuccess.Should().BeTrue(encode.Error?.Message);

        var streamPath = CreateOutputPath(encoder, name + "-stream");
        var begin = await encoder.BeginStreamAsync(streamPath, AudioFormat.CdAudio, pcm.Length).WaitAsync(Timeout);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);
        await using (var stream = begin.Value)
        {
            (await stream.WriteAsync(pcm)).IsSuccess.Should().BeTrue();
            var complete = await stream.CompleteAsync().WaitAsync(Timeout);
            complete.IsSuccess.Should().BeTrue(complete.Error?.Message);
        }

        ReadArguments(encodePath).Should().EndWith(" " + string.Format(expectedFormat, encodePath));
        ReadArguments(streamPath).Should().EndWith(" " + string.Format(expectedFormat, streamPath));
    }

    private string CreateOutputPath(IEncoder encoder, string name)
    {
        var outputPath = Path.Combine(_directory, name + encoder.FileExtension);
        File.WriteAllLines(outputPath + ".fake", ["recordArgs=true"]);
        return outputPath;
    }

    private static string ReadArguments(string outputPath) => File.ReadAllText(outputPath + ".args");
}
