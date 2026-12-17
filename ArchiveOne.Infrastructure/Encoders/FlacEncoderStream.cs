using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Streaming FLAC encoder using external flac.exe process.
/// Allows encoding audio data in chunks as it becomes available.
/// </summary>
internal sealed class FlacEncoderStream : IEncoderStream
{
    private readonly string _flacExePath;
    private readonly string _outputPath;
    private readonly AudioFormat _format;
    private readonly long _totalBytes;
    private readonly FlacEncoderOptions _options;
    private readonly ILogger _logger;

    private Process? _process;
    private Stream? _stdin;
    private ProcessOutputPump? _outputPump;
    private long _writtenBytes;
    private bool _isDisposed;

    public FlacEncoderStream(
        string flacExePath,
        string outputPath,
        AudioFormat format,
        long totalBytes,
        FlacEncoderOptions options,
        ILogger logger)
    {
        _flacExePath = flacExePath;
        _outputPath = outputPath;
        _format = format;
        _totalBytes = totalBytes;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Initializes the flac.exe process and prepares for streaming.
    /// </summary>
    public async Task InitializeAsync(CancellationToken _ = default)
    {
        try
        {
            // Ensure directory exists
            var directory = Path.GetDirectoryName(_outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Build arguments
            var arguments = BuildFlacArguments();

            // Start flac.exe process
            var startInfo = new ProcessStartInfo
            {
                FileName = _flacExePath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = null, // Binary mode
                WorkingDirectory = directory ?? Environment.CurrentDirectory
            };

            _process = new Process { StartInfo = startInfo };
            _process.Start();

            // Drain stdout/stderr from the start so the encoder never blocks on a full pipe
            _outputPump = ProcessOutputPump.Start(_process, logger: _logger);

            _stdin = _process.StandardInput.BaseStream;
            _writtenBytes = 0;

            _logger.LogDebug("FLAC encoder stream initialized: {OutputPath}", _outputPath);

            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize FLAC encoder stream");
            throw;
        }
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
                "FlacEncoderStream has been disposed"));
        }

        if (_stdin == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "FlacEncoderStream not initialized"));
        }

        try
        {
            // Write audio data to flac.exe stdin
            await _stdin.WriteAsync(audioData, cancellationToken);
            // NOTE: Removed FlushAsync here to improve streaming performance
            // Data will be flushed when CompleteAsync is called

            _writtenBytes += audioData.Length;

            // Report progress
            progress?.Report(new EncodingProgress
            {
                EncoderName = "FLAC",
                ProcessedBytes = _writtenBytes,
                TotalBytes = _totalBytes,
                IsComplete = false
            });

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write to FLAC encoder stream");
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"FLAC stream write failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result> CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "FlacEncoderStream has been disposed"));
        }

        if (_process == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "FlacEncoderStream not initialized"));
        }

        try
        {
            // Close stdin to signal end of input
            if (_stdin != null)
            {
                await _stdin.FlushAsync(cancellationToken);
                _stdin.Close();
                _stdin = null;
            }

            // Wait for flac.exe to finish
            await _process.WaitForExitAsync(cancellationToken);
            if (_outputPump != null)
            {
                await _outputPump.WaitAsync(cancellationToken);
            }

            if (_process.ExitCode != 0)
            {
                var error = _outputPump?.GetStandardError() ?? string.Empty;
                _logger.LogError("FLAC encoding failed with exit code {ExitCode}: {Error}", 
                    _process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"FLAC encoding failed (exit code {_process.ExitCode}): {ProcessOutputPump.Tail(error)}"));
            }

            // Verify output file exists
            if (!File.Exists(_outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    "FLAC encoding completed but output file not found"));
            }

            var outputFileSize = new FileInfo(_outputPath).Length;
            _logger.LogInformation("FLAC encoding completed: {OutputPath} ({InputBytes} -> {OutputBytes} bytes)",
                _outputPath, _writtenBytes, outputFileSize);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to complete FLAC encoding");
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"FLAC encoding completion failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        try
        {
            if (_stdin != null)
            {
                await _stdin.DisposeAsync();
                _stdin = null;
            }

            if (_process != null)
            {
                if (!_process.HasExited)
                {
                    try
                    {
                        // Wait for graceful exit with timeout
                        var exitTask = _process.WaitForExitAsync();
                        var timeoutTask = Task.Delay(2000); // 2 second timeout
                        
                        if (await Task.WhenAny(exitTask, timeoutTask) == timeoutTask)
                        {
                            // Timeout - force kill
                            _logger.LogWarning("FLAC encoder process did not exit gracefully, forcing termination");
                            _process.Kill();
                            await _process.WaitForExitAsync();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // Process already exited
                    }
                }
                // Pipes close once the process has exited; do not wait forever if they do not
                if (_outputPump != null)
                {
                    try
                    {
                        await _outputPump.Completion.WaitAsync(TimeSpan.FromSeconds(2));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Encoder output pump did not finish");
                    }
                    _outputPump = null;
                }

                _process.Dispose();
                _process = null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error disposing FLAC encoder stream");
        }
    }

    /// <summary>
    /// Builds command line arguments for flac.exe.
    /// </summary>
    private string BuildFlacArguments()
    {
        var args = new StringBuilder();

        // Input format specification
        args.Append($"--endian=little ");
        args.Append($"--channels={_format.Channels} ");
        args.Append($"--bps={_format.BitsPerSample} ");
        args.Append($"--sample-rate={_format.SampleRate} ");
        args.Append($"--sign=signed ");

        // Compression level
        args.Append($"-{_options.CompressionLevel} ");

        // Verification
        if (_options.VerifyEncoding)
        {
            args.Append("--verify ");
        }

        // Silent mode
        args.Append("--silent ");

        // Force overwrite
        args.Append("--force ");

        // Output file
        args.Append($"-o \"{_outputPath}\" ");

        // Read from stdin
        args.Append("-");

        return args.ToString();
    }
}
