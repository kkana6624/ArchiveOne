using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for audio encoders.
/// Implementations can encode to various formats (WAV, FLAC, MP3, AAC, etc.).
/// </summary>
public interface IEncoder
{
    /// <summary>
    /// Gets the name of the encoder (e.g., "WAV", "FLAC", "MP3").
    /// </summary>
    string EncoderName { get; }

    /// <summary>
    /// Gets the file extension for this encoder (e.g., ".wav", ".flac", ".mp3").
    /// </summary>
    string FileExtension { get; }

    /// <summary>
    /// Encodes audio data to a file.
    /// </summary>
    /// <param name="audioData">Raw PCM audio data (16-bit stereo, 44.1kHz).</param>
    /// <param name="outputPath">Path to the output file.</param>
    /// <param name="format">Audio format specifications.</param>
    /// <param name="progress">Progress reporter for encoding operation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result indicating success or failure.</returns>
    Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins streaming encoding operation.
    /// Allows processing audio data in chunks as it becomes available.
    /// </summary>
    /// <param name="outputPath">Path to the output file.</param>
    /// <param name="format">Audio format specifications.</param>
    /// <param name="totalBytes">Total number of bytes to be encoded.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing an encoder stream context.</returns>
    Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Represents an active streaming encoding session.
/// </summary>
public interface IEncoderStream : IAsyncDisposable
{
    /// <summary>
    /// Writes a chunk of audio data to the encoder stream.
    /// </summary>
    /// <param name="audioData">Audio data chunk.</param>
    /// <param name="progress">Progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result indicating success or failure.</returns>
    Task<Result> WriteAsync(
        ReadOnlyMemory<byte> audioData,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes the encoding operation and finalizes the file.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result indicating success or failure.</returns>
    Task<Result> CompleteAsync(CancellationToken cancellationToken = default);
}
