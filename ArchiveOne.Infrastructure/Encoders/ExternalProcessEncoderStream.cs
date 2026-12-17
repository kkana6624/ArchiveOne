using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Streaming encoder backed by an external encoder process (lame.exe, flac.exe).
/// PCM chunks are written to the process's standard input as they become available;
/// standard output and standard error are drained from the start so the encoder
/// never blocks on a full pipe.
/// </summary>
internal sealed class ExternalProcessEncoderStream : IEncoderStream
{
    private readonly string _encoderName;
    private readonly string _executablePath;
    private readonly string _arguments;
    private readonly string _outputPath;
    private readonly long _totalBytes;
    private readonly bool _flushAfterEachWrite;
    private readonly ILogger _logger;

    private Process? _process;
    private Stream? _stdin;
    private ProcessOutputPump? _outputPump;
    private long _writtenBytes;
    private bool _isDisposed;

    /// <param name="encoderName">Encoder name used in progress reports and messages ("MP3", "FLAC").</param>
    /// <param name="executablePath">Path of the encoder executable.</param>
    /// <param name="arguments">Command line arguments, reading PCM from standard input.</param>
    /// <param name="outputPath">The file the encoder writes.</param>
    /// <param name="totalBytes">Expected number of PCM bytes (for progress).</param>
    /// <param name="flushAfterEachWrite">Whether to flush standard input after every chunk.</param>
    /// <param name="logger">The logger.</param>
    public ExternalProcessEncoderStream(
        string encoderName,
        string executablePath,
        string arguments,
        string outputPath,
        long totalBytes,
        bool flushAfterEachWrite,
        ILogger logger)
    {
        _encoderName = encoderName;
        _executablePath = executablePath;
        _arguments = arguments;
        _outputPath = outputPath;
        _totalBytes = totalBytes;
        _flushAfterEachWrite = flushAfterEachWrite;
        _logger = logger;
    }

    /// <summary>
    /// Starts the encoder process and prepares for streaming.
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

            var startInfo = new ProcessStartInfo
            {
                FileName = _executablePath,
                Arguments = _arguments,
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

            _logger.LogDebug("{Encoder} encoder stream initialized: {OutputPath}", _encoderName, _outputPath);

            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize {Encoder} encoder stream", _encoderName);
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
                $"{_encoderName} encoder stream has been disposed"));
        }

        if (_stdin == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{_encoderName} encoder stream not initialized"));
        }

        try
        {
            await _stdin.WriteAsync(audioData, cancellationToken);
            if (_flushAfterEachWrite)
            {
                await _stdin.FlushAsync(cancellationToken);
            }
            // Otherwise data is flushed when CompleteAsync is called

            _writtenBytes += audioData.Length;

            progress?.Report(new EncodingProgress
            {
                EncoderName = _encoderName,
                ProcessedBytes = _writtenBytes,
                TotalBytes = _totalBytes,
                IsComplete = false
            });

            return Result.Success();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result.Failure(new Error(
                ErrorCodes.OperationCancelled,
                $"{_encoderName} encoding cancelled"));
        }
        catch (Exception ex)
        {
            // A broken pipe usually means the encoder exited early; report why.
            var earlyExit = ex is IOException && _process != null
                ? await EncoderProcess.DescribeEarlyExitAsync(_process, _outputPump)
                : null;
            _logger.LogError(ex, "Failed to write to {Encoder} encoder stream: {Error}",
                _encoderName, earlyExit ?? ex.Message);
            return Result.Failure(new Error(
                ErrorCodes.EncodingWriteFailed,
                $"{_encoderName} stream write failed: {earlyExit ?? ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result> CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{_encoderName} encoder stream has been disposed"));
        }

        if (_process == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{_encoderName} encoder stream not initialized"));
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

            // Wait for the encoder to finish
            await _process.WaitForExitAsync(cancellationToken);
            if (_outputPump != null)
            {
                await _outputPump.WaitAsync(cancellationToken);
            }

            if (_process.ExitCode != 0)
            {
                var error = _outputPump?.GetStandardError() ?? string.Empty;
                _logger.LogError("{Encoder} encoding failed with exit code {ExitCode}: {Error}",
                    _encoderName, _process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{_encoderName} encoding failed (exit code {_process.ExitCode}): {ProcessOutputPump.Tail(error)}"));
            }

            if (!File.Exists(_outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{_encoderName} encoding completed but output file not found"));
            }

            var outputFileSize = new FileInfo(_outputPath).Length;
            _logger.LogInformation("{Encoder} encoding completed: {OutputPath} ({InputBytes} -> {OutputBytes} bytes)",
                _encoderName, _outputPath, _writtenBytes, outputFileSize);

            return Result.Success();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result.Failure(new Error(
                ErrorCodes.OperationCancelled,
                $"{_encoderName} encoding cancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to complete {Encoder} encoding", _encoderName);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{_encoderName} encoding completion failed: {ex.Message}"));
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

        // Each step is isolated so that a failure (e.g. a broken pipe while closing stdin)
        // never skips terminating and releasing the process.
        if (_stdin != null)
        {
            try
            {
                await _stdin.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error closing {Encoder} encoder standard input", _encoderName);
            }
            _stdin = null;
        }

        if (_process == null)
        {
            return;
        }

        try
        {
            if (IsRunning(_process))
            {
                // Standard input is closed, so give the encoder a moment to finish on its own
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await _process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("{Encoder} encoder process did not exit gracefully, forcing termination",
                        _encoderName);
                    await EncoderProcess.KillAsync(_process, _logger, _encoderName);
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
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error disposing {Encoder} encoder stream", _encoderName);
        }
        finally
        {
            _outputPump = null;
            _process.Dispose();
            _process = null;
        }
    }

    private static bool IsRunning(Process process)
    {
        try
        {
            return !process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return false; // Never started
        }
    }
}
