using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Tests for the process handling of <see cref="Mp3Encoder"/> and <see cref="FlacEncoder"/>,
/// using ArchiveOne.Tests.FakeEncoder.exe in place of lame.exe / flac.exe.
/// The fake reads its behavior from "&lt;output&gt;.fake" and writes the number of stdin bytes
/// it received to the output file. These tests only run on Windows.
/// </summary>
public sealed class ExternalEncoderProcessTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // Far more than a pipe buffer (a few KB): an undrained pipe blocks the fake encoder.
    private const int HeavyOutputBytes = 2 * 1024 * 1024;
    private const int PcmBytes = 1024 * 1024;
    private const int ChunkBytes = 64 * 1024;

    private static readonly string FakeEncoderPath =
        Path.Combine(AppContext.BaseDirectory, "ArchiveOne.Tests.FakeEncoder.exe");

    private readonly string _testOutputDirectory;

    public ExternalEncoderProcessTests()
    {
        _testOutputDirectory = Path.Combine(Path.GetTempPath(), $"ExternalEncoderProcessTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testOutputDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testOutputDirectory))
        {
            try
            {
                Directory.Delete(_testOutputDirectory, recursive: true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    [Theory]
    [InlineData("MP3", false, "before")]
    [InlineData("MP3", true, "before")]
    [InlineData("MP3", false, "during")]
    [InlineData("MP3", true, "during")]
    [InlineData("FLAC", false, "before")]
    [InlineData("FLAC", true, "before")]
    [InlineData("FLAC", false, "during")]
    [InlineData("FLAC", true, "during")]
    public async Task EncodeAsync_WithHeavyStandardError_ShouldComplete(string encoderName, bool withProgress, string timing)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, $"stderrBytes={HeavyOutputBytes}", $"outputTiming={timing}");
        var progress = withProgress ? new RecordingProgress() : null;

        // Act
        var result = await encoder.EncodeAsync(CreatePcm(), outputPath, AudioFormat.CdAudio, progress)
            .WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        ReadReceivedStdinBytes(outputPath).Should().Be(PcmBytes);
        if (progress is not null)
        {
            progress.Reports.Should().Contain(p => p.IsComplete && p.ProcessedBytes == PcmBytes);
        }
    }

    [Theory]
    [InlineData("MP3", false)]
    [InlineData("MP3", true)]
    [InlineData("FLAC", false)]
    [InlineData("FLAC", true)]
    public async Task EncodeAsync_WithHeavyStandardOutput_ShouldComplete(string encoderName, bool withProgress)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, $"stdoutBytes={HeavyOutputBytes}");
        var progress = withProgress ? new RecordingProgress() : null;

        // Act
        var result = await encoder.EncodeAsync(CreatePcm(), outputPath, AudioFormat.CdAudio, progress)
            .WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        ReadReceivedStdinBytes(outputPath).Should().Be(PcmBytes);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task EncodeAsync_NonZeroExitCode_ShouldReturnFailureWithStandardErrorTail(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange: heavy stderr first, so the message is only found in the tail
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder,
            $"stderrBytes={HeavyOutputBytes}", "message=fake encoder exploded", "exitCode=3", "createOutput=false");

        // Act
        var result = await encoder.EncodeAsync(CreatePcm(), outputPath, AudioFormat.CdAudio)
            .WaitAsync(Timeout);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("exit code 3").And.Contain("fake encoder exploded");
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task EncodeAsync_OutputFileMissing_ShouldReturnFailure(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, "createOutput=false");

        // Act
        var result = await encoder.EncodeAsync(CreatePcm(), outputPath, AudioFormat.CdAudio)
            .WaitAsync(Timeout);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("output file not found");
    }

    [Theory]
    [InlineData("MP3", "before")]
    [InlineData("MP3", "during")]
    [InlineData("FLAC", "before")]
    [InlineData("FLAC", "during")]
    public async Task Stream_WithHeavyStandardError_ShouldComplete(string encoderName, string timing)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, $"stderrBytes={HeavyOutputBytes}", $"outputTiming={timing}");

        // Act
        var result = await EncodeStreamingAsync(encoder, outputPath).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        ReadReceivedStdinBytes(outputPath).Should().Be(PcmBytes);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task Stream_WithHeavyStandardOutput_ShouldComplete(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, $"stdoutBytes={HeavyOutputBytes}");

        // Act
        var result = await EncodeStreamingAsync(encoder, outputPath).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        ReadReceivedStdinBytes(outputPath).Should().Be(PcmBytes);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task Stream_NonZeroExitCode_ShouldReturnFailureWithStandardErrorTail(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder,
            $"stderrBytes={HeavyOutputBytes}", "message=fake encoder exploded", "exitCode=3", "createOutput=false");

        // Act
        var result = await EncodeStreamingAsync(encoder, outputPath).WaitAsync(Timeout);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("exit code 3").And.Contain("fake encoder exploded");
    }

    private static IEncoder CreateEncoder(string encoderName) => encoderName switch
    {
        "MP3" => new Mp3Encoder(NullLogger<Mp3Encoder>.Instance, options: null, FakeEncoderPath),
        "FLAC" => new FlacEncoder(NullLogger<FlacEncoder>.Instance, options: null, FakeEncoderPath),
        _ => throw new ArgumentOutOfRangeException(nameof(encoderName), encoderName, null)
    };

    /// <summary>
    /// Returns a unique output path and writes the fake encoder settings next to it.
    /// </summary>
    private string CreateOutputPath(IEncoder encoder, params string[] settings)
    {
        var outputPath = Path.Combine(_testOutputDirectory, $"{Guid.NewGuid():N}{encoder.FileExtension}");
        File.WriteAllLines(outputPath + ".fake", settings);
        return outputPath;
    }

    private static async Task<Result> EncodeStreamingAsync(IEncoder encoder, string outputPath)
    {
        var pcm = CreatePcm();
        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, pcm.Length);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        await using var stream = begin.Value;
        for (var offset = 0; offset < pcm.Length; offset += ChunkBytes)
        {
            var write = await stream.WriteAsync(pcm.AsMemory(offset, Math.Min(ChunkBytes, pcm.Length - offset)));
            if (write.IsFailure)
            {
                return write;
            }
        }
        return await stream.CompleteAsync();
    }

    private static byte[] CreatePcm()
    {
        var data = new byte[PcmBytes];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i % 256);
        }
        return data;
    }

    private static long ReadReceivedStdinBytes(string outputPath)
    {
        var content = File.ReadAllText(outputPath);
        content.Should().StartWith("stdinBytes=");
        return long.Parse(content["stdinBytes=".Length..]);
    }

    private sealed class RecordingProgress : IProgress<EncodingProgress>
    {
        public ConcurrentQueue<EncodingProgress> Reports { get; } = new();

        public void Report(EncodingProgress value) => Reports.Enqueue(value);
    }
}
