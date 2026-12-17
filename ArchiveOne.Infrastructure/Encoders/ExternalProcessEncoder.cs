using System.Diagnostics;
using System.Text;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Base class for encoders that use an external executable process.
/// </summary>
public abstract class ExternalProcessEncoder : IEncoder
{
    private readonly ILogger _logger;
    protected readonly string _executablePath;

    protected ExternalProcessEncoder(ILogger logger, string executableName)
        : this(logger, executableName, executablePath: null)
    {
    }

    /// <summary>
    /// Creates the encoder with an explicit executable path (null searches for <paramref name="executableName"/>).
    /// </summary>
    private protected ExternalProcessEncoder(ILogger logger, string executableName, string? executablePath)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _executablePath = executablePath ?? FindExecutable(executableName);

        if (string.IsNullOrEmpty(_executablePath))
        {
             throw new FileNotFoundException(
                $"{executableName} not found. Please ensure it is in the 'encoders' directory or system PATH.");
        }
        _logger.LogInformation("{Encoder} initialized: {Path}", EncoderName, _executablePath);
    }

    public abstract string EncoderName { get; }
    public abstract string FileExtension { get; }

    /// <summary>
    /// Builds the arguments for the encoder process.
    /// </summary>
    protected abstract string BuildArguments(AudioFormat format, string outputPath);

    public async Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Starting {Encoder} encoding to: {OutputPath}", EncoderName, outputPath);

             // Ensure directory exists
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var arguments = BuildArguments(format, outputPath);

            var startInfo = new ProcessStartInfo
            {
                FileName = _executablePath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = null, // Binary mode
                WorkingDirectory = directory ?? Environment.CurrentDirectory
            };

            using var process = new Process { StartInfo = startInfo };

            process.Start();

            // Drain stdout/stderr from the start so the encoder never blocks on a full pipe
            long totalBytes = audioData.Length;
            var outputPump = ProcessOutputPump.Start(
                process,
                line => OnStandardErrorLine(line, totalBytes, progress),
                logger: _logger);

            // Write PCM data to stdin
            await using (var stdin = process.StandardInput.BaseStream)
            {
                await stdin.WriteAsync(audioData, cancellationToken);
                await stdin.FlushAsync(cancellationToken);
            }

            // Wait for completion
            await process.WaitForExitAsync(cancellationToken);
            await outputPump.WaitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                var error = outputPump.GetStandardError();
                _logger.LogError("{Encoder} encoding failed with exit code {ExitCode}: {Error}",
                    EncoderName, process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{EncoderName} encoding failed (exit code {process.ExitCode}): {ProcessOutputPump.Tail(error)}"));
            }

             if (!File.Exists(outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{EncoderName} encoding completed but output file not found"));
            }

            progress?.Report(new EncodingProgress
            {
                EncoderName = EncoderName,
                ProcessedBytes = audioData.Length,
                TotalBytes = audioData.Length,
                IsComplete = true
            });

             _logger.LogInformation("{Encoder} encoding completed: {OutputPath}", EncoderName, outputPath);

            return Result.Success();
        }
        catch (Exception ex)
        {
             _logger.LogError(ex, "{Encoder} encoding failed: {OutputPath}", EncoderName, outputPath);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{EncoderName} encoding failed: {ex.Message}"));
        }
    }

    public abstract Task<Result<IEncoderStream>> BeginStreamAsync(string outputPath, AudioFormat format, long totalBytes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called for each line the encoder writes to standard error (lines end at '\r' or '\n').
    /// Standard error is always drained, whether or not this is overridden.
    /// Subclasses can override to parse progress; the default implementation does nothing.
    /// </summary>
    /// <param name="line">The standard error line (without line terminator).</param>
    /// <param name="totalBytes">Total number of PCM bytes being encoded.</param>
    /// <param name="progress">Progress reporter, or null when progress is not requested.</param>
    protected virtual void OnStandardErrorLine(string line, long totalBytes, IProgress<EncodingProgress>? progress)
    {
    }

    private static string FindExecutable(string executableName)
    {
        // 1. Check encoders/ directory (recommended location)
        var appDir = AppContext.BaseDirectory;
        var encodersDir = Path.Combine(appDir, "encoders");
        var exeInEncoders = Path.Combine(encodersDir, executableName);
        if (File.Exists(exeInEncoders)) return exeInEncoders;

        // 2. Check application directory
        var exeInAppDir = Path.Combine(appDir, executableName);
        if (File.Exists(exeInAppDir)) return exeInAppDir;

        // 3. Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var path in pathEnv.Split(Path.PathSeparator))
        {
            var exeInPath = Path.Combine(path, executableName);
            if (File.Exists(exeInPath)) return exeInPath;
        }

        return string.Empty;
    }
}
