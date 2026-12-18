using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;
using static ArchiveOne.Infrastructure.Hardware.WindowsDriveDetectionService;

namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// Tests for the drive selection of <see cref="WindowsDriveDetectionService"/>.
/// </summary>
public class WindowsDriveDetectionServiceTests
{
    [Fact]
    public void SelectCdDrives_ShouldListCdRomDriveWithoutDisc()
    {
        // A CD drive without a disc is not "ready"; it must still be listed so that the
        // user is told there is no disc (NoDisc) rather than that there is no drive (NoDrive).
        var drives = SelectCdDrives([new DriveDescriptor(@"E:\", DriveType.CDRom)]);

        drives.Should().Equal(new CdDriveInfo(@"\\.\E:", "E: - CD-ROM Drive"));
    }

    [Fact]
    public void SelectCdDrives_ShouldListOnlyCdRomDrives()
    {
        var drives = SelectCdDrives(
        [
            new DriveDescriptor(@"C:\", DriveType.Fixed),
            new DriveDescriptor(@"D:\", DriveType.CDRom),
            new DriveDescriptor(@"F:\", DriveType.Removable),
            new DriveDescriptor(@"G:\", DriveType.CDRom),
            new DriveDescriptor(@"Z:\", DriveType.Network)
        ]);

        drives.Select(d => d.DevicePath).Should().Equal(@"\\.\D:", @"\\.\G:");
    }

    [Fact]
    public void SelectCdDrives_ShouldReturnEmpty_WhenThereAreNoCdRomDrives()
    {
        var drives = SelectCdDrives([new DriveDescriptor(@"C:\", DriveType.Fixed)]);

        drives.Should().BeEmpty();
    }
}

/// <summary>
/// Tests for the drive model lookup of <see cref="WindowsDriveDetectionService"/>.
/// </summary>
public class WindowsDriveDetectionServiceModelTests
{
    private static readonly CdDriveInfo Drive = new(@"\\.\E:", "E: - CD-ROM Drive");

    [Fact]
    public void AddModels_NamesTheDriveAfterItsModel()
    {
        var model = DriveModel.TryCreate("PLEXTOR", "DVDR   PX-716A", "1.11")!;
        var service = new WindowsDriveDetectionService(_ => Result<DriveModel>.Success(model), null);

        var drives = service.AddModels([Drive]);

        drives.Should().Equal(Drive with { DisplayName = "E: - PLEXTOR DVDR   PX-716A", Model = model });
    }

    [Fact]
    public void AddModels_KeepsTheDriveWithoutAModel_AndLogs_WhenTheQueryFails()
    {
        var logger = new RecordingLogger();
        var service = new WindowsDriveDetectionService(
            _ => Result<DriveModel>.Failure(new Error(ErrorCodes.ReadError, "Win32 error: 5")), logger);

        var drives = service.AddModels([Drive]);

        drives.Should().Equal(Drive);
        drives[0].Model.Should().BeNull();
        logger.Entries.Should().ContainSingle(e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning
            && e.Message.Contains(@"\\.\E:") && e.Message.Contains("Win32 error: 5"));
    }

    [Fact]
    public void AddModels_KeepsTheDriveWithoutAModel_WhenTheQueryThrows()
    {
        var service = new WindowsDriveDetectionService(_ => throw new IOException("device gone"), new RecordingLogger());

        service.AddModels([Drive]).Should().Equal(Drive);
    }
}
