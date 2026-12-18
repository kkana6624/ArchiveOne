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

    /// <summary>
    /// Gets the drive model reported by the device, or <c>null</c> when it could not be read.
    /// Per-drive settings such as the read offset are keyed by it, so they cannot be stored
    /// for a drive without a model.
    /// </summary>
    public DriveModel? Model { get; init; }
}
