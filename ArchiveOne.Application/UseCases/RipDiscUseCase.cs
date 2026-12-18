using System.Globalization;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Application.UseCases;

public class RipDiscUseCase : IRipDiscUseCase
{
    private readonly ITagWriter? _tagWriter;
    private readonly IAccurateRipClient? _accurateRipClient;
    private readonly ICdDriveFactory _cdDriveFactory;
    private readonly IEncoderFactory _encoderFactory;
    private readonly IFileStorageService _fileStorageService;
    private readonly ILogger<RipDiscUseCase> _logger;
    private readonly ILoggerFactory _loggerFactory;

    /// <param name="accurateRipClient">The AccurateRip database client; without one, every
    /// lookup counts as disabled.</param>
    public RipDiscUseCase(
        ICdDriveFactory cdDriveFactory,
        IEncoderFactory encoderFactory,
        IFileStorageService fileStorageService,
        ILogger<RipDiscUseCase> logger,
        ILoggerFactory loggerFactory,
        ITagWriter? tagWriter = null,
        IAccurateRipClient? accurateRipClient = null)
    {
        _tagWriter = tagWriter;
        _accurateRipClient = accurateRipClient;
        _cdDriveFactory = cdDriveFactory ?? throw new ArgumentNullException(nameof(cdDriveFactory));
        _encoderFactory = encoderFactory ?? throw new ArgumentNullException(nameof(encoderFactory));
        _fileStorageService = fileStorageService ?? throw new ArgumentNullException(nameof(fileStorageService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public async Task<Result<RipDiscReport>> ExecuteAsync(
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
            return Result<RipDiscReport>.Failure(new Error(ErrorCodes.InvalidOperation, "No tracks selected"));

        if (encoderSettings == null || !encoderSettings.Any())
            return Result<RipDiscReport>.Failure(new Error(ErrorCodes.InvalidOperation, "No encoders selected"));

        // An offset that is not set (null) is read as 0. `readOffset` itself keeps the
        // distinction: such tracks are reported as not verified (offset not set) and the
        // AccurateRip query is skipped (ADR 003 section 2.3).
        var readOffsetSamples = readOffset?.Samples ?? 0;
        OffsetReadContext readContext = OffsetReadContext.None;
        if (disc is null && readOffsetSamples != 0)
            return Result<RipDiscReport>.Failure(new Error(ErrorCodes.InvalidOperation,
                "A non-zero read offset needs the disc layout to bound the shifted reads"));
        if (disc is not null)
        {
            var contextResult = OffsetReadContext.ForDisc(disc.Value, readOffsetSamples);
            if (contextResult.IsFailure) return Result<RipDiscReport>.Failure(contextResult.Error!.Value);
            readContext = contextResult.Value;
        }

        try
        {
            _logger.LogInformation("Starting rip for {TrackCount} tracks to {OutputDirectory}", tracks.Count(), outputDirectory);
            _logger.LogInformation("Read offset: {ReadOffset}",
                readOffset is { } offset ? offset.Samples.ToString(CultureInfo.InvariantCulture) : "not set (reading with 0)");

            await _fileStorageService.CreateDirectoryAsync(outputDirectory);

            // At most one AccurateRip lookup per rip, before the first track (ADR 003 section 4.1).
            var verification = await PrepareVerificationAsync(disc, readOffset, ct);

            using var cdDrive = _cdDriveFactory.Create(driveInfo);

            // Note: SecureRipperService and RippingPipeline are instantiated here because they depend on the runtime-created cdDrive
            var ripperLogger = _loggerFactory.CreateLogger<SecureRipperService>();
            var ripper = new SecureRipperService(cdDrive, ripperLogger);

            var pipelineLogger = _loggerFactory.CreateLogger<RippingPipeline>();
            var pipeline = new RippingPipeline(ripper, pipelineLogger);

            // Materialize tracks to avoid multiple enumeration
            var trackList = tracks.ToList();
            var settingsList = encoderSettings.ToList();
            var reports = new List<TrackVerificationReport>(trackList.Count);

            foreach (var track in trackList)
            {
                if (ct.IsCancellationRequested)
                {
                    _logger.LogInformation("Ripping cancelled by user");
                    return Result<RipDiscReport>.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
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
                        return Result<RipDiscReport>.Failure(new Error(ErrorCodes.InvalidOperation, $"Output already exists: {destination}"));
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
                        return Result<RipDiscReport>.Failure(new Error(ErrorCodes.EncoderInitializationFailed, $"Failed to create encoder {settings.EncoderName}: {ex.Message}"));
                    }
                }

                var trackProgress = new Progress<PipelineProgress>(p =>
                {
                    if (p.CurrentStage != PipelineStage.Completed) progress?.Report((track.Number, p));
                });

                Result<TrackRipResult> result;
                try
                {
                    result = await pipeline.RipAndEncodeTrackAsync(track, encoders, readContext,
                        verification.PositionOf(track), trackProgress, ct);
                }
                catch (Exception ex)
                {
                     _logger.LogError(ex, "Exception during pipeline execution for Track {TrackNumber}", track.Number);
                     result = Result<TrackRipResult>.Failure(new Error(ErrorCodes.UnknownError, ex.Message));
                }

                if (result.IsFailure)
                {
                    if (result.Error!.Value.Code == ErrorCodes.OperationCancelled || ct.IsCancellationRequested)
                    {
                        _logger.LogInformation("Track {TrackNumber} cancelled", track.Number);
                        await DeleteIncompleteFilesAsync(encoders.Values);
                        return Result<RipDiscReport>.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
                    }
                    else
                    {
                        _logger.LogError("Failed to rip track {Number}: {Error}", track.Number, result.Error.Value.Message);
                        await DeleteIncompleteFilesAsync(encoders.Values);
                        return Result<RipDiscReport>.Failure(result.Error.Value);
                    }
                }

                // The verdict is decided before the move, but never stops it: a mismatch is
                // only a warning in the report and the log (ADR 003 decision 4).
                var plan = TrackReadPlan.Create(track, readContext);
                var report = verification.Verify(track, result.Value.Checksum,
                    plan.IsSuccess ? plan.Value.ZeroFilledSamples : 0);
                LogVerification(report);
                reports.Add(report);

                // Tag the completed temporary output before it becomes an archive file.
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (_tagWriter is not null && metadata?.TryGetValue(track.Number, out var tags) == true)
                    {
                        foreach (var path in encoders.Values)
                        {
                            var tagResult = await Task.Run(() => _tagWriter.WriteMetadata(path, tags), ct);
                            if (tagResult.IsFailure) return Result<RipDiscReport>.Failure(tagResult.Error!.Value);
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

            return new RipDiscReport(reports);
        }
        catch (OperationCanceledException)
        {
             return Result<RipDiscReport>.Failure(new Error(ErrorCodes.OperationCancelled, "Operation cancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Use case execution failed");
            return Result<RipDiscReport>.Failure(new Error(ErrorCodes.UnknownError, ex.Message));
        }
    }

    /// <summary>
    /// Decides, once per rip, what the tracks can be verified against (ADR 003 section 4.1):
    /// no disc, then offset not set, then an unsupported layout skip the lookup; otherwise the
    /// database is queried once. A lookup failure is logged and the rip continues.
    /// </summary>
    private async Task<DiscVerification> PrepareVerificationAsync(Disc? disc, ReadOffset? readOffset, CancellationToken ct)
    {
        if (disc is not { } knownDisc)
        {
            _logger.LogInformation("AccurateRip: no disc layout; checksums are not computed");
            return DiscVerification.NotVerified(null, AccurateRipNotVerifiedReason.NoDiscInfo);
        }

        if (readOffset is null)
        {
            _logger.LogInformation("AccurateRip: the drive read offset is not set; no lookup is made");
            return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.OffsetNotSet);
        }

        var discId = AccurateRipDiscIdCalculator.Calculate(knownDisc);
        if (discId.IsFailure)
        {
            _logger.LogInformation("AccurateRip: {Error}", discId.Error!.Value.Message);
            return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.UnsupportedDisc);
        }

        if (_accurateRipClient is null)
        {
            return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.LookupDisabled);
        }

        var lookup = await _accurateRipClient.LookupAsync(discId.Value, ct);
        if (lookup.IsFailure)
        {
            _logger.LogWarning("AccurateRip lookup failed; the rip continues without verification: {Error}",
                lookup.Error!.Value.Message);
            return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.LookupFailed);
        }

        switch (lookup.Value.Status)
        {
            case AccurateRipLookupStatus.Found:
                _logger.LogInformation("AccurateRip: disc {DiscPath} found", discId.Value.ToDatabasePath());
                return DiscVerification.Found(knownDisc, discId.Value, lookup.Value.Response!);
            case AccurateRipLookupStatus.NotInDatabase:
                _logger.LogInformation("AccurateRip: disc {DiscPath} is not in the database", discId.Value.ToDatabasePath());
                return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.NotInDatabase);
            default:
                _logger.LogInformation("AccurateRip: lookups are disabled");
                return DiscVerification.NotVerified(knownDisc, AccurateRipNotVerifiedReason.LookupDisabled);
        }
    }

    private void LogVerification(TrackVerificationReport report)
    {
        var crc = report.Computed is { } c
            ? $"v1 {c.V1:X8}, v2 {c.V2:X8}"
            : "not computed";
        switch (report.Verdict)
        {
            case AccurateRipVerdict.Match:
                _logger.LogInformation("Track {TrackNumber}: AccurateRip match ({Version}, confidence {Confidence}; {Crc})",
                    report.TrackNumber, report.MatchedVersion, report.Confidence, crc);
                break;
            case AccurateRipVerdict.Mismatch:
                _logger.LogWarning("Track {TrackNumber}: AccurateRip MISMATCH (highest confidence present {Confidence}; {Crc}). The file is saved anyway.",
                    report.TrackNumber, report.Confidence, crc);
                break;
            default:
                _logger.LogInformation("Track {TrackNumber}: AccurateRip not verified ({Reason}; {Crc})",
                    report.TrackNumber, report.Reason, crc);
                break;
        }
        if (report.ZeroFilledSamples > 0)
        {
            _logger.LogInformation("Track {TrackNumber}: {ZeroFilled} samples zero-filled outside the readable bounds",
                report.TrackNumber, report.ZeroFilledSamples);
        }
    }

    /// <summary>
    /// What the tracks of one rip are verified against. Tracks are placed by their ordinal among
    /// the disc's audio tracks in TOC order, not by their TOC number.
    /// </summary>
    private sealed class DiscVerification
    {
        private readonly IReadOnlyList<Track> _audioTracks;
        private readonly AccurateRipNotVerifiedReason? _reason;
        private readonly AccurateRipDiscId _discId;
        private readonly AccurateRipResponse? _response;

        private DiscVerification(Disc? disc, AccurateRipNotVerifiedReason? reason, AccurateRipDiscId discId, AccurateRipResponse? response)
        {
            _audioTracks = disc?.Tracks.Where(t => t.IsAudioTrack).ToList() ?? [];
            _reason = reason;
            _discId = discId;
            _response = response;
        }

        public static DiscVerification NotVerified(Disc? disc, AccurateRipNotVerifiedReason reason) =>
            new(disc, reason, default, null);

        public static DiscVerification Found(Disc disc, AccurateRipDiscId discId, AccurateRipResponse response) =>
            new(disc, null, discId, response);

        /// <summary>The track's place for the checksum, or null (no checksum) when it is not on the disc.</summary>
        public AccurateRipTrackPosition? PositionOf(Track track)
        {
            int index = IndexOf(track);
            return index < 0 ? null : new AccurateRipTrackPosition(index == 0, index == _audioTracks.Count - 1);
        }

        public TrackVerificationReport Verify(Track track, AccurateRipTrackChecksum? computed, int zeroFilledSamples)
        {
            if (computed is not { } checksum)
            {
                return NotVerified(track, AccurateRipNotVerifiedReason.NoDiscInfo, null, zeroFilledSamples);
            }

            if (_reason is { } reason)
            {
                return NotVerified(track, reason, checksum, zeroFilledSamples);
            }

            var verdict = AccurateRipMatcher.MatchTrack(_discId, IndexOf(track), checksum, _response!);
            if (verdict.IsFailure)
            {
                return NotVerified(track, AccurateRipNotVerifiedReason.LookupFailed, checksum, zeroFilledSamples);
            }

            return verdict.Value.Status switch
            {
                AccurateRipTrackStatus.Match => new TrackVerificationReport
                {
                    TrackNumber = track.Number,
                    Verdict = AccurateRipVerdict.Match,
                    Confidence = verdict.Value.Confidence,
                    MatchedVersion = verdict.Value.Version,
                    Computed = checksum,
                    ZeroFilledSamples = zeroFilledSamples
                },
                AccurateRipTrackStatus.Mismatch => new TrackVerificationReport
                {
                    TrackNumber = track.Number,
                    Verdict = AccurateRipVerdict.Mismatch,
                    Confidence = verdict.Value.Confidence,
                    Computed = checksum,
                    ZeroFilledSamples = zeroFilledSamples
                },
                // The disc is in the database but has no usable entry for this track.
                _ => NotVerified(track, AccurateRipNotVerifiedReason.NotInDatabase, checksum, zeroFilledSamples)
            };
        }

        private int IndexOf(Track track)
        {
            for (int i = 0; i < _audioTracks.Count; i++)
            {
                if (_audioTracks[i].Number == track.Number && _audioTracks[i].StartFrame == track.StartFrame)
                {
                    return i;
                }
            }
            return -1;
        }

        private static TrackVerificationReport NotVerified(Track track, AccurateRipNotVerifiedReason reason,
            AccurateRipTrackChecksum? computed, int zeroFilledSamples) => new()
        {
            TrackNumber = track.Number,
            Verdict = AccurateRipVerdict.NotVerified,
            Reason = reason,
            Computed = computed,
            ZeroFilledSamples = zeroFilledSamples
        };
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
