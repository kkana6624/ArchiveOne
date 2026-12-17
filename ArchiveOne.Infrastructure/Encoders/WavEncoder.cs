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
            var header = WavHeader.Create(format, audioData.Length);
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
        WavEncoderStream? stream = null;
        try
        {
            _logger.LogDebug("Initializing WAV encoder stream: {OutputPath}", outputPath);

            stream = new WavEncoderStream(outputPath, format, totalBytes, _logger);
            await stream.InitializeAsync(cancellationToken);

            return Result<IEncoderStream>.Success(stream);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (stream != null)
            {
                await stream.DisposeAsync();
            }
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.OperationCancelled,
                "WAV encoder initialization cancelled"));
        }
        catch (Exception ex)
        {
            if (stream != null)
            {
                // Releases the output file opened before the failure.
                await stream.DisposeAsync();
            }
            _logger.LogError(ex, "Failed to initialize WAV encoder stream: {OutputPath}", outputPath);
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.EncoderInitializationFailed,
                $"Failed to initialize WAV encoder: {ex.Message}"));
        }
    }
}
