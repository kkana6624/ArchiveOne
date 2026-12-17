using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;
using Xunit.Abstractions;

namespace ArchiveOne.Tests.Integration;

/// <summary>
/// Integration tests that run the real lame.exe / flac.exe from the test output "encoders" directory.
/// The binaries are not tracked in git (copied from the repository's encoders/ folder when present);
/// without them, or on non-Windows, these tests return early.
/// </summary>
public sealed class RealEncoderIntegrationTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static readonly string EncodersDirectory = Path.Combine(AppContext.BaseDirectory, "encoders");
    private static readonly string LamePath = Path.Combine(EncodersDirectory, "lame.exe");
    private static readonly string FlacPath = Path.Combine(EncodersDirectory, "flac.exe");

    private const int DurationSeconds = 3;
    private const int ChunkBytes = 64 * 1024;

    private readonly ITestOutputHelper _output;
    private readonly string _testOutputDirectory;

    public RealEncoderIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        _testOutputDirectory = Path.Combine(Path.GetTempPath(), $"RealEncoderIntegrationTests_{Guid.NewGuid():N}");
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

    [Fact]
    public async Task Mp3_EncodeAsync_ShouldProduceMp3File()
    {
        if (!IsAvailable(LamePath)) return;

        // Arrange
        var encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance);
        var pcm = CreateSinePcm();
        var outputPath = Path.Combine(_testOutputDirectory, "encode.mp3");
        var progress = new RecordingProgress();

        // Act
        var result = await encoder.EncodeAsync(pcm, outputPath, AudioFormat.CdAudio, progress).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        AssertMp3File(outputPath, pcm.Length);
        progress.Reports.Should().Contain(p => p.IsComplete && p.ProcessedBytes == pcm.Length);
    }

    [Fact]
    public async Task Mp3_Stream_ShouldProduceMp3File()
    {
        if (!IsAvailable(LamePath)) return;

        // Arrange
        var encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance);
        var pcm = CreateSinePcm();
        var outputPath = Path.Combine(_testOutputDirectory, "stream.mp3");
        var progress = new RecordingProgress();

        // Act
        var result = await EncodeStreamingAsync(encoder, outputPath, pcm, progress).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        AssertMp3File(outputPath, pcm.Length);
        progress.Reports.Should().Contain(p => p.ProcessedBytes == pcm.Length);
    }

    [Fact]
    public async Task Flac_EncodeAsync_ShouldProduceLosslessFlacFile()
    {
        if (!IsAvailable(FlacPath)) return;

        // Arrange
        var encoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
        var pcm = CreateSinePcm();
        var outputPath = Path.Combine(_testOutputDirectory, "encode.flac");
        var progress = new RecordingProgress();

        // Act
        var result = await encoder.EncodeAsync(pcm, outputPath, AudioFormat.CdAudio, progress).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        await AssertLosslessFlacFileAsync(outputPath, pcm);
        progress.Reports.Should().Contain(p => p.IsComplete && p.ProcessedBytes == pcm.Length);
    }

    [Fact]
    public async Task Flac_Stream_ShouldProduceLosslessFlacFile()
    {
        if (!IsAvailable(FlacPath)) return;

        // Arrange
        var encoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
        var pcm = CreateSinePcm();
        var outputPath = Path.Combine(_testOutputDirectory, "stream.flac");
        var progress = new RecordingProgress();

        // Act
        var result = await EncodeStreamingAsync(encoder, outputPath, pcm, progress).WaitAsync(Timeout);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        await AssertLosslessFlacFileAsync(outputPath, pcm);
        progress.Reports.Should().Contain(p => p.ProcessedBytes == pcm.Length);
    }

    [Fact]
    public async Task Mp3_Stream_UnwritableOutput_ShouldReturnFailureWithStandardError()
    {
        if (!IsAvailable(LamePath)) return;

        // Arrange: an existing directory cannot be opened as the output file
        var encoder = new Mp3Encoder(NullLogger<Mp3Encoder>.Instance);
        var outputPath = Path.Combine(_testOutputDirectory, "directory.mp3");
        Directory.CreateDirectory(outputPath);

        // Act: no PCM is written, so stdin is never written after the encoder gave up
        var result = await EncodeStreamingAsync(encoder, outputPath, [], progress: null).WaitAsync(Timeout);

        // Assert
        _output.WriteLine(result.Error?.Message);
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("exit code").And.Contain("Can't init outfile");
    }

    [Fact]
    public async Task Flac_Stream_UnwritableOutput_ShouldReturnFailureWithStandardError()
    {
        if (!IsAvailable(FlacPath)) return;

        // Arrange: an existing directory cannot be opened as the output file
        var encoder = new FlacEncoder(NullLogger<FlacEncoder>.Instance);
        var outputPath = Path.Combine(_testOutputDirectory, "directory.flac");
        Directory.CreateDirectory(outputPath);

        // Act: no PCM is written, so stdin is never written after the encoder gave up
        var result = await EncodeStreamingAsync(encoder, outputPath, [], progress: null).WaitAsync(Timeout);

        // Assert
        _output.WriteLine(result.Error?.Message);
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("exit code").And.Contain("ERROR initializing encoder");
    }

    private bool IsAvailable(string executablePath)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(executablePath))
        {
            _output.WriteLine($"Skipped: {executablePath} not found");
            return false;
        }

        _output.WriteLine($"Using {executablePath}");
        return true;
    }

    private static async Task<Result> EncodeStreamingAsync(
        IEncoder encoder, string outputPath, byte[] pcm, IProgress<EncodingProgress>? progress)
    {
        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, pcm.Length);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        await using var stream = begin.Value;
        for (var offset = 0; offset < pcm.Length; offset += ChunkBytes)
        {
            var write = await stream.WriteAsync(pcm.AsMemory(offset, Math.Min(ChunkBytes, pcm.Length - offset)), progress);
            if (write.IsFailure)
            {
                return write;
            }
        }
        return await stream.CompleteAsync();
    }

    private void AssertMp3File(string outputPath, int pcmLength)
    {
        var bytes = File.ReadAllBytes(outputPath);
        _output.WriteLine($"{outputPath}: {bytes.Length} bytes from {pcmLength} PCM bytes");

        var hasId3Tag = bytes.Length >= 3 && bytes[0] == (byte)'I' && bytes[1] == (byte)'D' && bytes[2] == (byte)'3';
        var hasFrameSync = bytes.Length >= 2 && bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0;
        (hasId3Tag || hasFrameSync).Should().BeTrue("an MP3 file starts with an ID3 tag or an MPEG frame sync");

        // 3 seconds at any sensible bitrate is well above 10 KB and well below the PCM size
        bytes.Length.Should().BeGreaterThan(10_000).And.BeLessThan(pcmLength);
    }

    private async Task AssertLosslessFlacFileAsync(string outputPath, byte[] pcm)
    {
        var bytes = File.ReadAllBytes(outputPath);
        _output.WriteLine($"{outputPath}: {bytes.Length} bytes from {pcm.Length} PCM bytes");

        bytes.Length.Should().BeGreaterThan(4).And.BeLessThan(pcm.Length);
        bytes.AsSpan(0, 4).ToArray().Should().Equal("fLaC"u8.ToArray());

        // Decode back to raw PCM and compare
        var decodedPath = outputPath + ".raw";
        var (exitCode, stderr) = await RunAsync(FlacPath,
            $"-d --silent --force --force-raw-format --endian=little --sign=signed -o \"{decodedPath}\" \"{outputPath}\"");
        exitCode.Should().Be(0, stderr);
        File.ReadAllBytes(decodedPath).Should().Equal(pcm);
    }

    private static async Task<(int ExitCode, string StandardError)> RunAsync(string fileName, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await stdoutTask;
        return (process.ExitCode, await stderrTask);
    }

    /// <summary>
    /// Creates 16-bit stereo 44.1 kHz PCM: 440 Hz on the left, 660 Hz on the right.
    /// </summary>
    private static byte[] CreateSinePcm()
    {
        var format = AudioFormat.CdAudio;
        var frames = format.SampleRate * DurationSeconds;
        var data = new byte[frames * format.BlockAlign];
        for (var i = 0; i < frames; i++)
        {
            var t = (double)i / format.SampleRate;
            var left = (short)(Math.Sin(2 * Math.PI * 440 * t) * short.MaxValue * 0.5);
            var right = (short)(Math.Sin(2 * Math.PI * 660 * t) * short.MaxValue * 0.5);
            BitConverter.TryWriteBytes(data.AsSpan(i * 4, 2), left);
            BitConverter.TryWriteBytes(data.AsSpan(i * 4 + 2, 2), right);
        }
        return data;
    }

    private sealed class RecordingProgress : IProgress<EncodingProgress>
    {
        public ConcurrentQueue<EncodingProgress> Reports { get; } = new();

        public void Report(EncodingProgress value) => Reports.Enqueue(value);
    }
}
