using System.Globalization;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.UseCases;

public class RipDiscUseCase : IRipDiscUseCase
{
    private readonly ITagWriter? _tagWriter;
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
        ILoggerFactory loggerFactory,
        ITagWriter? tagWriter = null)
    {
        _tagWriter = tagWriter;
        _cdDriveFactory = cdDriveFactory ?? throw new ArgumentNullException(nameof(cdDriveFactory));
        _encoderFactory = encoderFactory ?? throw new ArgumentNullException(nameof(encoderFactory));
        _fileStorageService = fileStorageService ?? throw new ArgumentNullException(nameof(fileStorageService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public async Task<Result> ExecuteAsync(
        CdDriveInfo driveInfo,
        IEnumerable<Track> tracks,
        IEnumerable<EncoderSettings> encoderSettings,
        string outputDirectory,
        IProgress<(int TrackNumber, PipelineProgress Progress)>? progress,
        CancellationToken ct,
        IReadOnlyDictionary<int, TrackMetadata>? metadata = null,
        Disc? disc = null,
        ReadOffset? readOffset = null)
    {
        if (tracks == null || !tracks.Any())
            return Result.Failure(new Error(ErrorCodes.InvalidOperation, "No tracks selected"));

        if (encoderSettings == null || !encoderSettings.Any())
            return Result.Failure(new Error(ErrorCodes.InvalidOperation, "No encoders selected"));

        // An offset that is not set (null) is read as 0. `readOffset` itself keeps the
        // distinction: step 4 reports such tracks as not verified (offset not set) and
        // skips the AccurateRip query (ADR 003 section 2.3).
        var readOffsetSamples = readOffset?.Samples ?? 0;
        OffsetReadContext readContext = OffsetReadContext.None;
        if (disc is null && readOffsetSamples != 0)
            return Result.Failure(new Error(ErrorCodes.InvalidOperation,
                "A non-zero read offset needs the disc layout to bound the shifted reads"));
        if (disc is not null)
        {
            var contextResult = OffsetReadContext.ForDisc(disc.Value, readOffsetSamples);
            if (contextResult.IsFailure) return Result.Failure(contextResult.Error!.Value);
            readContext = contextResult.Value;
        }

        try
        {
            _logger.LogInformation("Starting rip for {TrackCount} tracks to {OutputDirectory}", tracks.Count(), outputDirectory);
            _logger.LogInformation("Read offset: {ReadOffset}",
                readOffset is { } offset ? offset.Samples.ToString(CultureInfo.InvariantCulture) : "not set (reading with 0)");

            await _fileStorageService.CreateDirectoryAsync(outputDirectory);

            using var cdDrive = _cdDriveFactory.Create(driveInfo);

            // Note: SecureRipperService and RippingPipeline are instantiated here because they depend on the runtime-created cdDrive
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // Materialize tracks to avoid multiple enumeration
            var trackList = tracks.ToList();
            var settingsList = encoderSettings.ToList();

            foreach (var track in trackList)
            {
                if (ct.IsCancellationRequested)
                {
                    _logger.LogInformation("Ripping cancelled by user");
                    return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
                }

                _logger.LogInformation("Processing Track {TrackNumber}", track.Number);

                var encoders = new Dictionary<IEncoder, string>();
                var destinations = new Dictionary<string, string>();

                // Initialize encoders for this track
                foreach (var settings in settingsList)
                {
                    var fileName = $"Track{track.Number:D2}{settings.FileExtension}";
                    var destination = Path.Combine(outputDirectory, fileName);
                    if (await _fileStorageService.ExistsAsync(destination))
                        return Result.Failure(new Error(ErrorCodes.InvalidOperation, $"Output already exists: {destination}"));
                    // Keep the real extension for encoder and TagLib format detection.
                    var outputPath = Path.Combine(outputDirectory, $".{track.Number:D2}-{Guid.NewGuid():N}{settings.FileExtension}");
                    destinations.Add(outputPath, destination);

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
                    if (p.CurrentStage != PipelineStage.Completed) progress?.Report((track.Number, p));
                });

                Result result;
                try
                {
                    result = await pipeline.RipAndEncodeTrackAsync(track, encoders, readContext, trackProgress, ct);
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

                // Tag the completed temporary output before it becomes an archive file.
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (_tagWriter is not null && metadata?.TryGetValue(track.Number, out var tags) == true)
                    {
                        foreach (var path in encoders.Values)
                        {
                            var tagResult = await Task.Run(() => _tagWriter.WriteMetadata(path, tags), ct);
                            if (tagResult.IsFailure) return tagResult;
                        }
                    }
                    foreach (var path in encoders.Values)
                    {
                        ct.ThrowIfCancellationRequested();
                        await _fileStorageService.MoveFileAsync(path, destinations[path]);
                    }
                    progress?.Report((track.Number, new PipelineProgress { CurrentStage = PipelineStage.Completed, RippingProgress = default, EncodingProgress = Array.Empty<EncodingProgress>() }));
                }
                finally { await DeleteIncompleteFilesAsync(encoders.Values); }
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
