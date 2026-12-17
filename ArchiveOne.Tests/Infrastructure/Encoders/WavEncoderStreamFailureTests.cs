using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Failure paths of the WAV encoder stream: initialization failures must release the
/// output file, and cancellation is reported as <see cref="ErrorCodes.OperationCancelled"/>.
/// </summary>
public sealed class WavEncoderStreamFailureTests : IDisposable
{
    private readonly WavEncoder _encoder = new(NullLogger<WavEncoder>.Instance);

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"WavEncoderStreamFailureTests_{Guid.NewGuid():N}");

    public WavEncoderStreamFailureTests()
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

    [Fact]
    public async Task BeginStreamAsync_WhenHeaderCannotBeCreated_ShouldReleaseOutputFile()
    {
        var outputPath = Path.Combine(_directory, "too_large.wav");

        var result = await _encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, (long)int.MaxValue + 1);

        result.IsFailure.Should().BeTrue();
        AssertNotLocked(outputPath);
    }

    [Fact]
    public async Task BeginStreamAsync_WithCancelledToken_ShouldReturnOperationCancelledAndReleaseOutputFile()
    {
        var outputPath = Path.Combine(_directory, "cancelled.wav");

        var result = await _encoder.BeginStreamAsync(
            outputPath, AudioFormat.CdAudio, 1000, new CancellationToken(canceled: true));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        AssertNotLocked(outputPath);
    }

    [Fact]
    public async Task WriteAsync_WithCancelledToken_ShouldReturnOperationCancelled()
    {
        var begin = await _encoder.BeginStreamAsync(Path.Combine(_directory, "write.wav"), AudioFormat.CdAudio, 1000);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);
        await using var stream = begin.Value;

        var result = await stream.WriteAsync(new byte[1000], cancellationToken: new CancellationToken(canceled: true));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
    }

    [Fact]
    public async Task CompleteAsync_WithCancelledToken_ShouldReturnOperationCancelled()
    {
        var begin = await _encoder.BeginStreamAsync(Path.Combine(_directory, "complete.wav"), AudioFormat.CdAudio, 1000);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);
        await using var stream = begin.Value;
        (await stream.WriteAsync(new byte[1000])).IsSuccess.Should().BeTrue();

        var result = await stream.CompleteAsync(new CancellationToken(canceled: true));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
    }

    private static void AssertNotLocked(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        // A leaked FileStream (FileShare.None) would make this throw an IOException.
        var open = () => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        open.Should().NotThrow();
    }
}
