using System.Runtime.InteropServices;
using FluentAssertions;
using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Tests.Infrastructure.Hardware.Native;

/// <summary>
/// Tests for RAW_READ_INFO structure.
/// </summary>
public sealed class RawReadInfoTests
{
    [Fact]
    public void RAW_READ_INFO_ShouldHaveCorrectSize()
    {
        // Act
        int size = Marshal.SizeOf<RAW_READ_INFO>();

        // Assert
        // 8 bytes (long) + 4 bytes (uint) + 1 byte (byte) + 3 bytes padding = 16 bytes
        size.Should().Be(16, "RAW_READ_INFO should be 16 bytes with proper alignment");
    }

    [Fact]
    public void RAW_READ_INFO_ShouldHaveCorrectFieldOffsets()
    {
        // Arrange
        var readInfo = new RAW_READ_INFO
        {
            DiskOffset = 0x123456789ABCDEF0,
            SectorCount = 0x12345678,
            TrackMode = 0x01
        };

        // Act - Marshal to unmanaged memory
        IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf<RAW_READ_INFO>());
        try
        {
            Marshal.StructureToPtr(readInfo, ptr, false);

            // Read back individual fields
            long diskOffset = Marshal.ReadInt64(ptr, 0);
            uint sectorCount = (uint)Marshal.ReadInt32(ptr, 8);
            byte trackMode = Marshal.ReadByte(ptr, 12);

            // Assert
            diskOffset.Should().Be(0x123456789ABCDEF0);
            sectorCount.Should().Be(0x12345678);
            trackMode.Should().Be(0x01);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [Fact]
    public void RAW_READ_INFO_ShouldInitializeWithCorrectValues()
    {
        // Arrange & Act
        var readInfo = new RAW_READ_INFO
        {
            DiskOffset = 150 * 2048, // First audio track
            SectorCount = 1,
            TrackMode = 0x01
        };

        // Assert
        readInfo.DiskOffset.Should().Be(307200);
        readInfo.SectorCount.Should().Be(1);
        readInfo.TrackMode.Should().Be(0x01);
    }
}
