using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// FLAC encoder implementation using external flac.exe process.
/// This approach allows:
/// - Easy version updates (just replace flac.exe)
/// - Multi-core CPU utilization (separate process per track)
/// - User customization (replace encoder binary)
/// - Official FLAC quality and compatibility
/// </summary>
public sealed class FlacEncoder : IEncoder
{
    private readonly ILogger<FlacEncoder> _logger;
    private readonly FlacEncoderOptions _options;
    private readonly string _flacExePath;

    public FlacEncoder(ILogger<FlacEncoder> logger, FlacEncoderOptions? options = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _options = options ?? new FlacEncoderOptions();
        
        // Determine flac.exe path
        _flacExePath = FindFlacExecutable();
        
        if (string.IsNullOrEmpty(_flacExePath) || !File.Exists(_flacExePath))
        {
            throw new FileNotFoundException(
                "flac.exe not found. Please ensure flac.exe is in the 'encoders' directory or system PATH.");
        }
        
        _logger.LogInformation("FLAC encoder initialized: {FlacPath}", _flacExePath);
    }

    /// <inheritdoc/>
    public string EncoderName => "FLAC";

    /// <inheritdoc/>
    public string FileExtension => ".flac";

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
            _logger.LogInformation("Starting FLAC encoding to: {OutputPath} (Compression: {Level})", 
                outputPath, _options.CompressionLevel);

            // Ensure directory exists
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Build flac.exe command line arguments
            var arguments = BuildFlacArguments(format, outputPath);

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

            using var process = new Process { StartInfo = startInfo };
            
            // Start progress monitoring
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
                _logger.LogError("FLAC encoding failed with exit code {ExitCode}: {Error}", 
                    process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"FLAC encoding failed: {error}"));
            }

            // Verify output file exists
            if (!File.Exists(outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    "FLAC encoding completed but output file not found"));
            }

            // Report completion
            progress?.Report(new EncodingProgress
            {
                EncoderName = EncoderName,
                ProcessedBytes = audioData.Length,
                TotalBytes = audioData.Length,
                IsComplete = true
            });

            _logger.LogInformation("FLAC encoding completed: {OutputPath} ({Bytes} bytes -> {OutputBytes} bytes)",
                outputPath, audioData.Length, new FileInfo(outputPath).Length);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FLAC encoding failed: {OutputPath}", outputPath);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"FLAC encoding failed: {ex.Message}"));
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
            _logger.LogDebug("Initializing FLAC encoder stream: {OutputPath}", outputPath);

            var stream = new FlacEncoderStream(_flacExePath, outputPath, format, totalBytes, _options, _logger);
            await stream.InitializeAsync(cancellationToken);

            return Result<IEncoderStream>.Success(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize FLAC encoder stream: {OutputPath}", outputPath);
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.EncoderInitializationFailed,
                $"Failed to initialize FLAC encoder: {ex.Message}"));
        }
    }

    /// <summary>
    /// Finds the flac.exe executable.
    /// Search order: 1) encoders/ directory, 2) application directory, 3) PATH
    /// </summary>
    private static string FindFlacExecutable()
    {
        // 1. Check encoders/ directory (recommended location)
        var appDir = AppContext.BaseDirectory;
        var encodersDir = Path.Combine(appDir, "encoders");
        var flacInEncoders = Path.Combine(encodersDir, "flac.exe");
        if (File.Exists(flacInEncoders))
        {
            return flacInEncoders;
        }

        // 2. Check application directory
        var flacInAppDir = Path.Combine(appDir, "flac.exe");
        if (File.Exists(flacInAppDir))
        {
            return flacInAppDir;
        }

        // 3. Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var path in pathEnv.Split(Path.PathSeparator))
        {
            var flacInPath = Path.Combine(path, "flac.exe");
            if (File.Exists(flacInPath))
            {
                return flacInPath;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Builds command line arguments for flac.exe.
    /// </summary>
    private string BuildFlacArguments(AudioFormat format, string outputPath)
    {
        var args = new StringBuilder();

        // Input format specification
        args.Append($"--endian=little ");
        args.Append($"--channels={format.Channels} ");
        args.Append($"--bps={format.BitsPerSample} ");
        args.Append($"--sample-rate={format.SampleRate} ");
        args.Append($"--sign=signed ");

        // Compression level
        args.Append($"-{_options.CompressionLevel} ");

        // Verification
        if (_options.VerifyEncoding)
        {
            args.Append("--verify ");
        }

        // Silent mode (we'll parse stderr for progress)
        args.Append("--silent ");

        // Force overwrite
        args.Append("--force ");

        // Output file
        args.Append($"-o \"{outputPath}\" ");

        // Read from stdin
        args.Append("-");

        return args.ToString();
    }

    /// <summary>
    /// Monitors flac.exe stderr output for progress information.
    /// </summary>
    private async Task MonitorProgressAsync(
        Process process,
        long totalBytes,
        IProgress<EncodingProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (progress == null)
        {
            return;
        }

        try
        {
            var stderr = process.StandardError;
            var buffer = new char[1024];
            var line = new StringBuilder();

            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await stderr.ReadAsync(buffer, 0, buffer.Length);
                if (read == 0)
                {
                    break; // EOF
                }

                for (int i = 0; i < read; i++)
                {
                    var ch = buffer[i];
                    if (ch == '\r' || ch == '\n')
                    {
                        if (line.Length > 0)
                        {
                            ParseProgressLine(line.ToString(), totalBytes, progress);
                            line.Clear();
                        }
                    }
                    else
                    {
                        line.Append(ch);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error monitoring FLAC progress");
        }
    }

    /// <summary>
    /// Parses a progress line from flac.exe stderr.
    /// Example: "wrote 12345 bytes, ratio=0.456"
    /// </summary>
    private void ParseProgressLine(string line, long totalBytes, IProgress<EncodingProgress> progress)
    {
        // flac.exe progress format varies, this is a simplified parser
        // In silent mode, flac.exe doesn't output much progress
        // We'll report based on process activity
        
        // For now, report intermediate progress
        progress.Report(new EncodingProgress
        {
            EncoderName = EncoderName,
            ProcessedBytes = totalBytes / 2, // Estimate
            TotalBytes = totalBytes,
            IsComplete = false
        });
    }
}

/// <summary>
/// Configuration options for FLAC encoder.
/// </summary>
public sealed class FlacEncoderOptions
{
    /// <summary>
    /// FLAC compression level (0 = fastest, 8 = best compression).
    /// Default: 5 (recommended balance).
    /// </summary>
    public int CompressionLevel { get; init; } = 5;

    /// <summary>
    /// Verify encoded data after writing.
    /// Default: true (recommended for archival).
    /// </summary>
    public bool VerifyEncoding { get; init; } = true;

    /// <summary>
    /// Block size in samples (default: 4096).
    /// Note: This is passed to flac.exe, not used in this implementation.
    /// </summary>
    public int BlockSize { get; init; } = 4096;
}
