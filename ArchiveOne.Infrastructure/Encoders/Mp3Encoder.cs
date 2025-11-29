using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// MP3 encoder implementation using external lame.exe process.
/// This approach allows:
/// - Easy version updates (just replace lame.exe)
/// - Multi-core CPU utilization (separate process per track)
/// - User customization (replace encoder binary)
/// - Official LAME quality and compatibility
/// </summary>
public sealed class Mp3Encoder : IEncoder
{
    private readonly ILogger<Mp3Encoder> _logger;
    private readonly Mp3EncoderOptions _options;
    private readonly string _lameExePath;

    public Mp3Encoder(ILogger<Mp3Encoder> logger, Mp3EncoderOptions? options = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _options = options ?? new Mp3EncoderOptions();
        
        // Determine lame.exe path
        _lameExePath = FindLameExecutable();
        
        if (string.IsNullOrEmpty(_lameExePath) || !File.Exists(_lameExePath))
        {
            throw new FileNotFoundException(
                "lame.exe not found. Please ensure lame.exe is in the 'encoders' directory or system PATH.");
        }
        
        _logger.LogInformation("MP3 encoder initialized: {LamePath}", _lameExePath);
    }

    /// <inheritdoc/>
    public string EncoderName => "MP3";

    /// <inheritdoc/>
    public string FileExtension => ".mp3";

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
            _logger.LogInformation("Starting MP3 encoding to: {OutputPath} (Bitrate: {Bitrate} kbps, Mode: {Mode})", 
                outputPath, _options.Bitrate, _options.Mode);

            // Ensure directory exists
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Build lame.exe command line arguments
            var arguments = BuildLameArguments(format, outputPath);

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
                _logger.LogError("MP3 encoding failed with exit code {ExitCode}: {Error}", 
                    process.ExitCode, error);
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    $"MP3 encoding failed: {error}"));
            }

            // Verify output file exists
            if (!File.Exists(outputPath))
            {
                return Result.Failure(new Error(
                    ErrorCodes.EncodingError,
                    "MP3 encoding completed but output file not found"));
            }

            // Report completion
            progress?.Report(new EncodingProgress
            {
                EncoderName = EncoderName,
                ProcessedBytes = audioData.Length,
                TotalBytes = audioData.Length,
                IsComplete = true
            });

            _logger.LogInformation("MP3 encoding completed: {OutputPath} ({Bytes} bytes -> {OutputBytes} bytes)",
                outputPath, audioData.Length, new FileInfo(outputPath).Length);

            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MP3 encoding failed: {OutputPath}", outputPath);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"MP3 encoding failed: {ex.Message}"));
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
            _logger.LogDebug("Initializing MP3 encoder stream: {OutputPath}", outputPath);

            var stream = new Mp3EncoderStream(_lameExePath, outputPath, format, totalBytes, _options, _logger);
            await stream.InitializeAsync(cancellationToken);

            return Result<IEncoderStream>.Success(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize MP3 encoder stream: {OutputPath}", outputPath);
            return Result<IEncoderStream>.Failure(new Error(
                ErrorCodes.EncoderInitializationFailed,
                $"Failed to initialize MP3 encoder: {ex.Message}"));
        }
    }

    /// <summary>
    /// Finds the lame.exe executable.
    /// Search order: 1) encoders/ directory, 2) application directory, 3) PATH
    /// </summary>
    private static string FindLameExecutable()
    {
        // 1. Check encoders/ directory (recommended location)
        var appDir = AppContext.BaseDirectory;
        var encodersDir = Path.Combine(appDir, "encoders");
        var lameInEncoders = Path.Combine(encodersDir, "lame.exe");
        if (File.Exists(lameInEncoders))
        {
            return lameInEncoders;
        }

        // 2. Check application directory
        var lameInAppDir = Path.Combine(appDir, "lame.exe");
        if (File.Exists(lameInAppDir))
        {
            return lameInAppDir;
        }

        // 3. Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var path in pathEnv.Split(Path.PathSeparator))
        {
            var lameInPath = Path.Combine(path, "lame.exe");
            if (File.Exists(lameInPath))
            {
                return lameInPath;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Builds command line arguments for lame.exe.
    /// </summary>
    private string BuildLameArguments(AudioFormat format, string outputPath)
    {
        var args = new StringBuilder();

        // Input format specification
        args.Append("-r "); // Raw PCM input
        args.Append("-s 44.1 "); // Sample rate (CD quality)
        args.Append("--bitwidth 16 "); // 16-bit samples
        args.Append("--signed "); // Signed samples
        args.Append("--little-endian "); // Little-endian byte order

        // Quality and bitrate
        switch (_options.Mode)
        {
            case Mp3EncodingMode.CBR:
                args.Append($"-b {_options.Bitrate} "); // Constant bitrate
                args.Append("--cbr ");
                break;
            
            case Mp3EncodingMode.VBR:
                args.Append($"-V {_options.VbrQuality} "); // VBR quality (0-9, 0=best)
                break;
            
            case Mp3EncodingMode.ABR:
                args.Append($"--abr {_options.Bitrate} "); // Average bitrate
                break;
        }

        // Quality preset
        if (_options.UsePreset)
        {
            args.Append("--preset standard "); // High quality preset
        }

        // Silent mode
        args.Append("--silent ");

        // Input from stdin
        args.Append("- ");

        // Output file
        args.Append($"\"{outputPath}\"");

        return args.ToString();
    }

    /// <summary>
    /// Monitors lame.exe stderr output for progress information.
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
            _logger.LogWarning(ex, "Error monitoring MP3 progress");
        }
    }

    /// <summary>
    /// Parses a progress line from lame.exe stderr.
    /// Example: "2345/5678 (42%) | ratio: 11.234"
    /// </summary>
    private void ParseProgressLine(string line, long totalBytes, IProgress<EncodingProgress> progress)
    {
        // LAME progress format: frame/totalFrames (percent%)
        var match = Regex.Match(line, @"(\d+)/(\d+)\s+\((\d+)%\)");
        if (match.Success)
        {
            var percent = int.Parse(match.Groups[3].Value);
            var processedBytes = (long)(totalBytes * percent / 100.0);

            progress.Report(new EncodingProgress
            {
                EncoderName = EncoderName,
                ProcessedBytes = processedBytes,
                TotalBytes = totalBytes,
                IsComplete = false
            });
        }
    }
}

/// <summary>
/// MP3 encoding mode.
/// </summary>
public enum Mp3EncodingMode
{
    /// <summary>
    /// Constant Bit Rate - fixed bitrate throughout the file.
    /// </summary>
    CBR,

    /// <summary>
    /// Variable Bit Rate - bitrate varies based on complexity.
    /// </summary>
    VBR,

    /// <summary>
    /// Average Bit Rate - targets an average bitrate.
    /// </summary>
    ABR
}

/// <summary>
/// Configuration options for MP3 encoder.
/// </summary>
public sealed class Mp3EncoderOptions
{
    /// <summary>
    /// Encoding mode (CBR, VBR, or ABR).
    /// Default: CBR (most compatible).
    /// </summary>
    public Mp3EncodingMode Mode { get; init; } = Mp3EncodingMode.CBR;

    /// <summary>
    /// Target bitrate in kbps (for CBR and ABR modes).
    /// Common values: 128, 192, 256, 320.
    /// Default: 320 (highest quality).
    /// </summary>
    public int Bitrate { get; init; } = 320;

    /// <summary>
    /// VBR quality level (0-9, where 0 is highest quality).
    /// Only used in VBR mode.
    /// Default: 2 (high quality).
    /// </summary>
    public int VbrQuality { get; init; } = 2;

    /// <summary>
    /// Use LAME preset for optimal quality.
    /// Default: true (recommended).
    /// </summary>
    public bool UsePreset { get; init; } = true;
}
