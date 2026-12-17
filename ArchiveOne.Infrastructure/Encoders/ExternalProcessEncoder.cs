using System.Diagnostics;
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
    private readonly string _executablePath;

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

        if (string.IsNullOrEmpty(_executablePath) || !File.Exists(_executablePath))
        {
             throw new FileNotFoundException(
                $"{executableName} not found. Please ensure it is in the 'encoders' directory or system PATH.");
        }
        _logger.LogInformation("{Encoder} initialized: {Path}", EncoderName, _executablePath);
    }

    public abstract string EncoderName { get; }
    public abstract string FileExtension { get; }

    /// <summary>
    /// Builds the arguments for the encoder process. Used by both the one-shot
    /// and the streaming path, so they always invoke the encoder identically.
    /// </summary>
    protected abstract string BuildArguments(AudioFormat format, string outputPath);

    public async Task<Result> EncodeAsync(
        byte[] audioData,
        string outputPath,
        AudioFormat format,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Process? process = null;
        ProcessOutputPump? outputPump = null;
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

            process = new Process { StartInfo = startInfo };

            process.Start();

            // Drain stdout/stderr from the start so the encoder never blocks on a full pipe
            outputPump = ProcessOutputPump.Start(process, logger: _logger);

            // Write PCM data to stdin
            try
            {
                await using var stdin = process.StandardInput.BaseStream;
                await stdin.WriteAsync(audioData, cancellationToken);
                await stdin.FlushAsync(cancellationToken);
            }
            catch (IOException ex)
            {
                // The encoder closed its end of the pipe, usually because it exited early.
                var earlyExit = await EncoderProcess.DescribeEarlyExitAsync(process, outputPump);
                _logger.LogError(ex, "{Encoder} encoding failed while writing input: {Error}",
                    EncoderName, earlyExit ?? ex.Message);
                await AbortAsync(process, outputPump, outputPath);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"{EncoderName} encoding failed: {earlyExit ?? ex.Message}"));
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("{Encoder} encoding cancelled: {OutputPath}", EncoderName, outputPath);
            if (process != null)
            {
                await AbortAsync(process, outputPump, outputPath);
            }
            return Result.Failure(new Error(
                ErrorCodes.OperationCancelled,
                $"{EncoderName} encoding cancelled"));
        }
        catch (Exception ex)
        {
             _logger.LogError(ex, "{Encoder} encoding failed: {OutputPath}", EncoderName, outputPath);
            if (process != null)
            {
                await AbortAsync(process, outputPump, outputPath);
            }
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"{EncoderName} encoding failed: {ex.Message}"));
        }
        finally
        {
            process?.Dispose();
        }
    }

    /// <summary>
    /// Stops a started encoder that will not complete: kills its process tree, lets the
    /// output pump finish and deletes the partial output file.
    /// </summary>
    private async Task AbortAsync(Process process, ProcessOutputPump? outputPump, string outputPath)
    {
        await EncoderProcess.KillAsync(process, _logger, EncoderName);
        if (outputPump != null)
        {
            try
            {
                await outputPump.Completion.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException)
            {
                _logger.LogDebug("{Encoder} encoder output pump did not finish", EncoderName);
            }
        }
        EncoderProcess.DeletePartialOutput(outputPath, _logger);
    }

    public async Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default)
    {
        ExternalProcessEncoderStream? stream = null;
        try
        {
            _logger.LogDebug("Initializing {Encoder} encoder stream: {OutputPath}", EncoderName, outputPath);

            stream = new ExternalProcessEncoderStream(
                EncoderName,
                _executablePath,
                BuildArguments(format, outputPath),
                outputPath,
                totalBytes,
                FlushStreamAfterEachWrite,
                _logger);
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
                $"{EncoderName} encoder initialization cancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize {Encoder} encoder stream: {OutputPath}", EncoderName, outputPath);
            if (stream != null)
            {
                // Releases the process if it was started before the failure.
                await stream.DisposeAsync();
            }
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.EncoderInitializationFailed,
                $"Failed to initialize {EncoderName} encoder: {ex.Message}"));
        }
    }

    /// <summary>
    /// Whether the streaming path flushes the encoder's standard input after every chunk.
    /// The default is false (data is flushed when the stream is completed).
    /// </summary>
    protected virtual bool FlushStreamAfterEachWrite => false;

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
