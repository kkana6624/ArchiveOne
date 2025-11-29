using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// WAV (RIFF WAVE PCM) encoder implementation.
/// Encodes raw PCM audio data to WAV format using standard libraries only.
/// </summary>
public sealed class WavEncoder : IEncoder
{
    private readonly ILogger<WavEncoder> _logger;

    public WavEncoder(ILogger<WavEncoder> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public string EncoderName => "WAV";

    /// <inheritdoc/>
    public string FileExtension => ".wav";

    /// <inheritdoc/>
    public async Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Starting WAV encoding to: {OutputPath}", outputPath);

            // Ensure directory exists
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var fileStream = new FileStream(
                outputPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920, // 80KB buffer
                useAsync: true);

            // Write WAV header
            var header = CreateWavHeader(format, audioData.Length);
            await fileStream.WriteAsync(header, cancellationToken);

            // Write audio data
            await fileStream.WriteAsync(audioData, cancellationToken);

            // Report completion
            progress?.Report(new EncodingProgress
            {
                EncoderName = EncoderName,
                ProcessedBytes = audioData.Length,
                TotalBytes = audioData.Length,
                IsComplete = true
            });

            _logger.LogInformation("WAV encoding completed: {OutputPath} ({Bytes} bytes)",
                outputPath, audioData.Length);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "WAV encoding failed: {OutputPath}", outputPath);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"WAV encoding failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogDebug("Initializing WAV encoder stream: {OutputPath}", outputPath);

            var stream = new WavEncoderStream(outputPath, format, totalBytes, _logger);
            await stream.InitializeAsync(cancellationToken);

            return Result<IEncoderStream>.Success(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize WAV encoder stream: {OutputPath}", outputPath);
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.EncoderInitializationFailed,
                $"Failed to initialize WAV encoder: {ex.Message}"));
        }
    }

    /// <summary>
    /// Creates a WAV (RIFF WAVE) header.
    /// </summary>
    /// <param name="format">Audio format specifications.</param>
    /// <param name="dataSize">Size of the audio data in bytes.</param>
    /// <returns>WAV header bytes (44 bytes).</returns>
    private static byte[] CreateWavHeader(AudioFormat format, int dataSize)
    {
        var header = new byte[44];
        var fileSize = dataSize + 36; // 36 = header size - 8 bytes

        // RIFF chunk descriptor
        WriteString(header, 0, "RIFF");
        WriteInt32(header, 4, fileSize);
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
        WriteInt32(header, 40, dataSize);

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
