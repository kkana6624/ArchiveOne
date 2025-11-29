using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// FLAC encoder implementation using external flac.exe process.
/// </summary>
public sealed class FlacEncoder : ExternalProcessEncoder
{
    private readonly FlacEncoderOptions _options;
    private readonly ILogger<FlacEncoder> _logger;

    public FlacEncoder(ILogger<FlacEncoder> logger, FlacEncoderOptions? options = null)
        : base(logger, "flac.exe")
    {
        _logger = logger;
        _options = options ?? new FlacEncoderOptions();
    }

    public override string EncoderName => "FLAC";
    public override string FileExtension => ".flac";

    protected override string BuildArguments(AudioFormat format, string outputPath)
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

        // Silent mode
        args.Append("--silent ");

        // Force overwrite
        args.Append("--force ");

        // Output file
        args.Append($"-o \"{outputPath}\" ");

        // Read from stdin
        args.Append("-");

        return args.ToString();
    }

    protected override async Task MonitorProgressAsync(
        Process process,
        long totalBytes,
        IProgress<EncodingProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (progress == null) return;

        try
        {
            var stderr = process.StandardError;
            var buffer = new char[1024];
            var line = new StringBuilder();

            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await stderr.ReadAsync(buffer, 0, buffer.Length);
                if (read == 0) break;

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

    private void ParseProgressLine(string line, long totalBytes, IProgress<EncodingProgress> progress)
    {
         progress.Report(new EncodingProgress
        {
            EncoderName = EncoderName,
            ProcessedBytes = totalBytes / 2, // Estimate
            TotalBytes = totalBytes,
            IsComplete = false
        });
    }

    public override async Task<Result<IEncoderStream>> BeginStreamAsync(
        string outputPath,
        AudioFormat format,
        long totalBytes,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogDebug("Initializing FLAC encoder stream: {OutputPath}", outputPath);
            var stream = new FlacEncoderStream(_executablePath, outputPath, format, totalBytes, _options, _logger);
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
}

/// <summary>
/// Configuration options for FLAC encoder.
/// </summary>
public sealed class FlacEncoderOptions
{
    public int CompressionLevel { get; init; } = 5;
    public bool VerifyEncoding { get; init; } = true;
    public int BlockSize { get; init; } = 4096;
}
