namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents information about a CD drive.
/// </summary>
public sealed record CdDriveInfo(
    string DevicePath,
    string DisplayName)
{
    /// <summary>
    /// Gets the device path of the drive (e.g., "\\.\E:").
    /// </summary>
    public string DevicePath { get; init; } = DevicePath;

    /// <summary>
    /// Gets the display name of the drive (e.g., "E: - CD-ROM Drive").
    /// </summary>
    public string DisplayName { get; init; } = DisplayName;

    /// <summary>
    /// Gets the drive letter without colon (e.g., "E").
    /// </summary>
    public string DriveLetter => DevicePath.TrimStart('\\', '.').TrimEnd(':');
}
