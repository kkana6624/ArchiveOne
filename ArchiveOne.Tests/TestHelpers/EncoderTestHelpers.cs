using FluentAssertions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// Shared helpers for tests that run external encoder processes.
/// </summary>
internal static class EncoderTestHelpers
{
    /// <summary>
    /// ArchiveOne.Tests.FakeEncoder.exe, copied to the test output by the project reference.
    /// </summary>
    public static string FakeEncoderPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "ArchiveOne.Tests.FakeEncoder.exe");

    /// <summary>
    /// Streams <paramref name="pcm"/> through <see cref="IEncoder.BeginStreamAsync"/> in
    /// chunks and completes the stream; returns the first failing write or the completion result.
    /// </summary>
    public static async Task<Result> EncodeStreamingAsync(
        IEncoder encoder,
        string outputPath,
        byte[] pcm,
        IProgress<EncodingProgress>? progress = null,
        int chunkBytes = 64 * 1024)
    {
        var begin = await encoder.BeginStreamAsync(outputPath, AudioFormat.CdAudio, pcm.Length);
        begin.IsSuccess.Should().BeTrue(begin.Error?.Message);

        await using var stream = begin.Value;
        for (var offset = 0; offset < pcm.Length; offset += chunkBytes)
        {
            var write = await stream.WriteAsync(pcm.AsMemory(offset, Math.Min(chunkBytes, pcm.Length - offset)), progress);
            if (write.IsFailure)
            {
                return write;
            }
        }
        return await stream.CompleteAsync();
    }
}
