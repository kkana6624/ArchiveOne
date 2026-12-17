using FluentAssertions;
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
