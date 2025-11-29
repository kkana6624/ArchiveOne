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
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _executablePath = FindExecutable(executableName);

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

            // Start progress monitoring if supported
            var progressTask = MonitorProgressAsync(process, audioData.Length, progress, cancellationToken);

            process.Start();

            // Write PCM data to stdin
            await using (var stdin = process.StandardInput.BaseStream)
            {
                await stdin.WriteAsync(audioData, cancellationToken);
                await stdin.FlushAsync(cancellationToken);
            }

            // Wait for completion
            await process.WaitForExitAsync(cancellationToken);
            await progressTask;

            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(cancellationToken);
                _logger.LogError("{Encoder} encoding failed with exit code {ExitCode}: {Error}",
                    EncoderName, process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{EncoderName} encoding failed: {error}"));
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

    protected virtual async Task MonitorProgressAsync(
        Process process,
        long totalBytes,
        IProgress<EncodingProgress>? progress,
        CancellationToken cancellationToken)
    {
         if (progress == null) return;

         // Default implementation: just read stderr to prevent deadlock, but don't parse
         // Subclasses can override to parse specific output
         try
         {
             var stderr = process.StandardError;
             var buffer = new char[1024];
             while (!cancellationToken.IsCancellationRequested)
             {
                 var read = await stderr.ReadAsync(buffer, 0, buffer.Length);
                 if (read == 0) break;
             }
         }
         catch
         {
             // Ignore monitoring errors
         }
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
