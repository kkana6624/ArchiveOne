using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Infrastructure.Encoders;
using AppMp3Mode = ArchiveOne.Application.Enums.Mp3EncodingMode;
using ArchiveOne.Application.DTOs;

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

    [ObservableProperty]
    private bool _isSettingsExpanded;

    // FLAC-specific settings
    [ObservableProperty]
    private int _flacCompressionLevel = 5;

    [ObservableProperty]
    private bool _flacVerifyEncoding = true;

    // MP3-specific settings
    [ObservableProperty]
    private AppMp3Mode _mp3Mode = AppMp3Mode.CBR;

    [ObservableProperty]
    private int _mp3Bitrate = 320;

    [ObservableProperty]
    private int _mp3VbrQuality = 2;

    [ObservableProperty]
    private bool _mp3UsePreset = true;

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
    public bool IsFlac => EncoderName.Equals("FLAC", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether this is an MP3 encoder.
    /// </summary>
    public bool IsMp3 => EncoderName.Equals("MP3", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether MP3 is in VBR mode.
    /// </summary>
    public bool IsVbrMode
    {
        get => Mp3Mode == AppMp3Mode.VBR;
        set
        {
            if (value && Mp3Mode != AppMp3Mode.VBR)
            {
                Mp3Mode = AppMp3Mode.VBR;
            }
        }
    }

    /// <summary>
    /// Gets whether MP3 is in CBR mode.
    /// </summary>
    public bool IsCbrMode
    {
        get => Mp3Mode == AppMp3Mode.CBR;
        set
        {
            if (value && Mp3Mode != AppMp3Mode.CBR)
            {
                Mp3Mode = AppMp3Mode.CBR;
            }
        }
    }

    /// <summary>
    /// Gets whether MP3 is in ABR mode.
    /// </summary>
    public bool IsAbrMode
    {
        get => Mp3Mode == AppMp3Mode.ABR;
        set
        {
            if (value && Mp3Mode != AppMp3Mode.ABR)
            {
                Mp3Mode = AppMp3Mode.ABR;
            }
        }
    }

    /// <summary>
    /// Gets the estimated bitrate description for MP3 VBR mode.
    /// </summary>
    public string Mp3VbrDescription
    {
        get
        {
            if (!IsMp3 || !IsVbrMode) return string.Empty;

            return Mp3VbrQuality switch
            {
                0 => "V0: ~245 kbps (highest quality)",
                1 => "V1: ~225 kbps",
                2 => "V2: ~190 kbps (recommended)",
                3 => "V3: ~175 kbps",
                4 => "V4: ~165 kbps",
                5 => "V5: ~130 kbps",
                6 => "V6: ~115 kbps",
                7 => "V7: ~100 kbps",
                8 => "V8: ~85 kbps",
                9 => "V9: ~65 kbps (lowest quality)",
                _ => "~190 kbps"
            };
        }
    }

    /// <summary>
    /// Gets the FLAC compression level description.
    /// </summary>
    public string FlacCompressionDescription
    {
        get
        {
            if (!IsFlac) return string.Empty;

            return FlacCompressionLevel switch
            {
                0 => "Level 0: Fastest encoding, largest file",
                1 => "Level 1: Fast encoding",
                2 => "Level 2: Fast encoding",
                3 => "Level 3: Moderate encoding",
                4 => "Level 4: Moderate encoding",
                5 => "Level 5: Balanced (recommended)",
                6 => "Level 6: High compression",
                7 => "Level 7: High compression",
                8 => "Level 8: Best compression, slowest",
                _ => "Balanced"
            };
        }
    }

    /// <summary>
    /// Toggles the settings panel expansion.
    /// </summary>
    public void ToggleSettings()
    {
        IsSettingsExpanded = !IsSettingsExpanded;
    }

    // Property change notifications for computed properties
    partial void OnMp3ModeChanged(AppMp3Mode value)
    {
        // Reset bitrate to appropriate default when mode changes
        switch (value)
        {
            case AppMp3Mode.VBR:
                Mp3VbrQuality = 2; // V2 (recommended)
                break;
            case AppMp3Mode.CBR:
                Mp3Bitrate = 320; // 320 kbps (highest quality)
                break;
            case AppMp3Mode.ABR:
                Mp3Bitrate = 192; // 192 kbps (balanced)
                break;
        }
        
        OnPropertyChanged(nameof(IsVbrMode));
        OnPropertyChanged(nameof(IsCbrMode));
        OnPropertyChanged(nameof(IsAbrMode));
        OnPropertyChanged(nameof(Mp3VbrDescription));
    }

    partial void OnMp3BitrateChanged(int value)
    {
        OnPropertyChanged(nameof(Mp3BitrateIndex));
    }

    partial void OnMp3VbrQualityChanged(int value)
    {
        OnPropertyChanged(nameof(Mp3VbrDescription));
    }

    partial void OnFlacCompressionLevelChanged(int value)
    {
        OnPropertyChanged(nameof(FlacCompressionDescription));
    }

    partial void OnEncoderNameChanged(string value)
    {
        OnPropertyChanged(nameof(IsFlac));
        OnPropertyChanged(nameof(IsMp3));
    }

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
            Mode = ConvertToInfrastructureMode(Mp3Mode),
            Bitrate = Mp3Bitrate,
            VbrQuality = Mp3VbrQuality,
            UsePreset = Mp3UsePreset
        };
    }

    /// <summary>
    /// Converts Application Mp3EncodingMode to Infrastructure Mp3EncodingMode.
    /// </summary>
    private static Infrastructure.Encoders.Mp3EncodingMode ConvertToInfrastructureMode(AppMp3Mode mode)
    {
        return mode switch
        {
            AppMp3Mode.CBR => Infrastructure.Encoders.Mp3EncodingMode.CBR,
            AppMp3Mode.VBR => Infrastructure.Encoders.Mp3EncodingMode.VBR,
            AppMp3Mode.ABR => Infrastructure.Encoders.Mp3EncodingMode.ABR,
            _ => Infrastructure.Encoders.Mp3EncodingMode.CBR
        };
    }

    /// <summary>
    /// Creates an EncoderConfigViewModel from a DTO.
    /// </summary>
    public static EncoderConfigViewModel FromSettings(EncoderSettings settings)
    {
        var vm = new EncoderConfigViewModel
        {
            EncoderName = settings.EncoderName,
            FileExtension = settings.FileExtension,
            IsEnabled = true, // Settings present implies it was saved/enabled, or we default to true if loaded
            Mp3Bitrate = settings.Bitrate,
            FlacCompressionLevel = settings.CompressionLevel,
            FlacVerifyEncoding = settings.Verify,
            Mp3Mode = settings.Mp3Mode,
            Mp3VbrQuality = settings.Mp3VbrQuality,
            Mp3UsePreset = settings.Mp3UsePreset
        };

        // Set descriptions and other flags based on encoder name
        switch (settings.EncoderName.ToUpperInvariant())
        {
            case "WAV":
                vm.Description = "Uncompressed PCM";
                vm.HasSettings = false;
                break;
            case "FLAC":
                vm.Description = "Lossless Compression";
                vm.HasSettings = true;
                break;
            case "MP3":
                vm.Description = "Lossy Compression";
                vm.HasSettings = true;
                break;
            default:
                vm.Description = "Custom Encoder";
                vm.HasSettings = false;
                break;
        }

        return vm;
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
            Mp3Mode = AppMp3Mode.CBR,
            Mp3Bitrate = 320,
            Mp3VbrQuality = 2,
            Mp3UsePreset = true
        };
    }
}
