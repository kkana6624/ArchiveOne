using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Hardware.Native;

/// <summary>
/// Input structure for IOCTL_STORAGE_QUERY_PROPERTY (winioctl.h STORAGE_PROPERTY_QUERY):
/// <c>STORAGE_PROPERTY_ID PropertyId; STORAGE_QUERY_TYPE QueryType; BYTE AdditionalParameters[1];</c>
/// (12 bytes with padding).
/// https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-storage_property_query
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct STORAGE_PROPERTY_QUERY
{
    /// <summary>STORAGE_PROPERTY_ID.StorageDeviceProperty: returns a STORAGE_DEVICE_DESCRIPTOR.</summary>
    public const int StorageDeviceProperty = 0;

    /// <summary>STORAGE_QUERY_TYPE.PropertyStandardQuery: retrieves the descriptor.</summary>
    public const int PropertyStandardQuery = 0;

    public int PropertyId;
    public int QueryType;
    public byte AdditionalParameters;
}

/// <summary>
/// Reads the drive model from the output of IOCTL_STORAGE_QUERY_PROPERTY with
/// StorageDeviceProperty, a STORAGE_DEVICE_DESCRIPTOR followed by its strings.
/// </summary>
/// <remarks>
/// Layout (winioctl.h, all fields little-endian):
/// <code>
///  0 DWORD Version            4 DWORD Size
///  8 BYTE  DeviceType         9 BYTE  DeviceTypeModifier
/// 10 BOOLEAN RemovableMedia  11 BOOLEAN CommandQueueing
/// 12 DWORD VendorIdOffset    16 DWORD ProductIdOffset
/// 20 DWORD ProductRevisionOffset  24 DWORD SerialNumberOffset
/// 28 STORAGE_BUS_TYPE BusType     32 DWORD RawPropertiesLength
/// 36 BYTE  RawDeviceProperties[1]
/// </code>
/// Each *Offset is the byte offset from the start of the structure to a null-terminated ASCII
/// string, or zero when the device has no such string. Size is the total size of the
/// descriptor including the appended strings.
/// https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-storage_device_descriptor
/// </remarks>
internal static class StorageDeviceDescriptor
{
    /// <summary>The size of the STORAGE_DESCRIPTOR_HEADER (Version, Size) at the start.</summary>
    internal const int HeaderSize = 8;

    private const int SizeOffset = 4;
    private const int VendorIdOffsetField = 12;
    private const int ProductIdOffsetField = 16;
    private const int ProductRevisionOffsetField = 20;

    /// <summary>The fields up to and including ProductRevisionOffset must be present.</summary>
    private const int MinimumLength = ProductRevisionOffsetField + sizeof(uint);

    /// <summary>
    /// Reads the descriptor's Size field, the number of bytes the full descriptor needs.
    /// </summary>
    /// <returns>The size, or 0 when the buffer is shorter than the header.</returns>
    internal static int ReadSize(ReadOnlySpan<byte> buffer) =>
        buffer.Length < HeaderSize ? 0 : (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(buffer[SizeOffset..]), int.MaxValue);

    /// <summary>
    /// Parses the vendor, product and revision strings. Strings whose offset is zero or lies
    /// outside the returned data are treated as absent; the strings are trimmed of the
    /// padding of the fixed-length INQUIRY fields.
    /// </summary>
    /// <param name="buffer">The bytes returned by DeviceIoControl.</param>
    /// <returns>The model, or <c>null</c> when the buffer is too short or has no product ID.</returns>
    internal static DriveModel? Parse(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < MinimumLength) return null;
        // Only trust the bytes that are both returned and part of the descriptor.
        var size = ReadSize(buffer);
        if (size < MinimumLength) return null;
        var data = buffer[..Math.Min(buffer.Length, size)];
        return DriveModel.TryCreate(
            ReadString(data, VendorIdOffsetField),
            ReadString(data, ProductIdOffsetField),
            ReadString(data, ProductRevisionOffsetField));
    }

    private static string? ReadString(ReadOnlySpan<byte> data, int offsetField)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(data[offsetField..]);
        if (offset == 0 || offset >= (uint)data.Length) return null;
        var text = data[(int)offset..];
        var end = text.IndexOf((byte)0);
        if (end >= 0) text = text[..end];
        return Encoding.ASCII.GetString(text);
    }
}
