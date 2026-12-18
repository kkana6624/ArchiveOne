using System.Runtime.InteropServices;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Queries a drive's vendor, product and revision with IOCTL_STORAGE_QUERY_PROPERTY
/// (StorageDeviceProperty). The buffer is parsed by <see cref="StorageDeviceDescriptor"/>.
/// </summary>
internal static class StorageDeviceQuery
{
    /// <summary>Large enough for the descriptor and its strings on typical drives.</summary>
    private const int InitialBufferSize = 1024;

    /// <summary>Upper bound for a descriptor size reported by the driver.</summary>
    private const int MaximumBufferSize = 64 * 1024;

    /// <summary>Reads the model of the drive at <paramref name="devicePath"/> (e.g. <c>\\.\E:</c>).</summary>
    /// <returns>The model, or a failure describing why it could not be read.</returns>
    internal static Result<DriveModel> QueryModel(string devicePath)
    {
        // The IOCTL is FILE_ANY_ACCESS, so no read access (and no administrator rights) is needed.
        var raw = NativeMethods.CreateFile(devicePath, 0,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
            IntPtr.Zero, NativeMethods.OPEN_EXISTING, 0, IntPtr.Zero);
        using var handle = new SafeDriveHandle(raw);
        if (handle.IsInvalid)
            return Failure($"Failed to open {devicePath}. Win32 error: {Marshal.GetLastWin32Error()}");

        var buffer = Query(handle, InitialBufferSize);
        if (buffer.IsFailure) return Result<DriveModel>.Failure(buffer.Error!.Value);
        var size = StorageDeviceDescriptor.ReadSize(buffer.Value);
        if (size > buffer.Value.Length && size <= MaximumBufferSize)
        {
            // The descriptor did not fit; ask again with the size it reported.
            buffer = Query(handle, size);
            if (buffer.IsFailure) return Result<DriveModel>.Failure(buffer.Error!.Value);
        }

        var model = StorageDeviceDescriptor.Parse(buffer.Value);
        return model is null
            ? Failure($"{devicePath} reported no product ID.")
            : Result<DriveModel>.Success(model);
    }

    private static Result<byte[]> Query(SafeDriveHandle handle, int bufferSize)
    {
        var query = new STORAGE_PROPERTY_QUERY
        {
            PropertyId = STORAGE_PROPERTY_QUERY.StorageDeviceProperty,
            QueryType = STORAGE_PROPERTY_QUERY.PropertyStandardQuery
        };
        var querySize = Marshal.SizeOf<STORAGE_PROPERTY_QUERY>();
        var input = Marshal.AllocHGlobal(querySize);
        var output = Marshal.AllocHGlobal(bufferSize);
        try
        {
            Marshal.StructureToPtr(query, input, false);
            if (!NativeMethods.DeviceIoControl(handle.DangerousGetHandle(), NativeMethods.IOCTL_STORAGE_QUERY_PROPERTY,
                    input, (uint)querySize, output, (uint)bufferSize, out var bytesReturned, IntPtr.Zero))
                return Result<byte[]>.Failure(new Error(ErrorCodes.ReadError,
                    $"IOCTL_STORAGE_QUERY_PROPERTY failed. Win32 error: {Marshal.GetLastWin32Error()}"));
            var bytes = new byte[Math.Min(bytesReturned, (uint)bufferSize)];
            Marshal.Copy(output, bytes, 0, bytes.Length);
            return Result<byte[]>.Success(bytes);
        }
        finally
        {
            Marshal.FreeHGlobal(output);
            Marshal.FreeHGlobal(input);
        }
    }

    private static Result<DriveModel> Failure(string message) =>
        Result<DriveModel>.Failure(new Error(ErrorCodes.ReadError, message));
}
