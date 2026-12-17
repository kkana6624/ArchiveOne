using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Application.Enums;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// Configuration for a single encoder.
/// </summary>
public partial class EncoderConfigViewModel : ObservableObject
{
    public string EnabledAutomationId => $"Enable{EncoderName}";
    public string SettingsAutomationId => $"Settings{EncoderName}";
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial string EncoderName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FileExtension { get; set; } = string.Empty;

    // FLAC-specific settings
    [ObservableProperty]
    public partial int FlacCompressionLevel { get; set; } = 5;

    [ObservableProperty]
    public partial bool FlacVerifyEncoding { get; set; } = true;

    // MP3-specific settings
    [ObservableProperty]
    public partial Mp3EncodingMode Mp3Mode { get; set; } = Mp3EncodingMode.CBR;

    [ObservableProperty]
    public partial int Mp3Bitrate { get; set; } = 320;

    [ObservableProperty]
    public partial int Mp3VbrQuality { get; set; } = 2;

    [ObservableProperty]
    public partial bool Mp3UsePreset { get; set; } = true;

    /// <summary>
    /// Gets or sets the MP3 bitrate index for ComboBox binding (0=128, 1=192, 2=256, 3=320).
    /// </summary>
    public int Mp3BitrateIndex
    {
        get => Mp3Bitrate switch
        {
            128 => 0,
            192 => 1,
            256 => 2,
            320 => 3,
            _ => 3 // Default to 320 kbps
        };
        set
        {
            Mp3Bitrate = value switch
            {
                0 => 128,
                1 => 192,
                2 => 256,
                3 => 320,
                _ => 320
            };
        }
    }

    /// <summary>
    /// Gets whether this is a FLAC encoder.
    /// </summary>
    public bool IsFlac => EncoderName == "FLAC";

    /// <summary>
    /// Gets whether this is an MP3 encoder.
    /// </summary>
    public bool IsMp3 => EncoderName == "MP3";

    /// <summary>
    /// Gets whether MP3 is in VBR mode.
    /// </summary>
    public bool IsVbrMode
    {
        get => Mp3Mode == Mp3EncodingMode.VBR;
        set
        {
            if (value && Mp3Mode != Mp3EncodingMode.VBR)
            {
                Mp3Mode = Mp3EncodingMode.VBR;
            }
        }
    }

    /// <summary>
    /// Gets whether MP3 is in CBR mode.
    /// </summary>
    public bool IsCbrMode
    {
        get => Mp3Mode == Mp3EncodingMode.CBR;
        set
        {
            if (value && Mp3Mode != Mp3EncodingMode.CBR)
            {
                Mp3Mode = Mp3EncodingMode.CBR;
            }
        }
    }

    /// <summary>
    /// Gets whether MP3 is in ABR mode.
    /// </summary>
    public bool IsAbrMode
    {
        get => Mp3Mode == Mp3EncodingMode.ABR;
        set
        {
            if (value && Mp3Mode != Mp3EncodingMode.ABR)
            {
                Mp3Mode = Mp3EncodingMode.ABR;
            }
        }
    }

    // Property change notifications for computed properties
    partial void OnMp3ModeChanged(Mp3EncodingMode value)
    {
        // Reset bitrate to appropriate default when mode changes
        switch (value)
        {
            case Mp3EncodingMode.VBR:
                Mp3VbrQuality = 2; // V2 (recommended)
                break;
            case Mp3EncodingMode.CBR:
                Mp3Bitrate = 320; // 320 kbps (highest quality)
                break;
            case Mp3EncodingMode.ABR:
                Mp3Bitrate = 192; // 192 kbps (balanced)
                break;
        }
        
        OnPropertyChanged(nameof(IsVbrMode));
        OnPropertyChanged(nameof(IsCbrMode));
        OnPropertyChanged(nameof(IsAbrMode));
    }

    partial void OnMp3BitrateChanged(int value)
    {
        OnPropertyChanged(nameof(Mp3BitrateIndex));
    }

    partial void OnEncoderNameChanged(string value)
    {
        OnPropertyChanged(nameof(IsFlac));
        OnPropertyChanged(nameof(IsMp3));
    }

    /// <summary>
    /// Creates a pre-configured WAV encoder configuration.
    /// </summary>
    public static EncoderConfigViewModel CreateWavConfig()
    {
        return new EncoderConfigViewModel
        {
            EncoderName = "WAV",
            Description = UiText.Get("WavDescription"),
            FileExtension = ".wav",
            IsEnabled = true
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
            Description = UiText.Get("FlacDescription"),
            FileExtension = ".flac",
            IsEnabled = true,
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
            Description = UiText.Get("Mp3Description"),
            FileExtension = ".mp3",
            IsEnabled = false, // Disabled by default
            Mp3Mode = Mp3EncodingMode.CBR,
            Mp3Bitrate = 320,
            Mp3VbrQuality = 2,
            Mp3UsePreset = true
        };
    }
}
