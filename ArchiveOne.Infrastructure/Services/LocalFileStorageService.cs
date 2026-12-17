using ArchiveOne.Application.Interfaces;

namespace ArchiveOne.Infrastructure.Services;

/// <summary>
/// Implementation of file storage using System.IO.
/// </summary>
public sealed class LocalFileStorageService : IFileStorageService
{
    public Task MoveFileAsync(string source, string destination) => Task.Run(() => File.Move(source, destination, overwrite: false));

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
}
