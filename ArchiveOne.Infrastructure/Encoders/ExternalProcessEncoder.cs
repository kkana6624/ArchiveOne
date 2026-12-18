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
    /// Builds the arguments for the encoder process, which reads PCM from standard input.
    /// </summary>
    protected abstract string BuildArguments(AudioFormat format, string outputPath);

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
