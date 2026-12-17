using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Metadata;

/// <summary>
/// TagLib# implementation of ITagWriter for writing metadata tags to audio files.
/// Supports MP3, FLAC, and WAV formats.
/// </summary>
public sealed class TagLibWriter : ITagWriter
{
    private const string ArchiveOneUuidKey = "ARCHIVEONE_UUID";

    // MusicBrainz Picard tag mapping:
    // https://picard-docs.musicbrainz.org/en/appendices/tag_mapping.html
    // LegacyKey is the TXXX description / Vorbis field ArchiveOne wrote before.
    private static readonly TagKey RecordingIdKey =
        new("MUSICBRAINZ_TRACKID", Id3FrameKind.UniqueFileId, "http://musicbrainz.org", "MUSICBRAINZ_RECORDINGID");
    private static readonly TagKey ReleaseIdKey =
        new("MUSICBRAINZ_ALBUMID", Id3FrameKind.UserText, "MusicBrainz Album Id", "MUSICBRAINZ_RELEASEID");
    private static readonly TagKey ArtistIdKey =
        new("MUSICBRAINZ_ARTISTID", Id3FrameKind.UserText, "MusicBrainz Artist Id", "MUSICBRAINZ_ARTISTID");
    private static readonly TagKey IsrcKey = new("ISRC", Id3FrameKind.Text, "TSRC", "ISRC");
    private static readonly TagKey LabelKey = new("LABEL", Id3FrameKind.Text, "TPUB", "LABEL");
    private static readonly TagKey CatalogNumberKey =
        new("CATALOGNUMBER", Id3FrameKind.UserText, "CATALOGNUMBER", "CATALOGNUMBER");
    private static readonly TagKey BarcodeKey = new("BARCODE", Id3FrameKind.UserText, "BARCODE", "BARCODE");

    private enum Id3FrameKind { UserText, Text, UniqueFileId }

    /// <summary>Where one field lives in each tag format, and its pre-Picard key.</summary>
    private sealed record TagKey(string VorbisField, Id3FrameKind Id3Kind, string Id3Key, string LegacyKey)
    {
        public bool HasLegacyVorbisField => LegacyKey != VorbisField;
        public bool HasLegacyId3Frame => Id3Kind != Id3FrameKind.UserText || LegacyKey != Id3Key;
    }

    private readonly ILogger<TagLibWriter> _logger;

    /// <inheritdoc/>
    public IReadOnlyList<string> SupportedExtensions { get; } =
        new[] { ".mp3", ".flac", ".wav" }.ToList().AsReadOnly();

    /// <summary>
    /// Initializes a new instance of the <see cref="TagLibWriter"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public TagLibWriter(ILogger<TagLibWriter> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public Result WriteMetadata(string filePath, TrackMetadata metadata)
    {
        try
        {
            // Validate file exists
            if (!File.Exists(filePath))
            {
                return Result.Failure(
                    new Error(
                        ErrorCodes.FileNotFound,
                        $"File not found: {filePath}")
                );
            }

            // Validate file extension
            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            if (!SupportedExtensions.Contains(extension))
            {
                return Result.Failure(
                    new Error(
                        ErrorCodes.UnsupportedFormat,
                        $"Unsupported file format: {extension}")
                );
            }

            _logger.LogInformation("Writing metadata to: {File}", filePath);

            // Open file with TagLib#
            using var file = TagLib.File.Create(filePath);
            // WAV can carry an ID3v2 chunk; RIFF INFO alone cannot store the UUID.
            if (file is TagLib.Riff.File) file.GetTag(TagLib.TagTypes.Id3v2, true);
            var tag = file.Tag;

            // Write standard tags
            tag.Title = metadata.Title;
            tag.Performers = new[] { metadata.Artist };
            tag.Album = metadata.Album;
            tag.AlbumArtists = metadata.AlbumArtist != null
                ? new[] { metadata.AlbumArtist }
                : null;
            tag.Track = (uint)metadata.TrackNumber;
            tag.Disc = (uint)(metadata.DiscNumber ?? 0);
            tag.DiscCount = (uint)(metadata.TotalDiscs ?? 0);
            tag.TrackCount = metadata.TotalTracks.HasValue
                ? (uint)metadata.TotalTracks.Value
                : 0;
            tag.Year = metadata.Year.HasValue
                ? (uint)metadata.Year.Value
                : 0;
            tag.Genres = metadata.Genre != null
                ? new[] { metadata.Genre }
                : null;
            tag.Comment = metadata.Comment;

            // Write custom tags (UUID Anchor System)
            WriteCustomTag(file, ArchiveOneUuidKey, metadata.ArchiveOneId.ToString());
            WriteField(file, RecordingIdKey, metadata.MusicBrainzRecordingId);
            WriteField(file, ReleaseIdKey, metadata.MusicBrainzReleaseId);
            WriteField(file, ArtistIdKey, metadata.MusicBrainzArtistId);
            WriteField(file, IsrcKey, metadata.Isrc);
            WriteField(file, BarcodeKey, metadata.Barcode);
            WriteField(file, CatalogNumberKey, metadata.CatalogNumber);
            WriteField(file, LabelKey, metadata.Label);

            // Save changes
            file.Save();

            _logger.LogInformation("Successfully wrote metadata to: {File}", filePath);

            return Result.Success();
        }
        catch (TagLib.CorruptFileException ex)
        {
            _logger.LogError(ex, "Corrupted file: {File}", filePath);
            return Result.Failure(
                new Error(
                    ErrorCodes.TagWriteError,
                    $"File is corrupted or not a valid audio file: {ex.Message}")
            );
        }
        catch (TagLib.UnsupportedFormatException ex)
        {
            _logger.LogError(ex, "Unsupported format: {File}", filePath);
            return Result.Failure(
                new Error(
                    ErrorCodes.UnsupportedFormat,
                    $"File format is not supported: {ex.Message}")
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write metadata to: {File}", filePath);
            return Result.Failure(
                new Error(
                    ErrorCodes.TagWriteError,
                    $"Tag write failed: {ex.Message}")
            );
        }
    }

    /// <inheritdoc/>
    public Result<TrackMetadata> ReadMetadata(string filePath)
    {
        try
        {
            // Validate file exists
            if (!File.Exists(filePath))
            {
                return Result<TrackMetadata>.Failure(
                    new Error(
                        ErrorCodes.FileNotFound,
                        $"File not found: {filePath}")
                );
            }

            _logger.LogInformation("Reading metadata from: {File}", filePath);

            // Open file with TagLib#
            using var file = TagLib.File.Create(filePath);
            var tag = file.Tag;

            // Read custom tags (UUID Anchor System)
            var uuidString = ReadCustomTag(file, ArchiveOneUuidKey);
            if (!Guid.TryParse(uuidString, out var archiveOneId))
            {
                _logger.LogInformation("No ArchiveOne UUID in: {File}", filePath);
                return Result<TrackMetadata>.Failure(
                    new Error(
                        ErrorCodes.NoArchiveOneId,
                        $"File does not contain an ArchiveOne UUID: {filePath}")
                );
            }

            // Read standard tags
            var metadata = new TrackMetadata
            {
                Title = tag.Title ?? "Unknown",
                Artist = tag.FirstPerformer ?? "Unknown",
                Album = tag.Album ?? "Unknown",
                AlbumArtist = tag.FirstAlbumArtist,
                TrackNumber = (int)tag.Track,
                DiscNumber = tag.Disc > 0 ? (int)tag.Disc : null,
                TotalDiscs = tag.DiscCount > 0 ? (int)tag.DiscCount : null,
                TotalTracks = tag.TrackCount > 0 ? (int)tag.TrackCount : null,
                Year = tag.Year > 0 ? (int)tag.Year : null,
                Genre = tag.FirstGenre,
                Duration = file.Properties.Duration,
                Comment = tag.Comment,
                
                // Custom tags
                ArchiveOneId = archiveOneId,
                MusicBrainzRecordingId = ReadField(file, RecordingIdKey),
                MusicBrainzReleaseId = ReadField(file, ReleaseIdKey),
                MusicBrainzArtistId = ReadField(file, ArtistIdKey),
                Isrc = ReadField(file, IsrcKey),
                Barcode = ReadField(file, BarcodeKey),
                CatalogNumber = ReadField(file, CatalogNumberKey),
                Label = ReadField(file, LabelKey)
            };

            _logger.LogInformation("Successfully read metadata from: {File}", filePath);

            return Result<TrackMetadata>.Success(metadata);
        }
        catch (TagLib.CorruptFileException ex)
        {
            _logger.LogError(ex, "Corrupted file: {File}", filePath);
            return Result<TrackMetadata>.Failure(
                new Error(
                    ErrorCodes.TagReadError,
                    $"File is corrupted or not a valid audio file: {ex.Message}")
            );
        }
        catch (TagLib.UnsupportedFormatException ex)
        {
            _logger.LogError(ex, "Unsupported format: {File}", filePath);
            return Result<TrackMetadata>.Failure(
                new Error(
                    ErrorCodes.UnsupportedFormat,
                    $"File format is not supported: {ex.Message}")
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read metadata from: {File}", filePath);
            return Result<TrackMetadata>.Failure(
                new Error(
                    ErrorCodes.TagReadError,
                    $"Tag read failed: {ex.Message}")
            );
        }
    }

    /// <summary>
    /// Writes a field under its Picard key and removes its legacy key, so a file
    /// never holds two values for it. A null value keeps the value already in
    /// the file (moved from the legacy key if needed).
    /// </summary>
    private static void WriteField(TagLib.File file, TagKey key, string? value)
    {
        value ??= ReadField(file, key);

        if (file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3Tag)
        {
            if (key.HasLegacyId3Frame
                && TagLib.Id3v2.UserTextInformationFrame.Get(id3Tag, key.LegacyKey, false) is { } legacy)
            {
                id3Tag.RemoveFrame(legacy);
            }

            if (value == null) return;
            switch (key.Id3Kind)
            {
                case Id3FrameKind.UniqueFileId:
                    TagLib.Id3v2.UniqueFileIdentifierFrame.Get(id3Tag, key.Id3Key, true).Identifier =
                        TagLib.ByteVector.FromString(value, TagLib.StringType.Latin1);
                    break;
                case Id3FrameKind.Text:
                    id3Tag.SetTextFrame(key.Id3Key, value);
                    break;
                default:
                    TagLib.Id3v2.UserTextInformationFrame.Get(id3Tag, key.Id3Key, true).Text = new[] { value };
                    break;
            }
            return;
        }

        if (file.GetTag(TagLib.TagTypes.Xiph) is TagLib.Ogg.XiphComment vorbisTag)
        {
            if (key.HasLegacyVorbisField) vorbisTag.RemoveField(key.LegacyKey);
            if (value != null) vorbisTag.SetField(key.VorbisField, value);
        }
    }

    /// <summary>
    /// Reads a field from its Picard key, falling back to the legacy ArchiveOne key.
    /// </summary>
    private static string? ReadField(TagLib.File file, TagKey key)
    {
        if (file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3Tag)
        {
            var value = key.Id3Kind switch
            {
                Id3FrameKind.UniqueFileId => TagLib.Id3v2.UniqueFileIdentifierFrame
                    .Get(id3Tag, key.Id3Key, false)?.Identifier.ToString(TagLib.StringType.Latin1),
                Id3FrameKind.Text => id3Tag.GetTextAsString(key.Id3Key),
                _ => TagLib.Id3v2.UserTextInformationFrame.Get(id3Tag, key.Id3Key, false)?.Text.FirstOrDefault()
            };
            if (!string.IsNullOrEmpty(value) || !key.HasLegacyId3Frame) return NullIfEmpty(value);
            return NullIfEmpty(TagLib.Id3v2.UserTextInformationFrame.Get(id3Tag, key.LegacyKey, false)?.Text.FirstOrDefault());
        }

        if (file.GetTag(TagLib.TagTypes.Xiph) is TagLib.Ogg.XiphComment vorbisTag)
        {
            var value = vorbisTag.GetFirstField(key.VorbisField);
            if (!string.IsNullOrEmpty(value) || !key.HasLegacyVorbisField) return NullIfEmpty(value);
            return NullIfEmpty(vorbisTag.GetFirstField(key.LegacyKey));
        }

        return null;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>
    /// Writes a custom tag to the audio file.
    /// Supports ID3v2 (MP3) and Vorbis Comment (FLAC).
    /// </summary>
    private void WriteCustomTag(TagLib.File file, string key, string value)
    {
        // Try to get ID3v2 tag (MP3)
        var id3Tag = file.GetTag(TagLib.TagTypes.Id3v2) as TagLib.Id3v2.Tag;
        if (id3Tag != null)
        {
            // ID3v2: TXXX frame (User-defined text information)
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(
                id3Tag, key, true);
            frame.Text = new[] { value };
            return;
        }

        // Try to get Vorbis Comment tag (FLAC)
        var vorbisTag = file.GetTag(TagLib.TagTypes.Xiph) as TagLib.Ogg.XiphComment;
        if (vorbisTag != null)
        {
            // Vorbis Comment: Custom field
            vorbisTag.SetField(key, value);
            return;
        }
        
        // WAV (RIFF INFO) doesn't support custom tags natively
    }

    /// <summary>
    /// Reads a custom tag from the audio file.
    /// </summary>
    private string? ReadCustomTag(TagLib.File file, string key)
    {
        // Try to read from ID3v2 tag (MP3)
        var id3Tag = file.GetTag(TagLib.TagTypes.Id3v2) as TagLib.Id3v2.Tag;
        if (id3Tag != null)
        {
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(
                id3Tag, key, false);
            return frame?.Text.FirstOrDefault();
        }

        // Try to read from Vorbis Comment tag (FLAC)
        var vorbisTag = file.GetTag(TagLib.TagTypes.Xiph) as TagLib.Ogg.XiphComment;
        if (vorbisTag != null)
        {
            return vorbisTag.GetFirstField(key);
        }

        return null;
    }
}
