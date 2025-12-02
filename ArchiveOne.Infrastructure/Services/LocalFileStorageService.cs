using ArchiveOne.Application.Interfaces;

namespace ArchiveOne.Infrastructure.Services;

/// <summary>
/// Implementation of file storage using System.IO.
/// </summary>
public sealed class LocalFileStorageService : IFileStorageService
{
    public Task CreateDirectoryAsync(string path)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        });
    }

    public Task DeleteFileAsync(string path)
    {
        return Task.Run(() =>
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        });
    }

    public Task<bool> ExistsAsync(string path)
    {
        return Task.Run(() => File.Exists(path));
    }

    public Task<Stream> CreateFileStreamAsync(
        string path,
        FileAccess access,
        FileShare share,
        FileMode mode)
    {
        return Task.Run<Stream>(() =>
        {
            // Ensure directory exists if we are creating a new file
            if (mode == FileMode.Create || mode == FileMode.CreateNew || mode == FileMode.OpenOrCreate)
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }

            return new FileStream(path, mode, access, share, bufferSize: 4096, useAsync: true);
        });
    }

    public Task MoveFileAsync(string sourceFileName, string destFileName, bool overwrite)
    {
        return Task.Run(() =>
        {
            var directory = Path.GetDirectoryName(destFileName);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Move(sourceFileName, destFileName, overwrite);
        });
    }
}
