using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Orchestrates the ripping and encoding pipeline using Producer-Consumer pattern.
/// </summary>
public sealed class RippingPipeline
{
    private readonly ISecureRipperService _ripper;
    private readonly ILogger<RippingPipeline> _logger;

    // Pipeline configuration
    private const int ChannelCapacity = 10; // Buffer 10 chunks

    public RippingPipeline(
        ISecureRipperService ripper,
        ILogger<RippingPipeline> logger)
    {
        _ripper = ripper ?? throw new ArgumentNullException(nameof(ripper));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Rips a track once and streams its audio to every given encoder in parallel, and
    /// optionally to an AccurateRip checksum consumer fed by the same broadcast.
    /// </summary>
    /// <param name="track">The audio track to rip.</param>
    /// <param name="outputPaths">The encoders to use, each with its output file path.</param>
    /// <param name="readContext">The read offset and readable bounds passed to the ripper.</param>
    /// <param name="checksumPosition">
    /// The track's place among the disc's audio tracks; when given, the AccurateRip v1/v2
    /// checksums of the ripped PCM are computed. Null skips the checksum consumer.
    /// </param>
    /// <param name="progress">Receives combined ripping and encoding progress.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The checksums (null when skipped), or the first error from ripping, any encoder or the
    /// checksum consumer.
    /// </returns>
    /// <remarks>
    /// The ripper yields exactly the TOC length, so a checksum that cannot be completed (a
    /// partial sample or a wrong total) means a bug; it fails the pipeline like an encoder
    /// failure, before the encoder streams are completed.
    /// </remarks>
    public async Task<Result<TrackRipResult>> RipAndEncodeTrackAsync(
        Track track,
        IReadOnlyDictionary<IEncoder, string> outputPaths,
        OffsetReadContext readContext,
        AccurateRipTrackPosition? checksumPosition,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!track.IsAudioTrack)
        {
            return Result<TrackRipResult>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "Cannot rip non-audio track"));
        }

        if (outputPaths.Count == 0)
        {
            return Result<TrackRipResult>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "At least one encoder must be specified"));
        }

        AccurateRipChecksum? checksum = null;
        if (checksumPosition is { } position)
        {
            var checksumResult = AccurateRipChecksum.Create(
                (long)(track.EndFrame - track.StartFrame) * CdAudio.SamplesPerSector,
                position.IsFirstAudioTrack, position.IsLastAudioTrack);
            if (checksumResult.IsFailure)
            {
                return Result<TrackRipResult>.Failure(checksumResult.Error!.Value);
            }
            checksum = checksumResult.Value;
        }

        _logger.LogInformation(
            "Starting pipeline for Track {TrackNumber} with {EncoderCount} encoder(s)",
            track.Number, outputPaths.Count);

        using var pipelineCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            // Create SEPARATE channels for each encoder (broadcast pattern), plus one for the
            // checksum consumer when it runs (always the last channel).
            var channels = new List<Channel<ReadOnlyMemory<byte>>>();
            int channelCount = outputPaths.Count + (checksum is null ? 0 : 1);
            for (int i = 0; i < channelCount; i++)
            {
                var channel = Channel.CreateBounded<ReadOnlyMemory<byte>>(
                    new BoundedChannelOptions(ChannelCapacity)
                    {
                        FullMode = BoundedChannelFullMode.Wait,
                        SingleReader = true,  // Each consumer has its own channel
                        SingleWriter = true   // Only the producer writes
                    });
                channels.Add(channel);
            }

            // Create progress aggregator
            var progressAggregator = new ProgressAggregator(
                outputPaths.Keys.Select(e => e.EncoderName).ToList(),
                progress);

            // Initialize encoder streams
            var encoderStreamResults = await InitializeEncoderStreamsAsync(
                track,
                outputPaths,
                cancellationToken);

            if (encoderStreamResults.IsFailure)
            {
                return Result<TrackRipResult>.Failure(encoderStreamResults.Error!.Value);
            }

            var encoderStreams = encoderStreamResults.Value;

            try
            {
                var failure = new FirstFailure();

                // Any stage that stops without success records its error (only the first real
                // failure is kept) and cancels the whole pipeline so no stage can block forever.
                async Task<Result> RunStageAsync(Task<Result> stage)
                {
                    var result = await stage;
                    if (result.IsFailure)
                    {
                        if (!IsInternalStop(result, pipelineCancellation.Token))
                        {
                            failure.TryRecord(result.Error!.Value);
                        }
                        pipelineCancellation.Cancel();
                    }
                    return result;
                }

                // Start producer task (ripping) - writes to ALL channels
                var producerTask = RunStageAsync(ProduceBroadcastAsync(
                    track,
                    readContext,
                    channels.Select(c => c.Writer).ToList(),
                    progressAggregator,
                    pipelineCancellation.Token));

                // Start consumer tasks (encoding) - each reads from its own channel
                var consumerTasks = encoderStreams
                    .Select((es, index) => RunStageAsync(ConsumeAsync(es.Stream, es.EncoderName,
                        channels[index].Reader, progressAggregator, pipelineCancellation.Token)))
                    .ToList();

                if (checksum is not null)
                {
                    consumerTasks.Add(RunStageAsync(ConsumeChecksumAsync(
                        checksum, track.Number, channels[^1].Reader, pipelineCancellation.Token)));
                }

                // Join producer and all consumers before disposing streams.
                var stageResults = await Task.WhenAll(consumerTasks.Append(producerTask));

                // User cancellation wins over any failure caused by it.
                cancellationToken.ThrowIfCancellationRequested();

                if (failure.TryGet(out var firstError))
                {
                    _logger.LogError("Pipeline failed for Track {TrackNumber}: {Error}", track.Number, firstError.Message);
                    progress?.Report(new PipelineProgress
                    {
                        CurrentStage = PipelineStage.Failed,
                        RippingProgress = default,
                        EncodingProgress = Array.Empty<EncodingProgress>(),
                        ErrorMessage = firstError.Message
                    });
                    return Result<TrackRipResult>.Failure(firstError);
                }

                if (stageResults.Any(r => r.IsFailure))
                {
                    // Defensive: the pipeline was cancelled without a recorded cause.
                    return Result<TrackRipResult>.Failure(new Error(ErrorCodes.UnknownError, "Pipeline stopped without a recorded failure"));
                }

                // Checked only after every stage has joined, so that a producer failure (which
                // also ends the stream early) is reported as itself and not as a short checksum.
                if (checksum is { IsComplete: false })
                {
                    var incomplete = new Error(ErrorCodes.InvalidOperation,
                        $"AccurateRip checksum of Track {track.Number} is incomplete: " +
                        $"{checksum.SamplesProcessed} of {checksum.TotalSamples} samples");
                    _logger.LogError("Pipeline failed for Track {TrackNumber}: {Error}", track.Number, incomplete.Message);
                    return Result<TrackRipResult>.Failure(incomplete);
                }

                // Complete all encoder streams
                var completeResult = await CompleteEncoderStreamsAsync(encoderStreams, cancellationToken);
                if (completeResult.IsFailure)
                {
                    return Result<TrackRipResult>.Failure(completeResult.Error!.Value);
                }

                // Report final success
                progressAggregator.ReportCompletion();

                _logger.LogInformation("Pipeline completed successfully for Track {TrackNumber}", track.Number);
                return new TrackRipResult(checksum?.GetResult().Value);
            }
            finally
            {
                // Dispose encoder streams
                await DisposeEncoderStreamsAsync(encoderStreams);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Pipeline was cancelled for Track {TrackNumber}", track.Number);
            progress?.Report(new PipelineProgress
            {
                CurrentStage = PipelineStage.Cancelled,
                RippingProgress = default,
                EncodingProgress = Array.Empty<EncodingProgress>(),
                ErrorMessage = "Operation was cancelled"
            });
            return Result<TrackRipResult>.Failure(new Error(ErrorCodes.OperationCancelled, "Operation was cancelled"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Pipeline failed for Track {TrackNumber}", track.Number);
            progress?.Report(new PipelineProgress
            {
                CurrentStage = PipelineStage.Failed,
                RippingProgress = default,
                EncodingProgress = Array.Empty<EncodingProgress>(),
                ErrorMessage = ex.Message
            });
            return Result<TrackRipResult>.Failure(new Error(ErrorCodes.UnknownError, $"Pipeline failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Consumer: feeds the broadcast PCM to the AccurateRip checksum. Fails when a chunk is not
    /// whole samples or exceeds the track; a short stream is detected by the caller.
    /// </summary>
    private async Task<Result> ConsumeChecksumAsync(
        AccurateRipChecksum checksum,
        int trackNumber,
        ChannelReader<ReadOnlyMemory<byte>> reader,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var chunk in reader.ReadAllAsync(cancellationToken))
            {
                var appended = checksum.Append(chunk.Span);
                if (appended.IsFailure)
                {
                    _logger.LogError("AccurateRip checksum failed for Track {TrackNumber}: {Error}",
                        trackNumber, appended.Error!.Value.Message);
                    return appended;
                }
            }

            // Completeness is checked by the caller once every stage has joined.
            return Result.Success();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return InternalStop("Checksum cancelled");
        }
    }


    /// <summary>
    /// Producer: Reads audio data from CD and broadcasts to ALL encoder channels.
    /// This ensures each encoder receives the complete data stream.
    /// </summary>
    private async Task<Result> ProduceBroadcastAsync(
        Track track,
        OffsetReadContext readContext,
        List<ChannelWriter<ReadOnlyMemory<byte>>> writers,
        ProgressAggregator progressAggregator,
        CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("Producer started for Track {TrackNumber} with {EncoderCount} channel(s)",
                track.Number, writers.Count);

            // Created once: no per-chunk allocation and no posting to a SynchronizationContext.
            var rippingProgress = new SynchronousProgress<RippingProgress>(progressAggregator.UpdateRippingProgress);

            // Stream audio data from CD
            await foreach (var chunk in _ripper.StreamTrackSecurelyAsync(
                track,
                readContext,
                rippingProgress,
                cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Broadcast the same chunk to ALL encoder channels.
                // ReadOnlyMemory cannot be modified by consumers and the ripper yields a
                // fresh buffer per chunk, so sharing it without copying is safe.
                foreach (var writer in writers)
                {
                    await writer.WriteAsync(chunk, cancellationToken);
                }

                _logger.LogTrace("Broadcasted chunk: {Size} bytes to {Count} encoder(s)",
                    chunk.Length, writers.Count);
            }

            _logger.LogDebug("Producer completed for Track {TrackNumber}", track.Number);
            return Result.Success();
        }
        catch (SecureRipException ex)
        {
            _logger.LogError(ex, "Producer failed: {Error}", ex.Error.Message);
            return Result.Failure(ex.Error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped by user cancellation or by another stage's failure; the caller decides.
            _logger.LogDebug("Producer stopped by pipeline cancellation for Track {TrackNumber}", track.Number);
            return InternalStop("Ripping stopped");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Producer failed");
            return Result.Failure(new Error(ErrorCodes.UnknownError, $"Ripping failed: {ex.Message}"));
        }
        finally
        {
            // Signal completion to ALL consumers
            foreach (var writer in writers)
            {
                writer.Complete();
            }
        }
    }

    /// <summary>
    /// Consumer: Reads audio data from channel and writes to encoder stream.
    /// </summary>
    private async Task<Result> ConsumeAsync(
        IEncoderStream encoderStream,
        string encoderName,
        ChannelReader<ReadOnlyMemory<byte>> reader,
        ProgressAggregator progressAggregator,
        CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("Consumer started for encoder: {EncoderName}", encoderName);

            // Created once per consumer instead of once per chunk.
            var encodingProgress = new SynchronousProgress<EncodingProgress>(
                p => progressAggregator.UpdateEncodingProgress(encoderName, p));

            await foreach (var chunk in reader.ReadAllAsync(cancellationToken))
            {
                var writeResult = await encoderStream.WriteAsync(
                    chunk,
                    encodingProgress,
                    cancellationToken);

                if (writeResult.IsFailure)
                {
                    _logger.LogError("Encoding write failed for {EncoderName}: {Error}",
                        encoderName, writeResult.Error!.Value.Message);
                    return writeResult;
                }

                _logger.LogTrace("Consumer {EncoderName} processed chunk", encoderName);
            }

            _logger.LogDebug("Consumer completed for encoder: {EncoderName}", encoderName);
            return Result.Success();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped by user cancellation or by another stage's failure; the caller decides.
            return InternalStop("Encoding cancelled");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Consumer failed for encoder: {EncoderName}", encoderName);
            return Result.Failure(new Error(
                ErrorCodes.EncodingError,
                $"Encoding failed for {encoderName}: {ex.Message}"));
        }
    }

    /// <summary>
    /// Initializes encoder streams for all encoders.
    /// </summary>
    private async Task<Result<List<EncoderStreamContext>>> InitializeEncoderStreamsAsync(
        Track track,
        IReadOnlyDictionary<IEncoder, string> outputPaths,
        CancellationToken cancellationToken)
    {
        var encoderStreams = new List<EncoderStreamContext>();

        try
        {
            var totalBytes = (track.EndFrame - track.StartFrame) * CdAudio.BytesPerRawSector;

            foreach (var (encoder, outputPath) in outputPaths)
            {
                _logger.LogDebug("Initializing encoder stream: {EncoderName} -> {OutputPath}",
                    encoder.EncoderName, outputPath);

                var streamResult = await encoder.BeginStreamAsync(
                    outputPath,
                    AudioFormat.CdAudio,
                    totalBytes,
                    cancellationToken);

                if (streamResult.IsFailure)
                {
                    _logger.LogError("Failed to initialize encoder {EncoderName}: {Error}",
                        encoder.EncoderName, streamResult.Error!.Value.Message);

                    // Dispose already initialized streams
                    await DisposeEncoderStreamsAsync(encoderStreams);

                    return Result<List<EncoderStreamContext>>.Failure(streamResult.Error.Value);
                }

                encoderStreams.Add(new EncoderStreamContext
                {
                    EncoderName = encoder.EncoderName,
                    Stream = streamResult.Value
                });
            }

            return Result<List<EncoderStreamContext>>.Success(encoderStreams);
        }
        catch (OperationCanceledException)
        {
            // Rethrow cancellation exception to be handled by outer catch
            await DisposeEncoderStreamsAsync(encoderStreams);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize encoder streams");
            await DisposeEncoderStreamsAsync(encoderStreams);
            return Result<List<EncoderStreamContext>>.Failure(
                new Error(ErrorCodes.EncodingError, $"Failed to initialize encoders: {ex.Message}"));
        }
    }

    /// <summary>
    /// Completes all encoder streams.
    /// </summary>
    private async Task<Result> CompleteEncoderStreamsAsync(
        List<EncoderStreamContext> encoderStreams,
        CancellationToken cancellationToken)
    {
        foreach (var context in encoderStreams)
        {
            _logger.LogDebug("Completing encoder stream: {EncoderName}", context.EncoderName);

            var completeResult = await context.Stream.CompleteAsync(cancellationToken);
            if (completeResult.IsFailure)
            {
                _logger.LogError("Failed to complete encoder {EncoderName}: {Error}",
                    context.EncoderName, completeResult.Error!.Value.Message);
                return completeResult;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// Disposes all encoder streams.
    /// </summary>
    private async Task DisposeEncoderStreamsAsync(List<EncoderStreamContext> encoderStreams)
    {
        foreach (var context in encoderStreams)
        {
            try
            {
                await context.Stream.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to dispose encoder stream: {EncoderName}", context.EncoderName);
            }
        }
    }

    /// <summary>
    /// Result used by a stage that stopped only because the pipeline token was cancelled
    /// (user cancellation or another stage's failure). It is never recorded as the failure.
    /// </summary>
    private static Result InternalStop(string message) =>
        Result.Failure(new Error(ErrorCodes.OperationCancelled, message));

    private static bool IsInternalStop(Result result, CancellationToken pipelineToken) =>
        pipelineToken.IsCancellationRequested
        && result.Error?.Code == ErrorCodes.OperationCancelled;

    /// <summary>
    /// Holds the first real failure reported by any pipeline stage (thread-safe).
    /// </summary>
    private sealed class FirstFailure
    {
        private readonly object _gate = new();
        private Error? _error;

        public bool TryRecord(Error error)
        {
            lock (_gate)
            {
                if (_error is not null) return false;
                _error = error;
                return true;
            }
        }

        public bool TryGet(out Error error)
        {
            lock (_gate)
            {
                error = _error.GetValueOrDefault();
                return _error is not null;
            }
        }
    }

    /// <summary>
    /// IProgress implementation that invokes the callback synchronously on the reporting thread.
    /// Unlike <see cref="Progress{T}"/>, it does not capture a SynchronizationContext.
    /// </summary>
    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        private readonly Action<T> _callback;

        public SynchronousProgress(Action<T> callback)
        {
            _callback = callback;
        }

        public void Report(T value) => _callback(value);
    }

    /// <summary>
    /// Context for an active encoder stream.
    /// </summary>
    private sealed class EncoderStreamContext
    {
        public required string EncoderName { get; init; }
        public required IEncoderStream Stream { get; init; }
    }

    /// <summary>
    /// Aggregates progress from ripping and encoding operations.
    /// </summary>
    private sealed class ProgressAggregator
    {
        private readonly IProgress<PipelineProgress>? _progress;
        private readonly Dictionary<string, EncodingProgress> _encodingProgress;
        private readonly object _gate = new();
        private bool _completed;
        private RippingProgress _rippingProgress;
        private PipelineStage _currentStage = PipelineStage.Ripping;

        public ProgressAggregator(
            IReadOnlyList<string> encoderNames,
            IProgress<PipelineProgress>? progress)
        {
            _progress = progress;
            _encodingProgress = encoderNames.ToDictionary(
                name => name,
                name => new EncodingProgress
                {
                    EncoderName = name,
                    ProcessedBytes = 0,
                    TotalBytes = 0,
                    IsComplete = false
                });
        }

        public void UpdateRippingProgress(RippingProgress progress)
        {
            lock (_gate)
            {
                if (_completed) return;
                _rippingProgress = progress;
                _currentStage = PipelineStage.Ripping;
                ReportProgress();
            }
        }

        public void UpdateEncodingProgress(string encoderName, EncodingProgress progress)
        {
            lock (_gate)
            {
                if (_completed) return;
                _encodingProgress[encoderName] = progress;
                _currentStage = PipelineStage.Encoding;
                ReportProgress();
            }
        }

        public void ReportCompletion()
        {
            lock (_gate)
            {
                _completed = true;
                _currentStage = PipelineStage.Completed;
                ReportProgress();
            }
        }

        private void ReportProgress()
        {
            _progress?.Report(new PipelineProgress
            {
                CurrentStage = _currentStage,
                RippingProgress = _rippingProgress,
                EncodingProgress = _encodingProgress.Values.ToList()
            });
        }
    }
}
