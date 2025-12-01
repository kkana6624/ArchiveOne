namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a track record in the ArchiveOne database.
/// This entity tracks audio files even when they are moved or renamed.
/// </summary>
public sealed class TrackRecord
{
    /// <summary>
    /// Gets or sets the ArchiveOne unique identifier (primary key).
    /// </summary>
    public required Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the current file path.
    /// This is updated when the file is moved.
    /// </summary>
    public required string FilePath { get; set; }

    /// <summary>
    /// Gets or sets the file name (without path).
    /// </summary>
    public required string FileName { get; set; }

    /// <summary>
    /// Gets or sets the file extension.
    /// </summary>
    public required string FileExtension { get; set; }

    /// <summary>
    /// Gets or sets the file size in bytes.
    /// </summary>
    public required long FileSizeBytes { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 hash of the audio data (for verification).
    /// </summary>
    public string? FileHash { get; set; }

    /// <summary>
    /// Gets or sets the MusicBrainz DiscID.
    /// </summary>
    public string? DiscId { get; set; }

    /// <summary>
    /// Gets or sets the MusicBrainz recording ID.
    /// </summary>
    public string? MusicBrainzRecordingId { get; set; }

    /// <summary>
    /// Gets or sets the MusicBrainz release ID.
    /// </summary>
    public string? MusicBrainzReleaseId { get; set; }

    /// <summary>
    /// Gets or sets the track title.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    /// Gets or sets the artist name.
    /// </summary>
    public required string Artist { get; set; }

    /// <summary>
    /// Gets or sets the album title.
    /// </summary>
    public required string Album { get; set; }

    /// <summary>
    /// Gets or sets the track number.
    /// </summary>
    public required int TrackNumber { get; set; }

    /// <summary>
    /// Gets or sets the disc number (for multi-disc releases).
    /// </summary>
    public int? DiscNumber { get; set; }

    /// <summary>
    /// Gets or sets the track duration in milliseconds.
    /// </summary>
    public long? DurationMs { get; set; }

    /// <summary>
    /// Gets or sets the date and time when this record was created.
    /// </summary>
    public required DateTime CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the date and time when this record was last modified.
    /// </summary>
    public required DateTime LastModified { get; set; }

    /// <summary>
    /// Gets or sets the date and time when the file was last verified.
    /// </summary>
    public DateTime? LastVerified { get; set; }

    /// <summary>
    /// Creates a TrackRecord from TrackMetadata.
    /// </summary>
    public static TrackRecord FromMetadata(string filePath, TrackMetadata metadata)
    {
        var fileInfo = new FileInfo(filePath);
        var now = DateTime.UtcNow;

        return new TrackRecord
        {
            Id = metadata.ArchiveOneId,
            FilePath = filePath,
            FileName = fileInfo.Name,
            FileExtension = fileInfo.Extension,
            FileSizeBytes = fileInfo.Length,
            DiscId = null, // Will be set separately
            MusicBrainzRecordingId = metadata.MusicBrainzRecordingId,
            MusicBrainzReleaseId = metadata.MusicBrainzReleaseId,
            Title = metadata.Title,
            Artist = metadata.Artist,
            Album = metadata.Album,
            TrackNumber = metadata.TrackNumber,
            DiscNumber = metadata.DiscNumber,
            DurationMs = metadata.Duration.HasValue 
                ? (long)metadata.Duration.Value.TotalMilliseconds 
                : null,
            CreatedAt = now,
            LastModified = now
        };
    }

    /// <summary>
    /// Updates the file path (used when a file is moved).
    /// </summary>
    public void UpdateFilePath(string newFilePath)
    {
        var fileInfo = new FileInfo(newFilePath);
        FilePath = newFilePath;
        FileName = fileInfo.Name;
        FileSizeBytes = fileInfo.Length;
        LastModified = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the record as verified.
    /// </summary>
    public void MarkVerified()
    {
        LastVerified = DateTime.UtcNow;
    }
}
