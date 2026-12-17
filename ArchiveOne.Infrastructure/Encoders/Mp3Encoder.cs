using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Enums;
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
public sealed class Mp3Encoder : ExternalProcessEncoder
{
    private readonly Mp3EncoderOptions _options;

    public Mp3Encoder(ILogger<Mp3Encoder> logger, Mp3EncoderOptions? options = null)
        : this(logger, options, lameExePath: null)
    {
    }

    /// <summary>
    /// Creates the encoder with an explicit lame.exe path (null searches the default locations).
    /// </summary>
    internal Mp3Encoder(ILogger<Mp3Encoder> logger, Mp3EncoderOptions? options, string? lameExePath)
        : base(logger, "lame.exe", lameExePath)
    {
        _options = options ?? new Mp3EncoderOptions();
    }

    /// <inheritdoc/>
    public override string EncoderName => "MP3";

    /// <inheritdoc/>
    public override string FileExtension => ".mp3";

    /// <inheritdoc/>
    protected override bool FlushStreamAfterEachWrite => true;

    /// <summary>
    /// Builds command line arguments for lame.exe.
    /// </summary>
    protected override string BuildArguments(AudioFormat format, string outputPath) =>
        BuildLameArguments(_options, outputPath);

    /// <summary>
    /// Builds the lame.exe command line for <paramref name="options"/>.
    /// </summary>
    internal static string BuildLameArguments(Mp3EncoderOptions options, string outputPath)
    {
        var args = new StringBuilder();

        // Input format specification
        args.Append("-r "); // Raw PCM input
        args.Append("-s 44.1 "); // Sample rate (CD quality)
        args.Append("--bitwidth 16 "); // 16-bit samples
        args.Append("--signed "); // Signed samples
        args.Append("--little-endian "); // Little-endian byte order

        // Quality preset. LAME presets are aliases over its settings ("--preset standard"
        // is "-V 2") and options are parsed left to right, so the preset must come before
        // the user-selected mode; placed after it, it would silently replace CBR/ABR/-V n
        // with VBR V2.
        if (options.UsePreset)
        {
            args.Append("--preset standard ");
        }

        // Quality and bitrate (the user-selected mode wins over the preset)
        switch (options.Mode)
        {
            case Mp3EncodingMode.CBR:
                args.Append($"-b {options.Bitrate} "); // Constant bitrate
                args.Append("--cbr ");
                break;

            case Mp3EncodingMode.VBR:
                args.Append($"-V {options.VbrQuality} "); // VBR quality (0-9, 0=best)
                break;

            case Mp3EncodingMode.ABR:
                args.Append($"--abr {options.Bitrate} "); // Average bitrate
                break;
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
    /// Parses a progress line from lame.exe stderr (delivered by <see cref="ProcessOutputPump"/>).
    /// Example: "2345/5678 (42%) | ratio: 11.234"
    /// </summary>
    protected override void OnStandardErrorLine(string line, long totalBytes, IProgress<EncodingProgress>? progress)
    {
        if (progress == null) return;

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
    /// The preset is passed before the mode options, so <see cref="Mode"/>,
    /// <see cref="Bitrate"/> and <see cref="VbrQuality"/> always take precedence.
    /// Default: true (recommended).
    /// </summary>
    public bool UsePreset { get; init; } = true;
}
