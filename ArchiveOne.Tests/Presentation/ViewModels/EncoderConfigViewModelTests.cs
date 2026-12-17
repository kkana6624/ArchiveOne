using ArchiveOne.Application.Enums;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class EncoderConfigViewModelTests
{
    [Fact]
    public void Mp3ConfigStartsDisabledAsCbr320WithPreset()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();

        mp3.IsEnabled.Should().BeFalse();
        mp3.IsMp3.Should().BeTrue();
        mp3.IsFlac.Should().BeFalse();
        mp3.FileExtension.Should().Be(".mp3");
        mp3.Mp3Mode.Should().Be(Mp3EncodingMode.CBR);
        mp3.IsCbrMode.Should().BeTrue();
        mp3.Mp3Bitrate.Should().Be(320);
        mp3.Mp3VbrQuality.Should().Be(2);
        mp3.Mp3UsePreset.Should().BeTrue();
    }

    [Fact]
    public void SwitchingToAbrSelects192Kbps()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();

        mp3.IsAbrMode = true;

        mp3.Mp3Mode.Should().Be(Mp3EncodingMode.ABR);
        mp3.Mp3Bitrate.Should().Be(192);
        mp3.Mp3BitrateIndex.Should().Be(1);
        (mp3.IsAbrMode, mp3.IsCbrMode, mp3.IsVbrMode).Should().Be((true, false, false));
    }

    [Fact]
    public void SwitchingToVbrResetsTheQualityToV2()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();
        mp3.Mp3VbrQuality = 6;

        mp3.IsVbrMode = true;

        mp3.Mp3Mode.Should().Be(Mp3EncodingMode.VBR);
        mp3.Mp3VbrQuality.Should().Be(2);
        (mp3.IsAbrMode, mp3.IsCbrMode, mp3.IsVbrMode).Should().Be((false, false, true));
    }

    [Fact]
    public void SwitchingBackToCbrSelects320Kbps()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();
        mp3.Mp3Mode = Mp3EncodingMode.ABR;
        mp3.Mp3Bitrate = 128;

        mp3.IsCbrMode = true;

        mp3.Mp3Mode.Should().Be(Mp3EncodingMode.CBR);
        mp3.Mp3Bitrate.Should().Be(320);
    }

    [Fact]
    public void ClearingAModeFlagKeepsTheCurrentMode()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();

        mp3.IsCbrMode = false;

        mp3.Mp3Mode.Should().Be(Mp3EncodingMode.CBR);
    }

    [Theory]
    [InlineData(128, 0)]
    [InlineData(192, 1)]
    [InlineData(256, 2)]
    [InlineData(320, 3)]
    [InlineData(160, 3)]
    public void BitrateIndexReflectsTheBitrate(int bitrate, int expectedIndex)
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();

        mp3.Mp3Bitrate = bitrate;

        mp3.Mp3BitrateIndex.Should().Be(expectedIndex);
    }

    [Theory]
    [InlineData(0, 128)]
    [InlineData(1, 192)]
    [InlineData(2, 256)]
    [InlineData(3, 320)]
    [InlineData(-1, 320)]
    [InlineData(4, 320)]
    public void SettingTheBitrateIndexSetsTheBitrate(int index, int expectedBitrate)
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();
        mp3.Mp3Bitrate = 192;

        mp3.Mp3BitrateIndex = index;

        mp3.Mp3Bitrate.Should().Be(expectedBitrate);
    }

    [Fact]
    public void ChangingTheBitrateNotifiesTheBitrateIndex()
    {
        var mp3 = EncoderConfigViewModel.CreateMp3Config();
        var changed = new List<string?>();
        mp3.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        mp3.Mp3Bitrate = 128;

        changed.Should().Contain(nameof(EncoderConfigViewModel.Mp3BitrateIndex));
    }

    [Fact]
    public void FlacConfigStartsEnabledAtLevel5WithVerification()
    {
        var flac = EncoderConfigViewModel.CreateFlacConfig();

        flac.IsEnabled.Should().BeTrue();
        flac.IsFlac.Should().BeTrue();
        flac.FileExtension.Should().Be(".flac");
        flac.FlacCompressionLevel.Should().Be(5);
        flac.FlacVerifyEncoding.Should().BeTrue();
    }
}
