using System.Buffers.Binary;
using System.Text;
using ArchiveOne.Infrastructure.Hardware.Native;
using FluentAssertions;

namespace ArchiveOne.Tests.Infrastructure.Hardware.Native;

/// <summary>
/// Parses hand-built STORAGE_DEVICE_DESCRIPTOR buffers (winioctl.h layout: VendorIdOffset at 12,
/// ProductIdOffset at 16, ProductRevisionOffset at 20; strings appended after the 40-byte structure).
/// </summary>
public class StorageDeviceDescriptorTests
{
    private const int StructureSize = 40;

    /// <summary>Builds a descriptor with the given strings appended; a null string gets offset 0.</summary>
    private static byte[] Build(string? vendor, string? product, string? revision, int? sizeOverride = null)
    {
        var strings = new List<byte>();
        var offsets = new uint[3];
        var values = new[] { vendor, product, revision };
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is null) continue;
            offsets[i] = (uint)(StructureSize + strings.Count);
            strings.AddRange(Encoding.ASCII.GetBytes(values[i]!));
            strings.Add(0);
        }
        var buffer = new byte[StructureSize + strings.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0), StructureSize);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), (uint)(sizeOverride ?? buffer.Length));
        buffer[8] = 0x05; // DeviceType: CD/DVD (SCSI peripheral device type 5)
        buffer[10] = 1;   // RemovableMedia
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(12), offsets[0]);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(16), offsets[1]);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(20), offsets[2]);
        strings.CopyTo(buffer, StructureSize);
        return buffer;
    }

    [Fact]
    public void Parse_ReadsAndTrimsTheVendorProductAndRevision()
    {
        // INQUIRY fields are fixed-length and space-padded (vendor 8, product 16, revision 4)
        var model = StorageDeviceDescriptor.Parse(Build("PLEXTOR ", "DVDR   PX-716A  ", "1.11"));

        model.Should().NotBeNull();
        model!.Vendor.Should().Be("PLEXTOR");
        model.Product.Should().Be("DVDR   PX-716A");
        model.Revision.Should().Be("1.11");
    }

    [Fact]
    public void Parse_TreatsAZeroOffsetAsAbsent()
    {
        var model = StorageDeviceDescriptor.Parse(Build(null, "CDDVDW SH-224DB", null));

        model!.Vendor.Should().BeEmpty();
        model.Product.Should().Be("CDDVDW SH-224DB");
        model.Revision.Should().BeNull();
    }

    [Fact]
    public void Parse_ReturnsNull_WithoutAProductId()
    {
        StorageDeviceDescriptor.Parse(Build("ASUS", null, "1.00")).Should().BeNull();
    }

    [Fact]
    public void Parse_ReturnsNull_WhenTheBufferIsTooShort()
    {
        StorageDeviceDescriptor.Parse(Build("ASUS", "DRW-24D5MT", "1.00").AsSpan(0, 20)).Should().BeNull();
        StorageDeviceDescriptor.Parse([]).Should().BeNull();
    }

    [Fact]
    public void Parse_IgnoresAnOffsetBeyondTheReturnedData()
    {
        var buffer = Build("ASUS", "DRW-24D5MT", "1.00");
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(20), (uint)buffer.Length + 10);

        StorageDeviceDescriptor.Parse(buffer)!.Revision.Should().BeNull();
    }

    [Fact]
    public void Parse_IgnoresStringsBeyondTheDescriptorSize()
    {
        // Size covers only the structure: the appended strings are not part of the descriptor
        StorageDeviceDescriptor.Parse(Build("ASUS", "DRW-24D5MT", "1.00", sizeOverride: StructureSize))
            .Should().BeNull();
    }

    [Fact]
    public void Parse_ReadsAStringThatIsNotNullTerminatedUpToTheEndOfTheData()
    {
        var buffer = Build("ASUS", "DRW-24D5MT", "1.00");
        buffer[^1] = (byte)'X'; // overwrite the revision's terminator

        StorageDeviceDescriptor.Parse(buffer)!.Revision.Should().Be("1.00X");
    }

    [Fact]
    public void ReadSize_ReturnsTheDescriptorSizeFromTheHeader()
    {
        var buffer = Build("ASUS", "DRW-24D5MT", "1.00", sizeOverride: 2048);

        StorageDeviceDescriptor.ReadSize(buffer).Should().Be(2048);
        StorageDeviceDescriptor.ReadSize(buffer.AsSpan(0, 7)).Should().Be(0);
    }
}
