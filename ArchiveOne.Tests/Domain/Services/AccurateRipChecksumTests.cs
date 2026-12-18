using System.Buffers.Binary;
using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for AccurateRipChecksum. All expected values are computed by hand from the
/// formulas in ADR 003 section 1.1 / 1.2 (closed-form sums over synthetic PCM).
/// </summary>
public sealed class AccurateRipChecksumTests
{
    [Fact]
    public void Constants_ShouldMatchFiveSectorsOfSamples()
    {
        AccurateRipChecksum.FirstTrackCheckFromSample.Should().Be(2940);
        AccurateRipChecksum.LastTrackExcludedSamples.Should().Be(2940);
    }

    [Fact]
    public void Create_ShouldFail_WhenSampleCountIsNotPositive()
    {
        var result = AccurateRipChecksum.Create(0, isFirstAudioTrack: false, isLastAudioTrack: false);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public void MiddleTrack_AllOnes_ShouldSumEveryMultiplier()
    {
        // Σ m for m = 1..N = N(N+1)/2 ; the high part is zero, so v1 == v2
        const int n = 10_000;

        var result = Compute(Repeat(1u, n), isFirst: false, isLast: false);

        result.V1.Should().Be(50_005_000u);
        result.V2.Should().Be(50_005_000u);
    }

    [Fact]
    public void FirstTrack_AllOnes_ShouldStartAtMultiplier2940()
    {
        // Σ m for m = 2940..N = N(N+1)/2 - 2939*2940/2
        const int n = 10_000;
        const uint expected = 50_005_000u - 4_320_330u;

        var result = Compute(Repeat(1u, n), isFirst: true, isLast: false);

        result.V1.Should().Be(expected);
        result.V2.Should().Be(expected);
    }

    [Fact]
    public void LastTrack_AllOnes_ShouldStopAtNMinus2940()
    {
        // Σ m for m = 1..(N-2940) = 7060*7061/2
        const int n = 10_000;
        const uint expected = 24_925_330u;

        var result = Compute(Repeat(1u, n), isFirst: false, isLast: true);

        result.V1.Should().Be(expected);
        result.V2.Should().Be(expected);
    }

    [Fact]
    public void SingleTrackDisc_AllOnes_ShouldApplyBothExclusions()
    {
        // Σ m for m = 2940..7060 = (7060*7061 - 2939*2940) / 2
        const int n = 10_000;
        const uint expected = 24_925_330u - 4_320_330u;

        var result = Compute(Repeat(1u, n), isFirst: true, isLast: true);

        result.V1.Should().Be(expected);
        result.V2.Should().Be(expected);
    }

    [Theory]
    [InlineData(2939, 0u)]
    [InlineData(2940, 2940u)]
    public void FirstTrack_ExclusionBoundary(int position, uint expected)
    {
        var samples = new uint[10_000];
        samples[position - 1] = 1;

        var result = Compute(samples, isFirst: true, isLast: false);

        result.V1.Should().Be(expected);
        result.V2.Should().Be(expected);
    }

    [Theory]
    [InlineData(10_000 - 2940, 10_000u - 2940u)]
    [InlineData(10_000 - 2939, 0u)]
    public void LastTrack_ExclusionBoundary(int position, uint expected)
    {
        var samples = new uint[10_000];
        samples[position - 1] = 1;

        var result = Compute(samples, isFirst: false, isLast: true);

        result.V1.Should().Be(expected);
        result.V2.Should().Be(expected);
    }

    [Fact]
    public void SingleNonZeroSample_ShouldBeMultipliedByItsOneBasedPosition()
    {
        var samples = new uint[100];
        samples[41] = 3; // m = 42

        var result = Compute(samples, isFirst: false, isLast: false);

        result.V1.Should().Be(126u);
        result.V2.Should().Be(126u);
    }

    [Fact]
    public void Sample_ShouldBeLittleEndianWithLeftInLowHalf()
    {
        // bytes 01 02 03 04 -> 0x04030201 ; m = 1
        var checksum = AccurateRipChecksum.Create(1, false, false).Value;

        checksum.Append(new byte[] { 0x01, 0x02, 0x03, 0x04 }).IsSuccess.Should().BeTrue();

        var result = checksum.GetResult();
        result.IsSuccess.Should().BeTrue();
        result.Value.V1.Should().Be(0x04030201u);
    }

    [Fact]
    public void V1_ShouldWrapModulo2Pow32()
    {
        // Σ m for m = 1..100000 = 5_000_050_000 ; minus 2^32 = 705_082_704
        var result = Compute(Repeat(1u, 100_000), isFirst: false, isLast: false);

        result.V1.Should().Be(705_082_704u);
        result.V2.Should().Be(705_082_704u);
    }

    [Fact]
    public void V2_ShouldAddHighPartOfProduct()
    {
        // 0x80000000 * 2 = 2^32 -> lo = 0, hi = 1
        var samples = new uint[2];
        samples[1] = 0x8000_0000u;

        var result = Compute(samples, isFirst: false, isLast: false);

        result.V1.Should().Be(0u);
        result.V2.Should().Be(1u);
    }

    [Fact]
    public void V2_MaxSamples_ShouldWrapBothParts()
    {
        // s = 0xFFFFFFFF, m = 1..3: lo = 2^32 - m, hi = m - 1, lo + hi = 0xFFFFFFFF
        // v1 = -(1+2+3) mod 2^32 ; v2 = 3 * 0xFFFFFFFF mod 2^32
        var result = Compute(Repeat(0xFFFF_FFFFu, 3), isFirst: false, isLast: false);

        result.V1.Should().Be(0xFFFF_FFFAu);
        result.V2.Should().Be(0xFFFF_FFFDu);
    }

    [Fact]
    public void V2_LargeMultiplier_ShouldIncludeHighPart()
    {
        // s = 0xFFFFFFFF at m = 100000: lo = 2^32 - 100000, hi = 99999
        var samples = new uint[100_000];
        samples[^1] = 0xFFFF_FFFFu;

        var result = Compute(samples, isFirst: false, isLast: false);

        result.V1.Should().Be(4_294_867_296u);
        result.V2.Should().Be(0xFFFF_FFFFu);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1000)]
    [InlineData(CdAudio.BytesPerRawSector)]
    [InlineData(3 * CdAudio.BytesPerRawSector + 8)]
    public void ChunkedFeeding_ShouldEqualOneShot(int chunkBytes)
    {
        const int n = 3 * CdAudio.SamplesPerSector * 5 + 123;
        var samples = Pseudorandom(n);
        var bytes = ToBytes(samples);

        var oneShot = Compute(samples, isFirst: true, isLast: true);

        var checksum = AccurateRipChecksum.Create(n, true, true).Value;
        for (int offset = 0; offset < bytes.Length; offset += chunkBytes)
        {
            var length = Math.Min(chunkBytes, bytes.Length - offset);
            checksum.Append(bytes.AsSpan(offset, length)).IsSuccess.Should().BeTrue();
        }

        var chunked = checksum.GetResult();
        chunked.IsSuccess.Should().BeTrue();
        chunked.Value.Should().Be(oneShot);
    }

    [Fact]
    public void Append_ShouldFail_WhenNotFourByteAligned()
    {
        var checksum = AccurateRipChecksum.Create(2, false, false).Value;

        var result = checksum.Append(new byte[3]);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        checksum.SamplesProcessed.Should().Be(0);
    }

    [Fact]
    public void Append_ShouldFail_WhenExceedingTotalSamples()
    {
        var checksum = AccurateRipChecksum.Create(2, false, false).Value;
        checksum.Append(new byte[4]).IsSuccess.Should().BeTrue();

        var result = checksum.Append(new byte[8]);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        checksum.SamplesProcessed.Should().Be(1);
    }

    [Fact]
    public void GetResult_ShouldFail_BeforeAllSamplesAreFed()
    {
        var checksum = AccurateRipChecksum.Create(2, false, false).Value;
        checksum.Append(new byte[4]).IsSuccess.Should().BeTrue();

        checksum.IsComplete.Should().BeFalse();
        var result = checksum.GetResult();

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public void Append_EmptyChunk_ShouldSucceed()
    {
        var checksum = AccurateRipChecksum.Create(1, false, false).Value;

        checksum.Append(ReadOnlySpan<byte>.Empty).IsSuccess.Should().BeTrue();
        checksum.SamplesProcessed.Should().Be(0);
    }

    private static AccurateRipTrackChecksum Compute(uint[] samples, bool isFirst, bool isLast)
    {
        var created = AccurateRipChecksum.Create(samples.Length, isFirst, isLast);
        created.IsSuccess.Should().BeTrue();
        var checksum = created.Value;

        checksum.Append(ToBytes(samples)).IsSuccess.Should().BeTrue();
        checksum.IsComplete.Should().BeTrue();

        var result = checksum.GetResult();
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private static uint[] Repeat(uint value, int count) => Enumerable.Repeat(value, count).ToArray();

    private static uint[] Pseudorandom(int count)
    {
        var random = new Random(20641);
        var samples = new uint[count];
        for (int i = 0; i < count; i++)
        {
            samples[i] = (uint)random.NextInt64(0, 1L << 32);
        }
        return samples;
    }

    private static byte[] ToBytes(uint[] samples)
    {
        var bytes = new byte[samples.Length * 4];
        for (int i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), samples[i]);
        }
        return bytes;
    }
}
