using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Orchestrates the ripping and encoding pipeline using Producer-Consumer pattern.
/// </summary>
public sealed class RippingPipeline : IRippingPipeline
{
    private readonly ISecureRipperService _ripper;
    private readonly ILogger<RippingPipeline> _logger;

    // Pipeline configuration
    private const int ChannelCapacity = 10; // Buffer 10 chunks
    private const int ChunkSizeInSectors = 26; // EAC-compatible chunk size
    private const int BytesPerSector = 2352; // CD-DA sector size
    private const int ChunkSizeInBytes = ChunkSizeInSectors * BytesPerSector; // 61,152 bytes

    public RippingPipeline(
        ISecureRipperService ripper,
        ILogger<RippingPipeline> logger)
    {
        _ripper = ripper ?? throw new ArgumentNullException(nameof(ripper));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public async Task<Result> RipAndEncodeTrackAsync(
        Track track,
        IReadOnlyDictionary<IEncoder, string> outputPaths,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!track.IsAudioTrack)
        {
            return Result.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "Cannot rip non-audio track"));
        }

        if (outputPaths.Count == 0)
        {
            return Result.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "At least one encoder must be specified"));
        }

        _logger.LogInformation(
            "Starting pipeline for Track {TrackNumber} with {EncoderCount} encoder(s)",
            track.Number, outputPaths.Count);

        using var pipelineCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            // Create SEPARATE channels for each encoder (broadcast pattern)
            var channels = new List<Channel<ReadOnlyMemory<byte>>>();
            for (int i = 0; i < outputPaths.Count; i++)
            {
                var channel = Channel.CreateBounded<ReadOnlyMemory<byte>>(
                    new BoundedChannelOptions(ChannelCapacity)
                    {
                        FullMode = BoundedChannelFullMode.Wait,
                        SingleReader = true,  // Each encoder has its own channel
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
                return Result.Failure(encoderStreamResults.Error!.Value);
            }

            var encoderStreams = encoderStreamResults.Value;

            try
            {
                // Start producer task (ripping) - writes to ALL channels
                var producerTask = ProduceBroadcastAsync(
                    track,
                    channels.Select(c => c.Writer).ToList(),
                    progressAggregator,
                    pipelineCancellation.Token);

                // Start consumer tasks (encoding) - each reads from its own channel
                var consumerTasks = encoderStreams
                    .Select(async (es, index) =>
                    {
                        var result = await ConsumeAsync(es.Stream, es.EncoderName, channels[index].Reader,
                            progressAggregator, pipelineCancellation.Token);
                        if (result.IsFailure) pipelineCancellation.Cancel();
                        return result;
                    }).ToArray();

                // Join all tasks before disposing streams, also after a producer error.
                try { await Task.WhenAll(consumerTasks.Cast<Task>().Append(producerTask)); }
                catch when (!cancellationToken.IsCancellationRequested)
                {
                    var failure = consumerTasks.Where(t => t.IsCompletedSuccessfully)
                        .Select(t => t.Result).FirstOrDefault(r => r.IsFailure && r.Error?.Code != ErrorCodes.OperationCancelled);
                    if (failure.IsFailure && failure.Error is not null) return failure;
                    throw;
                }
                cancellationToken.ThrowIfCancellationRequested();

                // Check for consumer errors
                foreach (var task in consumerTasks)
                {
                    var result = await task;
                    if (result.IsFailure)
                    {
                        _logger.LogError("Encoder failed: {Error}", result.Error!.Value.Message);
                        return result;
                    }
                }

                // Complete all encoder streams
                var completeResult = await CompleteEncoderStreamsAsync(encoderStreams, cancellationToken);
                if (completeResult.IsFailure)
                {
                    return completeResult;
                }

                // Report final success
                progressAggregator.ReportCompletion();

                _logger.LogInformation("Pipeline completed successfully for Track {TrackNumber}", track.Number);
                return Result.Success();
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
            return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Operation was cancelled"));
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
            return Result.Failure(new Error(ErrorCodes.UnknownError, $"Pipeline failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Producer: Reads audio data from CD and broadcasts to ALL encoder channels.
    /// This ensures each encoder receives the complete data stream.
    /// </summary>
    private async Task ProduceBroadcastAsync(
        Track track,
        List<ChannelWriter<ReadOnlyMemory<byte>>> writers,
        ProgressAggregator progressAggregator,
        CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("Producer started for Track {TrackNumber} with {EncoderCount} channel(s)",
                track.Number, writers.Count);

            // Stream audio data from CD
            await foreach (var chunk in _ripper.StreamTrackSecurelyAsync(
                track,
                progress: new Progress<RippingProgress>(rippingProgress =>
                {
                    progressAggregator.UpdateRippingProgress(rippingProgress);
                }),
                cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Broadcast chunk to ALL encoder channels
                // Each encoder gets a COPY of the data
                foreach (var writer in writers)
                {
                    // Create a copy for each encoder (prevents data sharing issues)
                    var chunkCopy = chunk.ToArray().AsMemory();
                    await writer.WriteAsync(chunkCopy, cancellationToken);
                }

                _logger.LogTrace("Broadcasted chunk: {Size} bytes to {Count} encoder(s)",
                    chunk.Length, writers.Count);
            }

            _logger.LogDebug("Producer completed for Track {TrackNumber}", track.Number);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Producer failed");
            throw;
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

            await foreach (var chunk in reader.ReadAllAsync(cancellationToken))
            {
                var writeResult = await encoderStream.WriteAsync(
                    chunk,
                    progress: new Progress<EncodingProgress>(encodingProgress =>
                    {
                        progressAggregator.UpdateEncodingProgress(encoderName, encodingProgress);
                    }),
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
        catch (OperationCanceledException)
        {
            return Result.Failure(new Error(ErrorCodes.OperationCancelled, "Encoding cancelled"));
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
            var totalBytes = (track.EndFrame - track.StartFrame) * BytesPerSector;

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
