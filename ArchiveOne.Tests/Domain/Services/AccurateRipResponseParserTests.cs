using System.Buffers.Binary;
using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for AccurateRipResponseParser (dBAR file layout, ADR 003 section 1.6).
/// </summary>
public sealed class AccurateRipResponseParserTests
{
    [Fact]
    public void Parse_ShouldReadSingleChunk()
    {
        byte[] bytes =
        [
            // header: trackCount 2, id1 0x00001d4c, id2 0x0000639d, cddb 0x10003503 (little-endian)
            0x02,
            0x4c, 0x1d, 0x00, 0x00,
            0x9d, 0x63, 0x00, 0x00,
            0x03, 0x35, 0x00, 0x10,
            // track 1: confidence 5, crc 0x11223344, crc450 0xaabbccdd
            0x05, 0x44, 0x33, 0x22, 0x11, 0xdd, 0xcc, 0xbb, 0xaa,
            // track 2: confidence 200, crc 0xffffffff, crc450 0
            0xc8, 0xff, 0xff, 0xff, 0xff, 0x00, 0x00, 0x00, 0x00,
        ];

        var result = AccurateRipResponseParser.Parse(bytes);

        result.IsSuccess.Should().BeTrue();
        var chunk = result.Value.Chunks.Should().ContainSingle().Subject;
        chunk.TrackCount.Should().Be(2);
        chunk.Id1.Should().Be(0x00001d4cu);
        chunk.Id2.Should().Be(0x0000639du);
        chunk.CddbId.Should().Be(0x10003503u);
        chunk.Tracks.Should().Equal(
            new AccurateRipTrackEntry(5, 0x11223344u, 0xaabbccddu),
            new AccurateRipTrackEntry(200, 0xffffffffu, 0u));
    }

    [Fact]
    public void Parse_ShouldReadMultipleChunksUntilEnd()
    {
        var bytes = AccurateRipTestData.Response(
            AccurateRipTestData.Chunk(1, 1, 2, 3, (1, 0x10u, 0x20u)),
            AccurateRipTestData.Chunk(1, 1, 2, 3, (7, 0x30u, 0x40u)),
            AccurateRipTestData.Chunk(2, 9, 9, 9, (2, 0x50u, 0x60u), (3, 0x70u, 0x80u)));

        var result = AccurateRipResponseParser.Parse(bytes);

        result.IsSuccess.Should().BeTrue();
        result.Value.Chunks.Should().HaveCount(3);
        result.Value.Chunks[1].Tracks.Should().Equal(new AccurateRipTrackEntry(7, 0x30u, 0x40u));
        result.Value.Chunks[2].Tracks.Should().HaveCount(2);
        result.Value.Chunks[2].Id1.Should().Be(9u);
    }

    [Fact]
    public void Parse_ShouldFail_WhenInputIsEmpty()
    {
        var result = AccurateRipResponseParser.Parse(ReadOnlySpan<byte>.Empty);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipInvalidResponse);
    }

    [Fact]
    public void Parse_ShouldFail_WhenHeaderIsTruncated()
    {
        var bytes = AccurateRipTestData.Response(AccurateRipTestData.Chunk(1, 1, 2, 3, (1, 0x10u, 0x20u)));

        var result = AccurateRipResponseParser.Parse(bytes.AsSpan(0, 12));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipInvalidResponse);
    }

    [Fact]
    public void Parse_ShouldFail_WhenTrackEntriesAreTruncated()
    {
        var bytes = AccurateRipTestData.Response(
            AccurateRipTestData.Chunk(1, 1, 2, 3, (1, 0x10u, 0x20u)),
            AccurateRipTestData.Chunk(2, 1, 2, 3, (1, 0x10u, 0x20u), (1, 0x10u, 0x20u)));

        var result = AccurateRipResponseParser.Parse(bytes.AsSpan(0, bytes.Length - 1));

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipInvalidResponse);
    }
}

/// <summary>
/// Builds dBAR byte arrays for tests: header (u8 count, u32 id1, u32 id2, u32 cddb) followed by
/// count x (u8 confidence, u32 crc, u32 crc450), little-endian and packed.
/// </summary>
internal static class AccurateRipTestData
{
    public static byte[] Chunk(int trackCount, uint id1, uint id2, uint cddb,
        params (int Confidence, uint Crc, uint Crc450)[] tracks)
    {
        var bytes = new List<byte> { (byte)trackCount };
        bytes.AddRange(LittleEndian(id1));
        bytes.AddRange(LittleEndian(id2));
        bytes.AddRange(LittleEndian(cddb));
        foreach (var (confidence, crc, crc450) in tracks)
        {
            bytes.Add((byte)confidence);
            bytes.AddRange(LittleEndian(crc));
            bytes.AddRange(LittleEndian(crc450));
        }
        return bytes.ToArray();
    }

    private static byte[] LittleEndian(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    public static byte[] Response(params byte[][] chunks) => chunks.SelectMany(c => c).ToArray();
}
