using ArchiveOne.Application.DTOs;

namespace ArchiveOne.Application.Interfaces;

public interface ISettingsService
{
    AppSettings CurrentSettings { get; }
    Task<AppSettings> LoadAsync();
    Task SaveAsync(AppSettings settings);
}
