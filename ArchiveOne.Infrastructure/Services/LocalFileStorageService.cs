using ArchiveOne.Application.Interfaces;

namespace ArchiveOne.Infrastructure.Services;

public class LocalFileStorageService : IFileStorageService
{
    public void CreateDirectory(string path)
    {
        Directory.CreateDirectory(path);
    }

    public void DeleteFile(string path)
    {
        File.Delete(path);
    }

    public bool Exists(string path)
    {
        return File.Exists(path);
    }
}
