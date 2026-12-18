using System.Runtime.InteropServices;

namespace ArchiveOne.Infrastructure.Hardware.Native;

/// <summary>
/// P/Invoke declarations for Windows CD-ROM API (IOCTL).
/// </summary>
internal static partial class NativeMethods
{
    // IOCTL codes for CD-ROM operations
    internal const uint IOCTL_CDROM_READ_TOC = 0x00024000;
    internal const uint IOCTL_CDROM_READ_TOC_EX = 0x00024054;
    internal const uint IOCTL_CDROM_RAW_READ = 0x0002403E;

    // CTL_CODE(IOCTL_STORAGE_BASE 0x2D, 0x0500, METHOD_BUFFERED, FILE_ANY_ACCESS): needs no
    // read access, so the device can be opened with dwDesiredAccess = 0.
    // https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-ioctl_storage_query_property
    internal const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;

    // File access flags
    internal const uint GENERIC_READ = 0x80000000;
    internal const uint FILE_SHARE_READ = 0x00000001;
    internal const uint FILE_SHARE_WRITE = 0x00000002;
    internal const uint OPEN_EXISTING = 3;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(IntPtr hObject);
}
