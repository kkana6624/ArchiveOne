using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;
using NSubstitute;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class SettingsViewModelTests
{
    private readonly IPreferencesStore _store = Substitute.For<IPreferencesStore>();
    private readonly IDriveDetectionService _drives = Substitute.For<IDriveDetectionService>();
    private readonly SettingsViewModel _settings;

    public SettingsViewModelTests()
    {
        _settings = new SettingsViewModel(_store, _drives) { OutputDirectory = Path.GetTempPath() };
    }

    /// <summary>Saves the current settings and loads them into a fresh view model.</summary>
    private async Task<SettingsViewModel> SaveAndRestoreAsync()
    {
        await _settings.SaveCommand.ExecuteAsync(null);
        var saved = (AppPreferences)_store.ReceivedCalls().Single(c => c.GetMethodInfo().Name == "SaveAsync").GetArguments()[0]!;
        var store = Substitute.For<IPreferencesStore>();
        store.LoadAsync().Returns(saved);
        var restored = new SettingsViewModel(store, _drives);
        await restored.InitializeAsync();
        return restored;
    }

    [Fact]
    public async Task SavedPreferencesRestoreTheThemePathAndEncoderSettings()
    {
        _settings.ThemeIndex = 2;
        var flac = _settings.EncoderConfigs.Single(e => e.EncoderName == "FLAC");
        flac.FlacCompressionLevel = 8;

        var restored = await SaveAndRestoreAsync();

        restored.OutputDirectory.Should().Be(_settings.OutputDirectory);
        restored.ThemeIndex.Should().Be(2);
        restored.EncoderConfigs.Single(e => e.EncoderName == "FLAC").FlacCompressionLevel.Should().Be(8);
    }

    [Theory]
    [InlineData(Mp3EncodingMode.CBR, 192, 2)]
    [InlineData(Mp3EncodingMode.ABR, 256, 2)]
    [InlineData(Mp3EncodingMode.VBR, 128, 5)]
    public async Task SavedMp3SettingsSurviveARoundTrip(Mp3EncodingMode mode, int bitrate, int vbrQuality)
    {
        // Arrange: the mode is set first, as the UI does; its defaults are then overridden
        var mp3 = _settings.EncoderConfigs.Single(e => e.EncoderName == "MP3");
        mp3.IsEnabled = true;
        mp3.Mp3Mode = mode;
        mp3.Mp3Bitrate = bitrate;
        mp3.Mp3VbrQuality = vbrQuality;

        // Act
        var restored = (await SaveAndRestoreAsync()).EncoderConfigs.Single(e => e.EncoderName == "MP3");

        // Assert: loading the mode must not overwrite the saved bitrate or quality with its defaults
        restored.IsEnabled.Should().BeTrue();
        restored.Mp3Mode.Should().Be(mode);
        restored.Mp3Bitrate.Should().Be(bitrate);
        restored.Mp3VbrQuality.Should().Be(vbrQuality);
    }

    [Fact]
    public async Task SaveRejectsARelativeOutputDirectory()
    {
        _settings.OutputDirectory = "relative\\path";

        await _settings.SaveCommand.ExecuteAsync(null);

        await _store.DidNotReceive().SaveAsync(Arg.Any<AppPreferences>());
        _settings.StatusMessage.Should().Be(UiText.Get("OutputPathError"));
    }

    [Fact]
    public void LockedSettingsCannotBeSaved()
    {
        _settings.IsLocked = true;

        _settings.CanEdit.Should().BeFalse();
        _settings.SaveCommand.CanExecute(null).Should().BeFalse();
        _settings.IsLocked = false;
        _settings.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    private static readonly DriveModel Plextor = DriveModel.TryCreate("PLEXTOR", "DVDR   PX-716A", "1.11")!;
    private static readonly CdDriveInfo PlextorOnE = new(@"\\.\E:", "E: - PLEXTOR DVDR   PX-716A") { Model = Plextor };
    private static readonly CdDriveInfo AsusOnF = new(@"\\.\F:", "F: - ASUS DRW-24D5MT")
    { Model = DriveModel.TryCreate("ASUS", "DRW-24D5MT", "1.00") };
    private static readonly CdDriveInfo UnknownOnG = new(@"\\.\G:", "G: - CD-ROM Drive");

    private async Task DetectAsync(params CdDriveInfo[] drives)
    {
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Success(drives));
        await _settings.DetectDrivesCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task DetectDrivesListsTheDrivesAndSelectsTheFirst()
    {
        await DetectAsync(PlextorOnE, AsusOnF);

        _settings.OffsetDrives.Should().Equal(PlextorOnE, AsusOnF);
        _settings.SelectedOffsetDrive.Should().Be(PlextorOnE);
    }

    [Fact]
    public async Task DetectDrivesKeepsTheSelectedDrive_WhenItIsStillConnected()
    {
        await DetectAsync(PlextorOnE, AsusOnF);
        _settings.SelectedOffsetDrive = AsusOnF;

        await DetectAsync(PlextorOnE, AsusOnF);

        _settings.SelectedOffsetDrive.Should().Be(AsusOnF);
    }

    [Fact]
    public async Task DetectDrivesReportsThatNoDriveWasFound()
    {
        _drives.GetAvailableDrivesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CdDriveInfo>>.Failure(new Error(ErrorCodes.NoDrive, "No CD-ROM drives")));

        await _settings.DetectDrivesCommand.ExecuteAsync(null);

        _settings.OffsetDrives.Should().BeEmpty();
        _settings.SelectedOffsetDrive.Should().BeNull();
        _settings.StatusMessage.Should().Be(UiText.Get("NoDrives"));
        _settings.ReadOffsetState.Should().Be(UiText.Get("ReadOffsetNoDrive"));
    }

    [Fact]
    public async Task AnOffsetIsNotSetUntilEntered()
    {
        await DetectAsync(PlextorOnE);

        double.IsNaN(_settings.ReadOffsetInput).Should().BeTrue();
        _settings.GetReadOffset(PlextorOnE).Should().BeNull();
        _settings.ReadOffsetState.Should().Be(UiText.Get("ReadOffsetNotSet"));
    }

    [Theory]
    [InlineData(-2939)]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(2939)]
    public async Task AnEnteredOffsetIsUsedForTheDrive(int samples)
    {
        await DetectAsync(PlextorOnE);

        _settings.ReadOffsetInput = samples;

        _settings.GetReadOffset(PlextorOnE).Should().Be(samples);
        _settings.HasReadOffsetError.Should().BeFalse();
    }

    [Fact]
    public async Task ZeroIsKeptDistinctFromNotSetAcrossARoundTrip()
    {
        await DetectAsync(PlextorOnE, AsusOnF);
        _settings.ReadOffsetInput = 0;

        var restored = await SaveAndRestoreAsync();

        restored.GetReadOffset(PlextorOnE).Should().Be(0);
        restored.GetReadOffset(AsusOnF).Should().BeNull();
    }

    [Fact]
    public async Task TheOffsetBelongsToTheDriveModelNotTheDriveLetter()
    {
        await DetectAsync(PlextorOnE);
        _settings.ReadOffsetInput = 30;

        var restored = await SaveAndRestoreAsync();

        // The same model attached under another letter, with a different firmware revision
        var movedDrive = new CdDriveInfo(@"\\.\H:", "H: - PLEXTOR DVDR   PX-716A")
        { Model = DriveModel.TryCreate("PLEXTOR", "DVDR   PX-716A", "1.12") };
        restored.GetReadOffset(movedDrive).Should().Be(30);
    }

    [Fact]
    public async Task SelectingAnotherDriveShowsItsOwnOffset()
    {
        await DetectAsync(PlextorOnE, AsusOnF);
        _settings.ReadOffsetInput = 30;

        _settings.SelectedOffsetDrive = AsusOnF;
        _settings.ReadOffsetInput = 6;
        _settings.SelectedOffsetDrive = PlextorOnE;

        _settings.ReadOffsetInput.Should().Be(30);
        _settings.GetReadOffset(AsusOnF).Should().Be(6);
        _settings.ReadOffsetState.Should().Be(UiText.Get("ReadOffsetSet", "+30"));
    }

    [Theory]
    [InlineData(2940)]
    [InlineData(-2940)]
    [InlineData(1.5)]
    [InlineData(1e12)]
    public async Task AnInvalidOffsetIsRejectedAndTheSettingsCannotBeSaved(double input)
    {
        await DetectAsync(PlextorOnE);
        _settings.ReadOffsetInput = 30;

        _settings.ReadOffsetInput = input;
        await _settings.SaveCommand.ExecuteAsync(null);

        var message = UiText.Get("ReadOffsetRangeError", ReadOffset.MinSamples, ReadOffset.MaxSamples);
        _settings.ReadOffsetError.Should().Be(message);
        _settings.HasReadOffsetError.Should().BeTrue();
        _settings.GetReadOffset(PlextorOnE).Should().Be(30, "the previous offset stays in effect");
        _settings.StatusMessage.Should().Be(message);
        await _store.DidNotReceive().SaveAsync(Arg.Any<AppPreferences>());
    }

    [Fact]
    public async Task CorrectingTheInputClearsTheError()
    {
        await DetectAsync(PlextorOnE);
        _settings.ReadOffsetInput = 5000;

        _settings.ReadOffsetInput = 667;

        _settings.HasReadOffsetError.Should().BeFalse();
        _settings.GetReadOffset(PlextorOnE).Should().Be(667);
    }

    [Fact]
    public async Task ClearingTheOffsetReturnsItToNotSet()
    {
        await DetectAsync(PlextorOnE);
        _settings.ReadOffsetInput = 30;

        _settings.ClearReadOffsetCommand.Execute(null);

        double.IsNaN(_settings.ReadOffsetInput).Should().BeTrue();
        _settings.GetReadOffset(PlextorOnE).Should().BeNull();
        (await SaveAndRestoreAsync()).GetReadOffset(PlextorOnE).Should().BeNull();
    }

    [Fact]
    public async Task ADriveWithoutAModelCannotHaveAnOffset()
    {
        await DetectAsync(UnknownOnG);

        _settings.CanEditReadOffset.Should().BeFalse();
        _settings.ClearReadOffsetCommand.CanExecute(null).Should().BeFalse();
        _settings.ReadOffsetState.Should().Be(UiText.Get("ReadOffsetNoModel"));
        _settings.ReadOffsetInput = 30;
        _settings.GetReadOffset(UnknownOnG).Should().BeNull();
    }

    [Fact]
    public async Task OffsetsOfDrivesThatAreNotConnectedAreKeptOnSave()
    {
        _store.LoadAsync().Returns(new AppPreferences(Path.GetTempPath(), 0, [],
            [new DriveOffsetPreference(AsusOnF.Model!.Key, 6)]));
        await _settings.InitializeAsync();
        await DetectAsync(PlextorOnE);
        _settings.ReadOffsetInput = 30;

        var restored = await SaveAndRestoreAsync();

        restored.GetReadOffset(AsusOnF).Should().Be(6);
        restored.GetReadOffset(PlextorOnE).Should().Be(30);
    }

    [Fact]
    public async Task SavedOffsetsOutOfRangeAreTreatedAsNotSet()
    {
        _store.LoadAsync().Returns(new AppPreferences(Path.GetTempPath(), 0, [],
            [new DriveOffsetPreference(Plextor.Key, 5000), new DriveOffsetPreference(" ", 6)]));

        await _settings.InitializeAsync();

        _settings.GetReadOffset(PlextorOnE).Should().BeNull();
    }

    [Fact]
    public async Task LoadingShowsTheSavedOffsetOfTheSelectedDrive()
    {
        await DetectAsync(PlextorOnE);
        _store.LoadAsync().Returns(new AppPreferences(Path.GetTempPath(), 0, [],
            [new DriveOffsetPreference(Plextor.Key, -472)]));

        await _settings.InitializeAsync();

        _settings.ReadOffsetInput.Should().Be(-472);
        _settings.ReadOffsetState.Should().Be(UiText.Get("ReadOffsetSet", "-472"));
    }

    [Fact]
    public async Task TheAccurateRipFlagIsOffByDefaultAndSavedUnchanged()
    {
        _settings.AccurateRipEnabled.Should().BeFalse();

        await _settings.SaveCommand.ExecuteAsync(null);

        await _store.Received(1).SaveAsync(Arg.Is<AppPreferences>(p => !p.AccurateRipEnabled));
    }

    [Fact]
    public async Task LockedSettingsCannotChangeTheOffsetOrDetectDrives()
    {
        await DetectAsync(PlextorOnE);

        _settings.IsLocked = true;

        _settings.CanEditReadOffset.Should().BeFalse();
        _settings.ClearReadOffsetCommand.CanExecute(null).Should().BeFalse();
        _settings.DetectDrivesCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void TheGuidancePointsToTheAccurateRipDriveOffsetsList()
    {
        SettingsViewModel.DriveOffsetsListUri.AbsoluteUri.Should().Be("https://www.accuraterip.com/driveoffsets.htm");
    }
}
