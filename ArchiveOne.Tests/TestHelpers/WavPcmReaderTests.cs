using System.Buffers.Binary;
using System.Text;
using FluentAssertions;

namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// Tests for the test-only WAV parser used by the EAC AccurateRip manual test.
/// </summary>
public sealed class WavPcmReaderTests
{
    [Fact]
    public void Locate_ShouldFindData_InCanonicalHeader()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("canonical.wav");
        File.WriteAllBytes(path, Riff(Fmt(), Chunk("data", Pcm(3))));

        var data = WavPcmReader.Locate(path);

        data.Offset.Should().Be(44);
        data.Length.Should().Be(12);
        data.SampleCount.Should().Be(3);
    }

    [Fact]
    public void Locate_ShouldSkipOddSizedChunkPadding_AndLongFmt()
    {
        // LIST with a 3-byte payload is followed by one pad byte; fmt has an 18-byte payload (cbSize).
        using var temp = new TempDirectory();
        string path = temp.Combine("extra.wav");
        byte[] pcm = Pcm(2);
        File.WriteAllBytes(path, Riff(Chunk("LIST", [1, 2, 3]), Fmt(extraBytes: 2), Chunk("data", pcm)));

        var data = WavPcmReader.Locate(path);

        // 12 RIFF + (8 + 3 + 1 pad) LIST + (8 + 18) fmt + 8 data header
        data.Offset.Should().Be(12 + 12 + 26 + 8);
        data.Length.Should().Be(pcm.Length);
        File.ReadAllBytes(path).AsSpan((int)data.Offset, (int)data.Length).ToArray().Should().Equal(pcm);
    }

    [Theory]
    [InlineData(3, 2, 44100, 16)] // not PCM
    [InlineData(1, 1, 44100, 16)] // mono
    [InlineData(1, 2, 48000, 16)] // 48 kHz
    [InlineData(1, 2, 44100, 24)] // 24-bit
    public void Locate_ShouldReject_NonCdDaFormat(int formatTag, int channels, int sampleRate, int bits)
    {
        byte[] bytes = Riff(Fmt(formatTag, channels, sampleRate, bits), Chunk("data", Pcm(1)));

        var act = () => WavPcmReader.Locate(new MemoryStream(bytes));

        act.Should().Throw<InvalidDataException>().WithMessage("*44100 Hz*");
    }

    [Fact]
    public void Locate_ShouldReject_MissingDataChunk_AndNonRiff()
    {
        var noData = () => WavPcmReader.Locate(new MemoryStream(Riff(Fmt())));
        var notRiff = () => WavPcmReader.Locate(new MemoryStream(Encoding.ASCII.GetBytes("RIFX0000WAVEfmt ")));

        noData.Should().Throw<InvalidDataException>().WithMessage("*'data'*");
        notRiff.Should().Throw<InvalidDataException>().WithMessage("Not a RIFF/WAVE file.");
    }

    private static byte[] Pcm(int samples) =>
        Enumerable.Range(0, samples * 4).Select(i => (byte)(i + 1)).ToArray();

    private static byte[] Fmt(int formatTag = 1, int channels = 2, int sampleRate = 44100, int bits = 16, int extraBytes = 0)
    {
        var payload = new byte[16 + extraBytes];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)formatTag);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(8), sampleRate * channels * bits / 8);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(12), (ushort)(channels * bits / 8));
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(14), (ushort)bits);
        return Chunk("fmt ", payload);
    }

    private static byte[] Chunk(string id, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length + (payload.Length & 1)];
        Encoding.ASCII.GetBytes(id, chunk);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] Riff(params byte[][] chunks)
    {
        byte[] body = chunks.SelectMany(c => c).ToArray();
        var file = new byte[12 + body.Length];
        Encoding.ASCII.GetBytes("RIFF", file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(4 + body.Length));
        Encoding.ASCII.GetBytes("WAVE", file.AsSpan(8));
        body.CopyTo(file, 12);
        return file;
    }
}
