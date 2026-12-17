using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Unit tests for RippingPipeline.
/// 
/// TODO Phase 7: Add integration tests with real encoders
/// - Test WAV + FLAC simultaneous encoding
/// - Test WAV + FLAC + MP3 simultaneous encoding
/// - Test different encoder settings (compression levels, bitrates)
/// - Test large track processing (performance)
/// 
/// See: docs/phase7/INTEGRATION_TEST_PLAN.md for detailed test plan
/// 
/// Note: Phase 4 integration tests were removed due to:
/// - Non-realistic scenarios (same encoder type twice)
/// - Complex mocking requirements
/// - Sufficient coverage with unit tests + manual testing
/// </summary>
public sealed class RippingPipelineTests
{
    private readonly ISecureRipperService _mockRipper;
    private readonly ILogger<RippingPipeline> _mockLogger;
    private readonly RippingPipeline _pipeline;

    public RippingPipelineTests()
    {
        _mockRipper = Substitute.For<ISecureRipperService>();
        _mockLogger = Substitute.For<ILogger<RippingPipeline>>();
        _pipeline = new RippingPipeline(_mockRipper, _mockLogger);
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldFail_WhenTrackIsNotAudio()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Data
        };

        var encoder = Substitute.For<IEncoder>();
        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        result.Error.Value.Message.Should().Contain("non-audio track");
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldFail_WhenNoEncodersSpecified()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Audio
        };

        var outputPaths = new Dictionary<IEncoder, string>();

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        result.Error.Value.Message.Should().Contain("At least one encoder");
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldFail_WhenRippingFails()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Audio
        };

        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        
        var encoderStream = Substitute.For<IEncoderStream>();
        encoder.BeginStreamAsync(
            Arg.Any<string>(),
            Arg.Any<AudioFormat>(),
            Arg.Any<long>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        // Mock ripping failure
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(FailingStream());

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldFail_WhenEncoderInitializationFails()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Audio
        };

        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        
        // Mock encoder initialization failure
        encoder.BeginStreamAsync(
            Arg.Any<string>(),
            Arg.Any<AudioFormat>(),
            Arg.Any<long>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Failure(
                new Error(ErrorCodes.EncoderInitializationFailed, "Init failed")));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncoderInitializationFailed);
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldSucceed_WithValidInputs()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 100,
            Type = TrackType.Audio
        };

        // Create test audio data (100 sectors * 2352 bytes)
        var audioData = new byte[100 * 2352];
        Array.Fill<byte>(audioData, 0xAA);

        // Mock successful ripping
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(audioData));

        // Mock encoder
        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        
        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<IProgress<EncodingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        encoder.BeginStreamAsync(
            Arg.Any<string>(),
            Arg.Any<AudioFormat>(),
            Arg.Any<long>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsSuccess.Should().BeTrue();
        
        // Verify encoder stream was used
        await encoderStream.Received().CompleteAsync(Arg.Any<CancellationToken>());
        await encoderStream.Received().DisposeAsync();
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldReportProgress()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 100,
            Type = TrackType.Audio
        };

        var audioData = new byte[100 * 2352];
        
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(audioData));

        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        
        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<IProgress<EncodingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        encoder.BeginStreamAsync(
            Arg.Any<string>(),
            Arg.Any<AudioFormat>(),
            Arg.Any<long>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        var progressReports = new List<PipelineProgress>();
        var progress = new InlineProgress<PipelineProgress>(p => progressReports.Add(p));

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths, progress);

        // Assert
        result.IsSuccess.Should().BeTrue();
        progressReports.Should().NotBeEmpty();
        
        // Should have completion stage
        progressReports.Should().Contain(p => p.CurrentStage == PipelineStage.Completed);
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldHandleCancellation()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Audio
        };

        var cts = new CancellationTokenSource();

        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        
        var encoderStream = Substitute.For<IEncoderStream>();
        
        // Mock encoder to throw OperationCanceledException when cancelled
        encoder.BeginStreamAsync(
            Arg.Any<string>(),
            Arg.Any<AudioFormat>(),
            Arg.Any<long>(),
            Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var ct = callInfo.Arg<CancellationToken>();
                ct.ThrowIfCancellationRequested();
                return Result<IEncoderStream>.Success(encoderStream);
            });

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder] = "output.wav"
        };

        // Cancel before starting
        cts.Cancel();

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths, cancellationToken: cts.Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldSupportMultipleEncoders()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 100,
            Type = TrackType.Audio
        };

        var audioData = new byte[100 * 2352];
        
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(audioData));

        // Create two encoders
        var encoder1 = Substitute.For<IEncoder>();
        encoder1.EncoderName.Returns("WAV");
        var encoderStream1 = Substitute.For<IEncoderStream>();
        encoderStream1.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream1.CompleteAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        encoder1.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream1));

        var encoder2 = Substitute.For<IEncoder>();
        encoder2.EncoderName.Returns("FLAC");
        var encoderStream2 = Substitute.For<IEncoderStream>();
        encoderStream2.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream2.CompleteAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        encoder2.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream2));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder1] = "output.wav",
            [encoder2] = "output.flac"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(track, outputPaths);

        // Assert
        result.IsSuccess.Should().BeTrue();
        
        foreach (var stream in new[] { encoderStream1, encoderStream2 })
        {
            var actual = stream.ReceivedCalls().Where(c => c.GetMethodInfo().Name == "WriteAsync")
                .SelectMany(c => ((ReadOnlyMemory<byte>)c.GetArguments()[0]!).ToArray()).ToArray();
            actual.Should().Equal(audioData);
        }
        // Verify both encoders were used
        await encoderStream1.Received().CompleteAsync(Arg.Any<CancellationToken>());
        await encoderStream2.Received().CompleteAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EncoderFailureStopsAProducerWithMoreChunksThanChannelCapacity()
    {
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(new byte[26 * 2352 * 50]));
        var encoder = Substitute.For<IEncoder>(); encoder.EncoderName.Returns("WAV");
        var stream = Substitute.For<IEncoderStream>();
        stream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error(ErrorCodes.EncodingError, "disk full")));
        encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream));
        var result = await _pipeline.RipAndEncodeTrackAsync(Track.Create(1, 0, 1300).Value,
            new Dictionary<IEncoder, string> { [encoder] = "test.wav" }).WaitAsync(TimeSpan.FromSeconds(2));
        result.Error!.Value.Message.Should().Be("disk full");
        await stream.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldReturnEncoderFailure_WhenSecondOfTwoEncodersFailsMidStream()
    {
        // Arrange: more chunks (50) than the channel capacity (10)
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(new byte[26 * 2352 * 50]));

        var encoder1 = Substitute.For<IEncoder>();
        encoder1.EncoderName.Returns("WAV");
        var stream1 = Substitute.For<IEncoderStream>();
        stream1.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoder1.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream1));

        var encoder2 = Substitute.For<IEncoder>();
        encoder2.EncoderName.Returns("FLAC");
        var stream2 = Substitute.For<IEncoderStream>();
        var writeCalls = 0;
        stream2.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Interlocked.Increment(ref writeCalls) >= 3
                ? Result.Failure(new Error(ErrorCodes.EncodingWriteFailed, "flac pipe broken"))
                : Result.Success());
        encoder2.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream2));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder1] = "output.wav",
            [encoder2] = "output.flac"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(Track.Create(1, 0, 1300).Value, outputPaths)
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncodingWriteFailed);
        result.Error.Value.Message.Should().Be("flac pipe broken");
        await stream1.Received(1).DisposeAsync();
        await stream2.Received(1).DisposeAsync();
        await stream1.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
        await stream2.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldReturnReadError_WhenProducerFailsWhileEncoderIsBlocked()
    {
        // Arrange: the ripper yields one chunk, then fails with ReadError
        var readError = new Error(ErrorCodes.ReadError, "Short read: StartSector=26");
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(FailingStream(new SecureRipException(readError)));

        var encoder1 = Substitute.For<IEncoder>();
        encoder1.EncoderName.Returns("WAV");
        var stream1 = Substitute.For<IEncoderStream>();
        stream1.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoder1.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream1));

        // This encoder blocks until the pipeline cancels it
        var encoder2 = Substitute.For<IEncoder>();
        encoder2.EncoderName.Returns("FLAC");
        var stream2 = Substitute.For<IEncoderStream>();
        stream2.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                await Task.Delay(Timeout.Infinite, callInfo.ArgAt<CancellationToken>(2));
                return Result.Success();
            });
        encoder2.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream2));

        var outputPaths = new Dictionary<IEncoder, string>
        {
            [encoder1] = "output.wav",
            [encoder2] = "output.flac"
        };

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(Track.Create(1, 0, 1300).Value, outputPaths)
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadError);
        result.Error.Value.Message.Should().Be(readError.Message);
        await stream1.Received(1).DisposeAsync();
        await stream2.Received(1).DisposeAsync();
        await stream1.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
        await stream2.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RipAndEncodeTrackAsync_ShouldReturnOperationCancelled_WhenUserCancelsWhileEncoderIsBlocked()
    {
        // Arrange
        _mockRipper.StreamTrackSecurelyAsync(Arg.Any<Track>(), Arg.Any<IProgress<RippingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(StreamChunks(new byte[26 * 2352 * 50]));

        using var cts = new CancellationTokenSource();
        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        var stream = Substitute.For<IEncoderStream>();
        stream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                cts.Cancel();
                await Task.Delay(Timeout.Infinite, callInfo.ArgAt<CancellationToken>(2));
                return Result.Success();
            });
        encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream));

        // Act
        var result = await _pipeline.RipAndEncodeTrackAsync(Track.Create(1, 0, 1300).Value,
                new Dictionary<IEncoder, string> { [encoder] = "test.wav" }, cancellationToken: cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        await stream.Received(1).DisposeAsync();
        await stream.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> FailingStream(Exception exception)
    {
        await Task.Yield();
        yield return new byte[26 * 2352];
        throw exception;
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> StreamChunks(byte[] data)
    {
        for (var offset = 0; offset < data.Length; offset += 26 * 2352)
        {
            yield return data.AsMemory(offset, Math.Min(26 * 2352, data.Length - offset));
            await Task.Yield();
        }
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> FailingStream()
    {
        await Task.Yield();
        yield return new byte[2352];
        throw new IOException("Read failed");
    }
}

internal sealed class InlineProgress<T>(Action<T> callback) : IProgress<T>
{
    public void Report(T value) => callback(value);
}
