using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Failure paths of <see cref="ExternalProcessEncoder"/> and its encoder stream: an encoder
/// that exits early, a broken standard input, cancellation, and process cleanup.
/// Uses ArchiveOne.Tests.FakeEncoder.exe in place of lame.exe / flac.exe; these tests only
/// run on Windows.
/// </summary>
public sealed class ExternalProcessEncoderFailureTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private const int PcmBytes = 1024 * 1024;
    private const int ChunkBytes = 64 * 1024;
    private const string EarlyExitMessage = "fake encoder gave up early";

    private static readonly string FakeEncoderPath =
        Path.Combine(AppContext.BaseDirectory, "ArchiveOne.Tests.FakeEncoder.exe");

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"ExternalProcessEncoderFailureTests_{Guid.NewGuid():N}");

    private readonly List<string> _outputPaths = [];

    public ExternalProcessEncoderFailureTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        // Never leave a hanging fake encoder behind, even when a test failed.
        foreach (var outputPath in _outputPaths)
        {
            if (TryReadPid(outputPath) is int pid)
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
                catch
                {
                    // Already exited
                }
            }
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task Stream_WriteAfterEncoderExitedEarly_ShouldReportExitCodeAndStandardError(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder,
            "exitBeforeInput=true", "exitCode=7", $"message={EarlyExitMessage}");

        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, PcmBytes).WaitAsync(Timeout);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        Result write = Result.Success();
        await using (var stream = begin.Value)
        {
            // Writes start failing once the encoder has closed its end of the pipe.
            var chunk = new byte[ChunkBytes];
            for (var i = 0; i < 1000 && write.IsSuccess; i++)
            {
                write = await stream.WriteAsync(chunk).WaitAsync(Timeout);
            }
        }

        write.IsFailure.Should().BeTrue();
        write.Error!.Value.Code.Should().Be(ErrorCodes.EncodingWriteFailed);
        write.Error.Value.Message.Should().Contain("exit code 7").And.Contain(EarlyExitMessage);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task EncodeAsync_EncoderExitsEarly_ShouldReportExitCodeAndStandardError(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder,
            "exitBeforeInput=true", "exitCode=7", $"message={EarlyExitMessage}");

        var result = await encoder.EncodeAsync(new byte[PcmBytes], outputPath, AudioFormat.CdAudio)
            .WaitAsync(Timeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingError);
        result.Error.Value.Message.Should().Contain("exit code 7").And.Contain(EarlyExitMessage);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task EncodeAsync_Cancelled_ShouldKillProcessAndDeletePartialOutput(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder, "hangAfterInput=true", "recordPid=true");
        using var cts = new CancellationTokenSource();

        var encode = encoder.EncodeAsync(new byte[ChunkBytes], outputPath, AudioFormat.CdAudio, cancellationToken: cts.Token);
        await WaitForFileAsync(outputPath); // The fake has consumed stdin and now hangs.
        cts.Cancel();
        var result = await encode.WaitAsync(Timeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        IsRunning(TryReadPid(outputPath)!.Value).Should().BeFalse();
        File.Exists(outputPath).Should().BeFalse();
    }

    [Fact]
    public async Task Stream_DisposeAfterStandardInputBroke_ShouldStillTerminateProcess()
    {
        if (!OperatingSystem.IsWindows()) return;

        // The fake closes its stdin but keeps running, so writes fail with a broken pipe
        // while the process is alive; disposing must still terminate it.
        var encoder = CreateEncoder("FLAC");
        var outputPath = CreateOutputPath(encoder, "closeStdin=true", "recordPid=true");

        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, PcmBytes).WaitAsync(Timeout);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);
        var stream = begin.Value;
        await WaitForFileAsync(outputPath + ".closed");
        var write = await stream.WriteAsync(new byte[ChunkBytes]).WaitAsync(Timeout);
        write.IsFailure.Should().BeTrue();
        write.Error!.Value.Code.Should().Be(ErrorCodes.EncodingWriteFailed);

        await stream.DisposeAsync().AsTask().WaitAsync(Timeout);

        IsRunning(TryReadPid(outputPath)!.Value).Should().BeFalse();
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task Stream_WriteWithCancelledToken_ShouldReturnOperationCancelled(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder);
        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, PcmBytes).WaitAsync(Timeout);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        await using var stream = begin.Value;
        var result = await stream.WriteAsync(new byte[ChunkBytes], cancellationToken: new CancellationToken(canceled: true));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
    }

    [Theory]
    [InlineData("MP3")]
    [InlineData("FLAC")]
    public async Task Stream_CompleteWithCancelledToken_ShouldReturnOperationCancelled(string encoderName)
    {
        if (!OperatingSystem.IsWindows()) return;

        var encoder = CreateEncoder(encoderName);
        var outputPath = CreateOutputPath(encoder);
        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, PcmBytes).WaitAsync(Timeout);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        await using var stream = begin.Value;
        (await stream.WriteAsync(new byte[ChunkBytes])).IsSuccess.Should().BeTrue();
        var result = await stream.CompleteAsync(new CancellationToken(canceled: true)).WaitAsync(Timeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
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
        var outputPath = Path.Combine(_directory, $"{Guid.NewGuid():N}{encoder.FileExtension}");
        File.WriteAllLines(outputPath + ".fake", settings);
        _outputPaths.Add(outputPath);
        return outputPath;
    }

    private static async Task WaitForFileAsync(string path)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!File.Exists(path))
        {
            if (stopwatch.Elapsed > Timeout)
            {
                throw new TimeoutException($"{path} was not created");
            }
            await Task.Delay(20);
        }
    }

    private static int? TryReadPid(string outputPath)
    {
        try
        {
            return int.Parse(File.ReadAllText(outputPath + ".pid"));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false; // No such process
        }
    }
}
