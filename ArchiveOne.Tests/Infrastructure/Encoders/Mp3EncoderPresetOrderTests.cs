using FluentAssertions;
using ArchiveOne.Application.Enums;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Pins the order of the LAME preset and the user-selected mode.
/// LAME parses its options left to right and "--preset standard" is an alias for "-V 2",
/// so whatever comes last wins. The user-selected mode and bitrate must therefore come
/// after the preset; otherwise "-b 320 --cbr --preset standard" silently encodes VBR V2
/// (verified with encoders/lame.exe 3.100.1).
/// </summary>
public sealed class Mp3EncoderPresetOrderTests
{
    public static TheoryData<Mp3EncodingMode, int, int, string> ModeCases => new()
    {
        { Mp3EncodingMode.CBR, 320, 2, "-b 320 --cbr" },
        { Mp3EncodingMode.CBR, 192, 2, "-b 192 --cbr" },
        { Mp3EncodingMode.ABR, 256, 2, "--abr 256" },
        { Mp3EncodingMode.VBR, 320, 4, "-V 4" }
    };

    [Theory]
    [MemberData(nameof(ModeCases))]
    public void BuildLameArguments_ShouldPlaceSelectedModeAfterPreset(
        Mp3EncodingMode mode, int bitrate, int vbrQuality, string expectedModeArguments)
    {
        var options = new Mp3EncoderOptions
        {
            Mode = mode,
            Bitrate = bitrate,
            VbrQuality = vbrQuality,
            UsePreset = true
        };

        var arguments = Mp3Encoder.BuildLameArguments(options, "out.mp3");

        arguments.Should().Contain($"--preset standard {expectedModeArguments} --silent ");
    }

    [Theory]
    [MemberData(nameof(ModeCases))]
    public void BuildLameArguments_ShouldOmitPreset_WhenDisabled(
        Mp3EncodingMode mode, int bitrate, int vbrQuality, string expectedModeArguments)
    {
        var options = new Mp3EncoderOptions
        {
            Mode = mode,
            Bitrate = bitrate,
            VbrQuality = vbrQuality,
            UsePreset = false
        };

        var arguments = Mp3Encoder.BuildLameArguments(options, "out.mp3");

        arguments.Should().NotContain("--preset");
        arguments.Should().Contain($" {expectedModeArguments} --silent ");
    }
}
