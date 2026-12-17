using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Builds the canonical 44-byte RIFF WAVE header for PCM audio.
/// Shared by <see cref="WavEncoder"/> and <see cref="WavEncoderStream"/>.
/// </summary>
internal static class WavHeader
{
    /// <summary>
    /// Size of the header in bytes.
    /// </summary>
    public const int Size = 44;

    /// <summary>
    /// Creates a WAV header for the given format and data size.
    /// </summary>
    /// <param name="format">Audio format specifications.</param>
    /// <param name="dataSize">Size of the audio data in bytes.</param>
    /// <returns>WAV header bytes (44 bytes).</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="dataSize"/> does not fit the 32-bit data chunk size (2GB WAV limit).
    /// </exception>
    public static byte[] Create(AudioFormat format, long dataSize)
    {
        var header = new byte[Size];

        // Ensure dataSize fits in 32-bit integer
        if (dataSize > int.MaxValue)
        {
            throw new ArgumentException($"Data size {dataSize} exceeds WAV format limit (2GB)", nameof(dataSize));
        }

        var fileSizeMinusEight = (int)(dataSize + 36); // 36 = header size - 8 bytes

        // RIFF chunk descriptor
        WriteString(header, 0, "RIFF");
        WriteInt32(header, 4, fileSizeMinusEight);
        WriteString(header, 8, "WAVE");

        // fmt sub-chunk
        WriteString(header, 12, "fmt ");
        WriteInt32(header, 16, 16); // fmt chunk size (PCM = 16)
        WriteInt16(header, 20, 1);  // Audio format (1 = PCM)
        WriteInt16(header, 22, (short)format.Channels);
        WriteInt32(header, 24, format.SampleRate);
        WriteInt32(header, 28, format.ByteRate);
        WriteInt16(header, 32, (short)format.BlockAlign);
        WriteInt16(header, 34, (short)format.BitsPerSample);

        // data sub-chunk
        WriteString(header, 36, "data");
        WriteInt32(header, 40, (int)dataSize);

        return header;
    }

    private static void WriteString(byte[] buffer, int offset, string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            buffer[offset + i] = (byte)value[i];
        }
    }

    private static void WriteInt16(byte[] buffer, int offset, short value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    private static void WriteInt32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }
}
