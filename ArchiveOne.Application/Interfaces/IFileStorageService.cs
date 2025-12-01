namespace ArchiveOne.Application.Interfaces;

public interface IFileStorageService
{
    void CreateDirectory(string path);
    void DeleteFile(string path);
    bool Exists(string path);
}
