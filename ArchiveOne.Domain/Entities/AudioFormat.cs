namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents audio format specifications for encoding.
/// </summary>
public readonly record struct AudioFormat
{
    /// <summary>
    /// Sample rate in Hz (e.g., 44100 for CD audio).
    /// </summary>
    public required int SampleRate { get; init; }

    /// <summary>
    /// Number of audio channels (e.g., 2 for stereo).
    /// </summary>
    public required int Channels { get; init; }

    /// <summary>
    /// Bits per sample (e.g., 16 for CD audio).
    /// </summary>
    public required int BitsPerSample { get; init; }

    /// <summary>
    /// Creates a standard CD audio format specification.
    /// </summary>
    public static AudioFormat CdAudio => new()
    {
        SampleRate = 44100,
        Channels = 2,
        BitsPerSample = 16
    };

    /// <summary>
    /// Calculates the byte rate (bytes per second).
    /// </summary>
    public int ByteRate => SampleRate * Channels * (BitsPerSample / 8);

    /// <summary>
    /// Calculates the block align (bytes per sample frame).
    /// </summary>
    public int BlockAlign => Channels * (BitsPerSample / 8);
}
