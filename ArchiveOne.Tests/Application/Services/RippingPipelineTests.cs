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
        _mockRipper.ReadTrackSecurelyAsync(
            Arg.Any<Track>(),
            Arg.Any<IProgress<RippingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Read failed")));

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
        _mockRipper.ReadTrackSecurelyAsync(
            Arg.Any<Track>(),
            Arg.Any<IProgress<RippingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(audioData));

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
        
        _mockRipper.ReadTrackSecurelyAsync(
            Arg.Any<Track>(),
            Arg.Any<IProgress<RippingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(audioData));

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
        var progress = new Progress<PipelineProgress>(p => progressReports.Add(p));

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
        
        _mockRipper.ReadTrackSecurelyAsync(
            Arg.Any<Track>(),
            Arg.Any<IProgress<RippingProgress>>(),
            Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(audioData));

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
        
        // Verify both encoders were used
        await encoderStream1.Received().CompleteAsync(Arg.Any<CancellationToken>());
        await encoderStream2.Received().CompleteAsync(Arg.Any<CancellationToken>());
    }
}
