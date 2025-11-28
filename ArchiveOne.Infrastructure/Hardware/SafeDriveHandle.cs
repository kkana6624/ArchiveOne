using Microsoft.Win32.SafeHandles;
using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Infrastructure.Hardware;

/// <summary>
/// Safe handle for CD-ROM drive handle.
/// </summary>
internal sealed class SafeDriveHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeDriveHandle() : base(true)
    {
    }

    public SafeDriveHandle(IntPtr handle) : base(true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle()
    {
        return NativeMethods.CloseHandle(handle);
    }
}
