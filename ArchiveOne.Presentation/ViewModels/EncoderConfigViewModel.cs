using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// Configuration for a single encoder.
/// </summary>
public partial class EncoderConfigViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private string _encoderName = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _fileExtension = string.Empty;

    [ObservableProperty]
    private bool _hasSettings;

    // FLAC-specific settings
    [ObservableProperty]
    private int _flacCompressionLevel = 5;

    [ObservableProperty]
    private bool _flacVerifyEncoding = true;

    // MP3-specific settings
    [ObservableProperty]
    private Mp3EncodingMode _mp3Mode = Mp3EncodingMode.CBR;

    [ObservableProperty]
    private int _mp3Bitrate = 320;

    [ObservableProperty]
    private int _mp3VbrQuality = 2;

    [ObservableProperty]
    private bool _mp3UsePreset = true;

    /// <summary>
    /// Creates a FlacEncoderOptions from current settings.
    /// </summary>
    public FlacEncoderOptions CreateFlacOptions()
    {
        return new FlacEncoderOptions
        {
            CompressionLevel = FlacCompressionLevel,
            VerifyEncoding = FlacVerifyEncoding
        };
    }

    /// <summary>
    /// Creates a Mp3EncoderOptions from current settings.
    /// </summary>
    public Mp3EncoderOptions CreateMp3Options()
    {
        return new Mp3EncoderOptions
        {
            Mode = Mp3Mode,
            Bitrate = Mp3Bitrate,
            VbrQuality = Mp3VbrQuality,
            UsePreset = Mp3UsePreset
        };
    }

    /// <summary>
    /// Creates a pre-configured WAV encoder configuration.
    /// </summary>
    public static EncoderConfigViewModel CreateWavConfig()
    {
        return new EncoderConfigViewModel
        {
            EncoderName = "WAV",
            Description = "Uncompressed PCM",
            FileExtension = ".wav",
            IsEnabled = true,
            HasSettings = false
        };
    }

    /// <summary>
    /// Creates a pre-configured FLAC encoder configuration.
    /// </summary>
    public static EncoderConfigViewModel CreateFlacConfig()
    {
        return new EncoderConfigViewModel
        {
            EncoderName = "FLAC",
            Description = "Lossless Compression",
            FileExtension = ".flac",
            IsEnabled = true,
            HasSettings = true,
            FlacCompressionLevel = 5,
            FlacVerifyEncoding = true
        };
    }

    /// <summary>
    /// Creates a pre-configured MP3 encoder configuration.
    /// </summary>
    public static EncoderConfigViewModel CreateMp3Config()
    {
        return new EncoderConfigViewModel
        {
            EncoderName = "MP3",
            Description = "Lossy Compression",
            FileExtension = ".mp3",
            IsEnabled = false, // Disabled by default
            HasSettings = true,
            Mp3Mode = Mp3EncodingMode.CBR,
            Mp3Bitrate = 320,
            Mp3VbrQuality = 2,
            Mp3UsePreset = true
        };
    }
}
