using System.Buffers.Binary;
using System.Text;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// The location of the PCM samples inside a RIFF/WAVE file.
/// </summary>
/// <param name="Offset">Byte offset of the first sample from the start of the file.</param>
/// <param name="Length">Length of the <c>data</c> chunk payload in bytes.</param>
internal readonly record struct WavDataChunk(long Offset, long Length)
{
    /// <summary>Gets the number of stereo samples (sample frames).</summary>
    public long SampleCount => Length / CdAudio.BytesPerSample;
}

/// <summary>
/// Minimal RIFF/WAVE reader for tests: finds the <c>fmt </c> and <c>data</c> chunks of a
/// CD-DA WAV file (PCM, 16-bit, stereo, 44100 Hz). Chunks are walked in order; each chunk
/// payload with an odd size is followed by one pad byte (RIFF rule). Unknown chunks
/// (LIST, id3, etc.) are skipped.
/// </summary>
internal static class WavPcmReader
{
    private const int ChunkHeaderSize = 8;
    private const int PcmFormatTag = 1;
    private const int MinimumFmtSize = 16;

    /// <summary>
    /// Locates the PCM data of a CD-DA WAV stream.
    /// </summary>
    /// <param name="stream">A readable, seekable stream positioned anywhere.</param>
    /// <returns>The data chunk location.</returns>
    /// <exception cref="InvalidDataException">The stream is not a CD-DA PCM WAV file.</exception>
    public static WavDataChunk Locate(Stream stream)
    {
        stream.Position = 0;
        Span<byte> header = stackalloc byte[12];
        ReadExactly(stream, header, "RIFF header");

        if (Ascii(header[..4]) != "RIFF" || Ascii(header.Slice(8, 4)) != "WAVE")
        {
            throw new InvalidDataException("Not a RIFF/WAVE file.");
        }

        bool fmtSeen = false;
        Span<byte> chunkHeader = stackalloc byte[ChunkHeaderSize];

        while (stream.Position + ChunkHeaderSize <= stream.Length)
        {
            ReadExactly(stream, chunkHeader, "chunk header");
            string id = Ascii(chunkHeader[..4]);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..]);
            long payloadStart = stream.Position;

            if (payloadStart + size > stream.Length)
            {
                throw new InvalidDataException(
                    $"Chunk '{id}' declares {size} bytes but only {stream.Length - payloadStart} remain.");
            }

            if (id == "fmt ")
            {
                ValidateFormat(stream, size);
                fmtSeen = true;
            }
            else if (id == "data")
            {
                if (!fmtSeen)
                {
                    throw new InvalidDataException("The 'data' chunk comes before the 'fmt ' chunk.");
                }

                if (size % CdAudio.BytesPerSample != 0)
                {
                    throw new InvalidDataException(
                        $"The 'data' chunk is {size} bytes, not a whole number of {CdAudio.BytesPerSample}-byte samples.");
                }

                return new WavDataChunk(payloadStart, size);
            }

            // Skip the payload and its pad byte (chunks are word aligned).
            stream.Position = payloadStart + size + (size & 1);
        }

        throw new InvalidDataException(fmtSeen ? "No 'data' chunk found." : "No 'fmt ' chunk found.");
    }

    /// <summary>
    /// Locates the PCM data of a CD-DA WAV file.
    /// </summary>
    public static WavDataChunk Locate(string path)
    {
        using var stream = File.OpenRead(path);
        return Locate(stream);
    }

    private static void ValidateFormat(Stream stream, long size)
    {
        if (size < MinimumFmtSize)
        {
            throw new InvalidDataException($"The 'fmt ' chunk is {size} bytes; at least {MinimumFmtSize} are needed.");
        }

        Span<byte> fmt = stackalloc byte[MinimumFmtSize];
        ReadExactly(stream, fmt, "'fmt ' chunk");

        int formatTag = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt[2..]);
        int sampleRate = BinaryPrimitives.ReadInt32LittleEndian(fmt[4..]);
        int bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..]);

        if (formatTag != PcmFormatTag || channels != 2 || sampleRate != 44100 || bitsPerSample != 16)
        {
            throw new InvalidDataException(
                $"Expected PCM (format 1), 2 channels, 44100 Hz, 16-bit; got format {formatTag}, " +
                $"{channels} channels, {sampleRate} Hz, {bitsPerSample}-bit.");
        }
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer, string what)
    {
        try
        {
            stream.ReadExactly(buffer);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException($"The file ends inside the {what}.", ex);
        }
    }

    private static string Ascii(ReadOnlySpan<byte> bytes) => Encoding.ASCII.GetString(bytes);
}
