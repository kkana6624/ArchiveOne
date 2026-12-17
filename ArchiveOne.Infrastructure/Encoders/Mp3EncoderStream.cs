using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Streaming MP3 encoder using external lame.exe process.
/// Allows encoding audio data in chunks as it becomes available.
/// </summary>
internal sealed class Mp3EncoderStream : IEncoderStream
{
    private readonly string _lameExePath;
    private readonly string _outputPath;
    private readonly AudioFormat _format;
    private readonly long _totalBytes;
    private readonly Mp3EncoderOptions _options;
    private readonly ILogger _logger;

    private Process? _process;
    private Stream? _stdin;
    private ProcessOutputPump? _outputPump;
    private long _writtenBytes;
    private bool _isDisposed;

    public Mp3EncoderStream(
        string lameExePath,
        string outputPath,
        AudioFormat format,
        long totalBytes,
        Mp3EncoderOptions options,
        ILogger logger)
    {
        _lameExePath = lameExePath;
        _outputPath = outputPath;
        _format = format;
        _totalBytes = totalBytes;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Initializes the lame.exe process and prepares for streaming.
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
            var arguments = BuildLameArguments();

            // Start lame.exe process
            var startInfo = new ProcessStartInfo
            {
                FileName = _lameExePath,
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

            _logger.LogDebug("MP3 encoder stream initialized: {OutputPath}", _outputPath);

            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize MP3 encoder stream");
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
                "Mp3EncoderStream has been disposed"));
        }

        if (_stdin == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Mp3EncoderStream not initialized"));
        }

        try
        {
            // Write audio data to lame.exe stdin
            await _stdin.WriteAsync(audioData, cancellationToken);
            await _stdin.FlushAsync(cancellationToken);

            _writtenBytes += audioData.Length;

            // Report progress
            progress?.Report(new EncodingProgress
            {
                EncoderName = "MP3",
                ProcessedBytes = _writtenBytes,
                TotalBytes = _totalBytes,
                IsComplete = false
            });

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write to MP3 encoder stream");
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"MP3 stream write failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result> CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Mp3EncoderStream has been disposed"));
        }

        if (_process == null)
        {
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                "Mp3EncoderStream not initialized"));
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

            // Wait for lame.exe to finish
            await _process.WaitForExitAsync(cancellationToken);
            if (_outputPump != null)
            {
                await _outputPump.WaitAsync(cancellationToken);
            }

            if (_process.ExitCode != 0)
            {
                var error = _outputPump?.GetStandardError() ?? string.Empty;
                _logger.LogError("MP3 encoding failed with exit code {ExitCode}: {Error}", 
                    _process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"MP3 encoding failed (exit code {_process.ExitCode}): {ProcessOutputPump.Tail(error)}"));
            }

            // Verify output file exists
            if (!File.Exists(_outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    "MP3 encoding completed but output file not found"));
            }

            var outputFileSize = new FileInfo(_outputPath).Length;
            _logger.LogInformation("MP3 encoding completed: {OutputPath} ({InputBytes} -> {OutputBytes} bytes)",
                _outputPath, _writtenBytes, outputFileSize);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to complete MP3 encoding");
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"MP3 encoding completion failed: {ex.Message}"));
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
                            _logger.LogWarning("MP3 encoder process did not exit gracefully, forcing termination");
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
            _logger.LogWarning(ex, "Error disposing MP3 encoder stream");
        }
    }

    /// <summary>
    /// Builds command line arguments for lame.exe.
    /// </summary>
    private string BuildLameArguments()
    {
        var args = new StringBuilder();

        // Input format specification
        args.Append("-r "); // Raw PCM input
        args.Append("-s 44.1 "); // Sample rate
        args.Append("--bitwidth 16 "); // 16-bit samples
        args.Append("--signed "); // Signed samples
        args.Append("--little-endian "); // Little-endian byte order

        // Quality and bitrate
        switch (_options.Mode)
        {
            case Mp3EncodingMode.CBR:
                args.Append($"-b {_options.Bitrate} ");
                args.Append("--cbr ");
                break;
            
            case Mp3EncodingMode.VBR:
                args.Append($"-V {_options.VbrQuality} ");
                break;
            
            case Mp3EncodingMode.ABR:
                args.Append($"--abr {_options.Bitrate} ");
                break;
        }

        // Quality preset
        if (_options.UsePreset)
        {
            args.Append("--preset standard ");
        }

        // Silent mode
        args.Append("--silent ");

        // Input from stdin
        args.Append("- ");

        // Output file
        args.Append($"\"{_outputPath}\"");

        return args.ToString();
    }
}
