using ArchiveOne.Application.DTOs;

namespace ArchiveOne.Application.DTOs;

public record AppSettings
{
    public string DefaultOutputDirectory { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "ArchiveOne");
    public string Theme { get; init; } = "System";
    public List<EncoderSettings> EncoderSettings { get; init; } = [];
}
