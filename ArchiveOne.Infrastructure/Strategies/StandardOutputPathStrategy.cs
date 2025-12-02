using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Strategies;

public class StandardOutputPathStrategy : IOutputPathStrategy
{
    public string GenerateRelativePath(Track track, TrackMetadata? metadata, string extension)
    {
        // Determine Album Directory
        string sanitizedAlbumName;
        if (metadata != null && !string.IsNullOrWhiteSpace(metadata.Album))
        {
            sanitizedAlbumName = SanitizeName(metadata.Album);
        }
        else
        {
            sanitizedAlbumName = "Unknown Album";
        }

        string fileName;
        if (metadata != null)
        {
            var sanitizedTitle = SanitizeName(metadata.Title);
            fileName = $"{track.Number:D2}. {sanitizedTitle}{extension}";
        }
        else
        {
            fileName = $"Track{track.Number:D2}{extension}";
        }

        return Path.Combine(sanitizedAlbumName, fileName);
    }

    private string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Unknown";

        var invalidChars = new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
        var sanitized = name;
        foreach (var c in invalidChars)
        {
            sanitized = sanitized.Replace(c, '_');
        }

        sanitized = sanitized.Trim();

        if (string.IsNullOrEmpty(sanitized))
            return "Unknown";

        return sanitized;
    }
}
