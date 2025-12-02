namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Service for abstract file storage operations.
/// </summary>
public interface IFileStorageService
{
    /// <summary>
    /// Creates a directory if it does not exist.
    /// </summary>
    /// <param name="path">The directory path.</param>
    Task CreateDirectoryAsync(string path);

    /// <summary>
    /// Deletes a file if it exists.
    /// </summary>
    /// <param name="path">The file path.</param>
    Task DeleteFileAsync(string path);

    /// <summary>
    /// Checks if a file exists.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>True if the file exists, false otherwise.</returns>
    Task<bool> ExistsAsync(string path);

    /// <summary>
    /// Creates or overwrites a file and returns a stream for writing.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="access">File access mode.</param>
    /// <param name="share">File share mode.</param>
    /// <param name="mode">File mode.</param>
    /// <returns>A writable stream.</returns>
    Task<Stream> CreateFileStreamAsync(
        string path,
        FileAccess access,
        FileShare share,
        FileMode mode);

    /// <summary>
    /// Moves a file from source to destination, optionally overwriting the destination.
    /// </summary>
    /// <param name="sourceFileName">The source file path.</param>
    /// <param name="destFileName">The destination file path.</param>
    /// <param name="overwrite">True to overwrite the destination file if it exists; otherwise, false.</param>
    Task MoveFileAsync(string sourceFileName, string destFileName, bool overwrite);
}
