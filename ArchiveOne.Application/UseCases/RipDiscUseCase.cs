using Microsoft.Extensions.Logging;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.UseCases;

public class RipDiscUseCase : IRipDiscUseCase
{
    private readonly ICdDriveFactory _cdDriveFactory;
    private readonly IEncoderFactory _encoderFactory;
    private readonly IFileStorageService _fileStorageService;
    private readonly ILogger<RipDiscUseCase> _logger;
    private readonly ILoggerFactory _loggerFactory;

    public RipDiscUseCase(
        ICdDriveFactory cdDriveFactory,
        IEncoderFactory encoderFactory,
        IFileStorageService fileStorageService,
        ILogger<RipDiscUseCase> logger,
        ILoggerFactory loggerFactory)
    {
        _cdDriveFactory = cdDriveFactory ?? throw new ArgumentNullException(nameof(cdDriveFactory));
        _encoderFactory = encoderFactory ?? throw new ArgumentNullException(nameof(encoderFactory));
        _fileStorageService = fileStorageService ?? throw new ArgumentNullException(nameof(fileStorageService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public async Task<Result> ExecuteAsync(
        CdDriveInfo driveInfo,
        IEnumerable<(Track Track, TrackMetadata? Metadata)> items,
        IEnumerable<EncoderSettings> encoderSettings,
        string outputDirectory,
        IProgress<(int TrackNumber, PipelineProgress Progress)>? progress,
        CancellationToken ct)
    {
        if (items == null || !items.Any())
            return Result.Failure(new Error(ErrorCodes.InvalidOperation, "No tracks selected"));

        if (encoderSettings == null || !encoderSettings.Any())
            return Result.Failure(new Error(ErrorCodes.InvalidOperation, "No encoders selected"));

        try
        {
            _logger.LogInformation("Starting rip for {TrackCount} tracks to {OutputDirectory}", items.Count(), outputDirectory);

            await _fileStorageService.CreateDirectoryAsync(outputDirectory);

            using var cdDrive = _cdDriveFactory.Create(driveInfo);

            // Note: SecureRipperService and RippingPipeline are instantiated here because they depend on the runtime-created cdDrive
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // Materialize tracks to avoid multiple enumeration
            var itemList = items.ToList();
            var settingsList = encoderSettings.ToList();

            foreach (var (track, metadata) in itemList)
            {
                if (ct.IsCancellationRequested)
                {
                    _logger.LogInformation("Ripping cancelled by user");
                    return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
                }

                _logger.LogInformation("Processing Track {TrackNumber}", track.Number);

                var encoders = new Dictionary<IEncoder, string>();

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

                var albumDirectory = Path.Combine(outputDirectory, sanitizedAlbumName);
                await _fileStorageService.CreateDirectoryAsync(albumDirectory);

                // Initialize encoders for this track
                foreach (var settings in settingsList)
                {
                    string fileName;
                    if (metadata != null)
                    {
                        var sanitizedTitle = SanitizeName(metadata.Title);
                        fileName = $"{track.Number:D2}. {sanitizedTitle}{settings.FileExtension}";
                    }
                    else
                    {
                        fileName = $"Track{track.Number:D2}{settings.FileExtension}";
                    }

                    var outputPath = Path.Combine(albumDirectory, fileName);

                    try
                    {
                        var encoder = _encoderFactory.Create(settings);
                        encoders[encoder] = outputPath;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to create encoder {EncoderName}", settings.EncoderName);
                        return Result.Failure(new Error(ErrorCodes.EncoderInitializationFailed, $"Failed to create encoder {settings.EncoderName}: {ex.Message}"));
                    }
                }

                var trackProgress = new Progress<PipelineProgress>(p =>
                {
                    progress?.Report((track.Number, p));
                });

                Result result;
                try
                {
                    result = await pipeline.RipAndEncodeTrackAsync(track, encoders, trackProgress, ct);
                }
                catch (Exception ex)
                {
                     _logger.LogError(ex, "Exception during pipeline execution for Track {TrackNumber}", track.Number);
                     result = Result.Failure(new Error(ErrorCodes.UnknownError, ex.Message));
                }

                if (result.IsFailure)
                {
                    if (result.Error!.Value.Code == ErrorCodes.OperationCancelled || ct.IsCancellationRequested)
                    {
                        _logger.LogInformation("Track {TrackNumber} cancelled", track.Number);
                        await DeleteIncompleteFilesAsync(encoders.Values);
                        return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
                    }
                    else
                    {
                        _logger.LogError("Failed to rip track {Number}: {Error}", track.Number, result.Error.Value.Message);
                        await DeleteIncompleteFilesAsync(encoders.Values);
                        return result;
                    }
                }
            }

            return Result.Success();
        }
        catch (OperationCanceledException)
        {
             return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Use case execution failed");
            return Result.Failure(new Error(ErrorCodes.UnknownError, ex.Message));
        }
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

    private async Task DeleteIncompleteFilesAsync(IEnumerable<string> filePaths)
    {
        foreach (var filePath in filePaths)
        {
            try
            {
                if (await _fileStorageService.ExistsAsync(filePath))
                {
                    await _fileStorageService.DeleteFileAsync(filePath);
                    _logger.LogInformation("Deleted incomplete file: {FilePath}", filePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete incomplete file: {FilePath}", filePath);
            }
        }
    }
}
