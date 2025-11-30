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

            // TODO: Implement tag writing in Step 6.9
            _logger.LogWarning("Tag writing not yet implemented");

            return Result.Success();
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

            // TODO: Implement tag reading in Step 6.9
            _logger.LogWarning("Tag reading not yet implemented");

            return Result<TrackMetadata>.Failure(
                new Error(
                    ErrorCodes.TagReadError,
                    "Tag reading not yet implemented")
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
}
