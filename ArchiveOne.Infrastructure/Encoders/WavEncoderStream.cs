using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Streaming WAV encoder implementation.
/// Supports writing audio data in chunks as it becomes available.
/// </summary>
internal sealed class WavEncoderStream : IEncoderStream
{
    private readonly string _outputPath;
    private readonly AudioFormat _format;
    private readonly long _totalBytes;
    private readonly ILogger _logger;

    private FileStream? _fileStream;
    private long _writtenBytes;
    private bool _isCompleted;
    private bool _isDisposed;

    public WavEncoderStream(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        ILogger logger)
    {
        _outputPath = outputPath ?? throw new ArgumentNullException(nameof(outputPath));
        _format = format;
        _totalBytes = totalBytes;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Initializes the encoder stream by creating the file and writing a placeholder header.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(WavEncoderStream));
        }

        // Ensure directory exists
        var directory = Path.GetDirectoryName(_outputPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Create file stream
        _fileStream = new FileStream(
            _outputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920, // 80KB buffer
            useAsync: true);

        // Write placeholder header (will be updated in CompleteAsync)
        var placeholderHeader = CreateWavHeader(_format, _totalBytes);
        await _fileStream.WriteAsync(placeholderHeader, cancellationToken);

        _logger.LogDebug("WAV encoder stream initialized: {OutputPath} (Expected: {TotalBytes} bytes)",
            _outputPath, _totalBytes);
    }

    /// <inheritdoc/>
    public async Task<Result> WriteAsync(
        ReadOnlyMemory<byte> audioData,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Encoder stream has been disposed"));
        }

        if (_isCompleted)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Encoder stream has already been completed"));
        }

        if (_fileStream == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Encoder stream not initialized"));
        }

        try
        {
            await _fileStream.WriteAsync(audioData, cancellationToken);
            _writtenBytes += audioData.Length;

            // Report progress
            progress?.Report(new EncodingProgress
            {
                EncoderName = "WAV",
                ProcessedBytes = _writtenBytes,
                TotalBytes = _totalBytes,
                IsComplete = false
            });

            _logger.LogTrace("WAV encoder wrote {Bytes} bytes ({Written}/{Total})",
                audioData.Length, _writtenBytes, _totalBytes);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "WAV encoder write failed");
            return Result.Failure(new Error(
                ErrorCodes.EncodingWriteFailed,
                $"Write failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result> CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Encoder stream has been disposed"));
        }

        if (_isCompleted)
        {
            return Result.Success(); // Already completed
        }

        if (_fileStream == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Encoder stream not initialized"));
        }

        try
        {
            // Flush all pending writes
            await _fileStream.FlushAsync(cancellationToken);

            _logger.LogDebug("WAV encoder: Data written = {ProcessedBytes} bytes, Expected = {TotalBytes} bytes",
                _writtenBytes, _totalBytes);

            // Verify data size matches expectation
            if (_writtenBytes != _totalBytes)
            {
                _logger.LogWarning(
                    "WAV encoder: Written bytes ({Written}) does not match expected ({Expected})",
                    _writtenBytes, _totalBytes);
            }

            // Update header with actual data size
            await UpdateWavHeaderAsync(_format, _writtenBytes, cancellationToken);

            // Flush header update
            await _fileStream.FlushAsync(cancellationToken);

            _isCompleted = true;

            _logger.LogInformation(
                "WAV encoding completed: {OutputPath} ({Bytes} bytes written)",
                _outputPath, _writtenBytes);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "WAV encoder completion failed");
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"Completion failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        if (_fileStream != null)
        {
            try
            {
                if (!_isCompleted)
                {
                    _logger.LogWarning(
                        "WAV encoder stream disposed without completion: {OutputPath}",
                        _outputPath);
                }

                await _fileStream.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error disposing WAV encoder stream");
            }
            finally
            {
                _fileStream = null;
            }
        }

        _isDisposed = true;
    }

    /// <summary>
    /// Updates the WAV header with the actual data size.
    /// </summary>
    private async Task UpdateWavHeaderAsync(
        AudioFormat format,
        long actualDataSize,
        CancellationToken cancellationToken)
    {
        if (_fileStream == null)
        {
            return;
        }

        _logger.LogDebug("Updating WAV header: seeking to beginning");

        // Seek to the beginning of the file
        _fileStream.Seek(0, SeekOrigin.Begin);

        // Create updated header
        var header = CreateWavHeader(format, actualDataSize);
        
        // Write updated header
        await _fileStream.WriteAsync(header, cancellationToken);

        _logger.LogInformation(
            "WAV header updated: DataSize={DataSize}, FileSize={FileSize}, " +
            "SampleRate={SampleRate}, Channels={Channels}, BitsPerSample={BitsPerSample}, " +
            "ByteRate={ByteRate}, BlockAlign={BlockAlign}",
            actualDataSize,
            actualDataSize + 36,
            format.SampleRate,
            format.Channels,
            format.BitsPerSample,
            format.ByteRate,
            format.BlockAlign);

        // Seek to end to prevent accidental overwrites
        _fileStream.Seek(0, SeekOrigin.End);
    }

    /// <summary>
    /// Creates a WAV header with the specified data size.
    /// </summary>
    private static byte[] CreateWavHeader(AudioFormat format, long dataSize)
    {
        var header = new byte[44];
        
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
