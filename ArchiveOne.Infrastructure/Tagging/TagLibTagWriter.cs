using Microsoft.Extensions.Logging;
using TagLib;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Tagging;

/// <summary>
/// TagLib# implementation of ITagWriter.
/// </summary>
public sealed class TagLibTagWriter : ITagWriter
{
    private const string ArchiveOneIdKey = "ArchiveOneId";
    private const string MusicBrainzRecordingIdKey = "MusicBrainz Recording Id";
    private const string MusicBrainzReleaseIdKey = "MusicBrainz Release Id";
    private const string MusicBrainzArtistIdKey = "MusicBrainz Artist Id";

    private readonly ILogger<TagLibTagWriter> _logger;

    public TagLibTagWriter(ILogger<TagLibTagWriter> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> SupportedExtensions { get; } = new[]
    {
        ".mp3", ".flac", ".wav", ".m4a", ".ogg", ".wma"
    }.AsReadOnly();

    /// <inheritdoc/>
    public Result WriteMetadata(string filePath, TrackMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Result.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "File path cannot be null or empty"));
        }

        if (!System.IO.File.Exists(filePath))
        {
            return Result.Failure(new Error(
                ErrorCodes.InvalidOperation,
                $"File not found: {filePath}"));
        }

        try
        {
            _logger.LogInformation("Writing metadata to file: {FilePath}", filePath);

            using var file = TagLib.File.Create(filePath);

            // Standard tags
            file.Tag.Title = metadata.Title;
            file.Tag.Performers = [metadata.Artist];
            file.Tag.Album = metadata.Album;
            file.Tag.Track = (uint)metadata.TrackNumber;

            if (metadata.AlbumArtist != null)
            {
                file.Tag.AlbumArtists = [metadata.AlbumArtist];
            }

            if (metadata.TotalTracks.HasValue)
            {
                file.Tag.TrackCount = (uint)metadata.TotalTracks.Value;
            }

            if (metadata.DiscNumber.HasValue)
            {
                file.Tag.Disc = (uint)metadata.DiscNumber.Value;
            }

            if (metadata.TotalDiscs.HasValue)
            {
                file.Tag.DiscCount = (uint)metadata.TotalDiscs.Value;
            }

            if (metadata.Year.HasValue)
            {
                file.Tag.Year = (uint)metadata.Year.Value;
            }

            if (!string.IsNullOrWhiteSpace(metadata.Genre))
            {
                file.Tag.Genres = [metadata.Genre];
            }

            if (!string.IsNullOrWhiteSpace(metadata.Comment))
            {
                file.Tag.Comment = metadata.Comment;
            }

            // Write format-specific custom tags
            WriteCustomTags(file, metadata);

            // Write cover art
            _logger.LogInformation("Cover art status: {HasCoverArt}, Length: {Length}",
                metadata.CoverArt != null, metadata.CoverArt?.Length ?? 0);

            if (metadata.CoverArt != null && metadata.CoverArt.Length > 0)
            {
                var pic = new TagLib.Picture(new TagLib.ByteVector(metadata.CoverArt))
                {
                    Type = TagLib.PictureType.FrontCover,
                    Description = "Cover Art",
                    MimeType = "image/jpeg"
                };
                file.Tag.Pictures = new TagLib.IPicture[] { pic };
            }

            // Save changes
            file.Save();

            _logger.LogInformation("Successfully wrote metadata to: {FilePath}", filePath);
            return Result.Success();
        }
        catch (UnsupportedFormatException ex)
        {
            _logger.LogError(ex, "Unsupported file format: {FilePath}", filePath);
            return Result.Failure(new Error(
                "UNSUPPORTED_FORMAT",
                $"Unsupported file format: {ex.Message}"));
        }
        catch (CorruptFileException ex)
        {
            _logger.LogError(ex, "Corrupt file: {FilePath}", filePath);
            return Result.Failure(new Error(
                "CORRUPT_FILE",
                $"File is corrupt or invalid: {ex.Message}"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write metadata to: {FilePath}", filePath);
            return Result.Failure(new Error(
                ErrorCodes.UnknownError,
                $"Failed to write metadata: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public Result<TrackMetadata> ReadMetadata(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Result<TrackMetadata>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "File path cannot be null or empty"));
        }

        if (!System.IO.File.Exists(filePath))
        {
            return Result<TrackMetadata>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                $"File not found: {filePath}"));
        }

        try
        {
            _logger.LogInformation("Reading metadata from file: {FilePath}", filePath);

            using var file = TagLib.File.Create(filePath);

            var archiveOneId = ReadArchiveOneId(file);
            if (!archiveOneId.HasValue)
            {
                return Result<TrackMetadata>.Failure(new Error(
                    "NO_ARCHIVEONE_ID",
                    "File does not contain ArchiveOne ID"));
            }

            var metadata = new TrackMetadata
            {
                Title = file.Tag.Title ?? "Unknown Title",
                Artist = file.Tag.FirstPerformer ?? "Unknown Artist",
                Album = file.Tag.Album ?? "Unknown Album",
                AlbumArtist = file.Tag.FirstAlbumArtist,
                TrackNumber = (int)file.Tag.Track,
                TotalTracks = file.Tag.TrackCount > 0 ? (int)file.Tag.TrackCount : null,
                DiscNumber = file.Tag.Disc > 0 ? (int)file.Tag.Disc : null,
                TotalDiscs = file.Tag.DiscCount > 0 ? (int)file.Tag.DiscCount : null,
                Year = file.Tag.Year > 0 ? (int)file.Tag.Year : null,
                Genre = file.Tag.FirstGenre,
                Duration = file.Properties.Duration,
                ArchiveOneId = archiveOneId.Value,
                MusicBrainzRecordingId = ReadCustomTag(file, MusicBrainzRecordingIdKey),
                MusicBrainzReleaseId = ReadCustomTag(file, MusicBrainzReleaseIdKey),
                MusicBrainzArtistId = ReadCustomTag(file, MusicBrainzArtistIdKey),
                Comment = file.Tag.Comment
            };

            _logger.LogInformation("Successfully read metadata from: {FilePath}", filePath);
            return Result<TrackMetadata>.Success(metadata);
        }
        catch (UnsupportedFormatException ex)
        {
            _logger.LogError(ex, "Unsupported file format: {FilePath}", filePath);
            return Result<TrackMetadata>.Failure(new Error(
                "UNSUPPORTED_FORMAT",
                $"Unsupported file format: {ex.Message}"));
        }
        catch (CorruptFileException ex)
        {
            _logger.LogError(ex, "Corrupt file: {FilePath}", filePath);
            return Result<TrackMetadata>.Failure(new Error(
                "CORRUPT_FILE",
                $"File is corrupt or invalid: {ex.Message}"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read metadata from: {FilePath}", filePath);
            return Result<TrackMetadata>.Failure(new Error(
                ErrorCodes.UnknownError,
                $"Failed to read metadata: {ex.Message}"));
        }
    }

    /// <summary>
    /// Writes format-specific custom tags.
    /// </summary>
    private void WriteCustomTags(TagLib.File file, TrackMetadata metadata)
    {
        if (file.Tag is TagLib.Id3v2.Tag id3Tag)
        {
            // MP3: ID3v2 TXXX frames
            WriteTxxxFrame(id3Tag, ArchiveOneIdKey, metadata.ArchiveOneId.ToString());

            if (metadata.MusicBrainzRecordingId != null)
            {
                WriteTxxxFrame(id3Tag, MusicBrainzRecordingIdKey, metadata.MusicBrainzRecordingId);
            }

            if (metadata.MusicBrainzReleaseId != null)
            {
                WriteTxxxFrame(id3Tag, MusicBrainzReleaseIdKey, metadata.MusicBrainzReleaseId);
            }

            if (metadata.MusicBrainzArtistId != null)
            {
                WriteTxxxFrame(id3Tag, MusicBrainzArtistIdKey, metadata.MusicBrainzArtistId);
            }

            if (metadata.Isrc != null)
            {
                WriteTxxxFrame(id3Tag, "ISRC", metadata.Isrc);
            }

            if (metadata.Barcode != null)
            {
                WriteTxxxFrame(id3Tag, "BARCODE", metadata.Barcode);
            }

            if (metadata.CatalogNumber != null)
            {
                WriteTxxxFrame(id3Tag, "CATALOGNUMBER", metadata.CatalogNumber);
            }

            if (metadata.Label != null)
            {
                WriteTxxxFrame(id3Tag, "LABEL", metadata.Label);
            }
        }
        else if (file.Tag is TagLib.Ogg.XiphComment xiphTag)
        {
            // FLAC/OGG: Vorbis Comments
            xiphTag.SetField(ArchiveOneIdKey.ToUpperInvariant(), metadata.ArchiveOneId.ToString());

            if (metadata.MusicBrainzRecordingId != null)
            {
                xiphTag.SetField("MUSICBRAINZ_TRACKID", metadata.MusicBrainzRecordingId);
            }

            if (metadata.MusicBrainzReleaseId != null)
            {
                xiphTag.SetField("MUSICBRAINZ_ALBUMID", metadata.MusicBrainzReleaseId);
            }

            if (metadata.MusicBrainzArtistId != null)
            {
                xiphTag.SetField("MUSICBRAINZ_ARTISTID", metadata.MusicBrainzArtistId);
            }

            if (metadata.Isrc != null)
            {
                xiphTag.SetField("ISRC", metadata.Isrc);
            }

            if (metadata.Barcode != null)
            {
                xiphTag.SetField("BARCODE", metadata.Barcode);
            }

            if (metadata.CatalogNumber != null)
            {
                xiphTag.SetField("CATALOGNUMBER", metadata.CatalogNumber);
            }

            if (metadata.Label != null)
            {
                xiphTag.SetField("LABEL", metadata.Label);
            }
        }
        else if (file.Tag is TagLib.Riff.InfoTag infoTag)
        {
            // WAV: RIFF INFO tags (limited support)
            // Store ArchiveOne ID in comment field as fallback
            infoTag.Comment = $"{ArchiveOneIdKey}={metadata.ArchiveOneId}";
        }
    }

    /// <summary>
    /// Writes an ID3v2 TXXX (user text) frame.
    /// </summary>
    private static void WriteTxxxFrame(TagLib.Id3v2.Tag tag, string description, string value)
    {
        var frame = TagLib.Id3v2.UserTextInformationFrame.Get(tag, description, true);
        frame.Text = [value];
    }

    /// <summary>
    /// Reads the ArchiveOne ID from a file.
    /// </summary>
    private static Guid? ReadArchiveOneId(TagLib.File file)
    {
        var idString = ReadCustomTag(file, ArchiveOneIdKey);
        if (idString != null && Guid.TryParse(idString, out var guid))
        {
            return guid;
        }

        // Try reading from comment (WAV fallback)
        if (file.Tag.Comment?.Contains(ArchiveOneIdKey) == true)
        {
            var parts = file.Tag.Comment.Split('=');
            if (parts.Length == 2 && Guid.TryParse(parts[1], out guid))
            {
                return guid;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a custom tag value from a file.
    /// </summary>
    private static string? ReadCustomTag(TagLib.File file, string key)
    {
        if (file.Tag is TagLib.Id3v2.Tag id3Tag)
        {
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(id3Tag, key, false);
            return frame?.Text.FirstOrDefault();
        }

        if (file.Tag is TagLib.Ogg.XiphComment xiphTag)
        {
            var field = xiphTag.GetField(key.ToUpperInvariant());
            return field?.FirstOrDefault();
        }

        return null;
    }
}
