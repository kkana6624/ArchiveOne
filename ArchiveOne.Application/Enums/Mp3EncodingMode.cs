namespace ArchiveOne.Application.Enums;

/// <summary>
/// MP3 encoding mode.
/// </summary>
public enum Mp3EncodingMode
{
    /// <summary>
    /// Constant Bit Rate - fixed bitrate throughout the file.
    /// </summary>
    CBR,

    /// <summary>
    /// Variable Bit Rate - bitrate varies based on complexity.
    /// </summary>
    VBR,

    /// <summary>
    /// Average Bit Rate - targets an average bitrate.
    /// </summary>
    ABR
}
