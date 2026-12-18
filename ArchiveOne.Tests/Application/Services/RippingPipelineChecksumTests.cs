using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Tests for the AccurateRip checksum consumer of RippingPipeline: it reads the same broadcast
/// as the encoders and must give the Domain checksum of the same PCM (ADR 003 section 7 step 4).
/// </summary>
public sealed class RippingPipelineChecksumTests
{
    private const int Sectors = 100;

    private readonly ISecureRipperService _ripper = Substitute.For<ISecureRipperService>();
    private readonly RippingPipeline _pipeline;
    private readonly IEncoder _encoder = Substitute.For<IEncoder>();
    private readonly IEncoderStream _stream = Substitute.For<IEncoderStream>();
    private readonly List<byte> _encoded = new();

    public RippingPipelineChecksumTests()
    {
        _pipeline = new RippingPipeline(_ripper, NullLogger<RippingPipeline>.Instance);
        _encoder.EncoderName.Returns("WAV");
        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(_stream));
        _stream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                lock (_encoded) _encoded.AddRange(call.ArgAt<ReadOnlyMemory<byte>>(0).ToArray());
                return Result.Success();
            });
        _stream.CompleteAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Checksum_ShouldEqualDomainChecksumOfTheSamePcm(bool first, bool last)
    {
        var track = Track.Create(3, 1000, 1000 + Sectors).Value;
        var pcm = Pcm(Sectors * CdAudio.BytesPerRawSector);
        // Uneven chunks, as an offset-corrected read yields (whole samples, not whole sectors)
        SetUpStream(pcm, 2352 * 7 + 4 * 101);

        var result = await _pipeline.RipAndEncodeTrackAsync(track, Outputs(), OffsetReadContext.None,
            new AccurateRipTrackPosition(first, last));

        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        result.Value.Checksum.Should().Be(Expected(pcm, first, last));
        _encoded.Should().Equal(pcm); // the encoder still receives every byte
    }

    [Fact]
    public void Checksum_ShouldDifferBetweenEdgeAndMiddleTracks()
    {
        // Guards the test above: the exclusions must actually change the result
        var pcm = Pcm(Sectors * CdAudio.BytesPerRawSector);
        Expected(pcm, true, true).Should().NotBe(Expected(pcm, false, false));
    }

    [Fact]
    public async Task Checksum_ShouldBeSkipped_WithoutPosition()
    {
        var track = Track.Create(1, 0, Sectors).Value;
        var pcm = Pcm(Sectors * CdAudio.BytesPerRawSector);
        SetUpStream(pcm, 26 * 2352);

        var result = await _pipeline.RipAndEncodeTrackAsync(track, Outputs(), OffsetReadContext.None, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Checksum.Should().BeNull();
        _encoded.Should().Equal(pcm);
    }

    [Fact]
    public async Task ShortStream_ShouldFailThePipeline_WhenChecksumIsComputed()
    {
        // The ripper yields exactly the TOC length, so an incomplete checksum is a bug: fail.
        var track = Track.Create(1, 0, Sectors).Value;
        SetUpStream(Pcm((Sectors - 1) * CdAudio.BytesPerRawSector), 26 * 2352);

        var result = await _pipeline.RipAndEncodeTrackAsync(track, Outputs(), OffsetReadContext.None,
            new AccurateRipTrackPosition(false, false));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        await _stream.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
    }

    private Dictionary<IEncoder, string> Outputs() => new() { [_encoder] = "out.wav" };

    private void SetUpStream(byte[] pcm, int chunkSize) =>
        _ripper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<OffsetReadContext>(),
                Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Chunks(pcm, chunkSize));

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> Chunks(byte[] data, int chunkSize)
    {
        for (int offset = 0; offset < data.Length; offset += chunkSize)
        {
            yield return data.AsMemory(offset, Math.Min(chunkSize, data.Length - offset));
            await Task.Yield();
        }
    }

    private static byte[] Pcm(int length)
    {
        var data = new byte[length];
        new Random(1234).NextBytes(data);
        return data;
    }

    private static AccurateRipTrackChecksum Expected(byte[] pcm, bool first, bool last)
    {
        var checksum = AccurateRipChecksum.Create(pcm.Length / 4, first, last).Value;
        checksum.Append(pcm).IsSuccess.Should().BeTrue();
        return checksum.GetResult().Value;
    }
}
