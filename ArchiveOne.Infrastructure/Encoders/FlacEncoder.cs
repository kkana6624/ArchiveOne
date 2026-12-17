using System.Text;
using Microsoft.Extensions.Logging;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// FLAC encoder implementation using external flac.exe process.
/// </summary>
public sealed class FlacEncoder : ExternalProcessEncoder
{
    private readonly FlacEncoderOptions _options;

    public FlacEncoder(ILogger<FlacEncoder> logger, FlacEncoderOptions? options = null)
        : this(logger, options, flacExePath: null)
    {
    }

    /// <summary>
    /// Creates the encoder with an explicit flac.exe path (null searches the default locations).
    /// </summary>
    internal FlacEncoder(ILogger<FlacEncoder> logger, FlacEncoderOptions? options, string? flacExePath)
        : base(logger, "flac.exe", flacExePath)
    {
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

    protected override void OnStandardErrorLine(string line, long totalBytes, IProgress<EncodingProgress>? progress)
    {
        if (progress == null) return;

        ParseProgressLine(line, totalBytes, progress);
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
