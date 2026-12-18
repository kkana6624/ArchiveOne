using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.UseCases;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.UseCases;

public sealed class RipDiscUseCaseTests
{
    private const string OutputDir = "/tmp/output";
    private static readonly CdDriveInfo DriveInfo = new("D:", "Test Drive");

    private readonly ICdDriveFactory _driveFactory;
    private readonly IEncoderFactory _encoderFactory;
    private readonly IFileStorageService _fileStorageService;
    private readonly ILogger<RipDiscUseCase> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly RipDiscUseCase _useCase;
    private readonly ICdDrive _drive;
    private readonly IEncoder _encoder;
    private readonly IEncoderStream _encoderStream;
    private readonly ConcurrentQueue<string> _streamPaths = new();

    public RipDiscUseCaseTests()
    {
        _driveFactory = Substitute.For<ICdDriveFactory>();
        _encoderFactory = Substitute.For<IEncoderFactory>();
        _fileStorageService = Substitute.For<IFileStorageService>();
        _logger = Substitute.For<ILogger<RipDiscUseCase>>();
        _loggerFactory = Substitute.For<ILoggerFactory>();
        _loggerFactory.CreateLogger(Arg.Any<string>()).Returns(Substitute.For<ILogger>());

        _drive = Substitute.For<ICdDrive>();
        _driveFactory.Create(Arg.Any<CdDriveInfo>()).Returns(_drive);

        // A drive that returns exactly the requested number of silent sectors (MultiRead strategy).
        _drive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x => Result<byte[]>.Success(new byte[x.ArgAt<int>(1) * CdAudio.BytesPerRawSector]));

        // An encoder whose streams accept everything; the temporary output paths are recorded.
        _encoderStream = Substitute.For<IEncoderStream>();
        _encoderStream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        _encoder = Substitute.For<IEncoder>();
        _encoder.EncoderName.Returns("WAV");
        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                _streamPaths.Enqueue(x.ArgAt<string>(0));
                return Result<IEncoderStream>.Success(_encoderStream);
            });
        _encoderFactory.Create(Arg.Any<EncoderSettings>()).Returns(_encoder);

        _useCase = new RipDiscUseCase(
            _driveFactory,
            _encoderFactory,
            _fileStorageService,
            _logger,
            _loggerFactory);
    }

    private static List<Track> CreateTracks(int count) =>
        Enumerable.Range(1, count)
            .Select(n => Track.Create(n, (n - 1) * 100, n * 100, TrackType.Audio).Value)
            .ToList();

    private static List<EncoderSettings> WavSettings() => [new("WAV", ".wav")];

    private static bool IsTemporaryOutput(string path, int trackNumber) =>
        Path.GetDirectoryName(path) == Path.GetDirectoryName(Path.Combine(OutputDir, "x")) &&
        Path.GetFileName(path).StartsWith($".{trackNumber:D2}-") &&
        path.EndsWith(".wav");

    [Fact]
    public async Task ExecuteAsync_ShouldCommitTemporaryOutputToTrackFile_WhenEverythingWorks()
    {
        // Arrange
        var tracks = CreateTracks(1);
        var settings = WavSettings();

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, tracks, settings, OutputDir, null, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        await _fileStorageService.Received(1).CreateDirectoryAsync(OutputDir);
        _driveFactory.Received(1).Create(DriveInfo);
        _encoderFactory.Received(1).Create(settings[0]);

        _streamPaths.Should().ContainSingle();
        var temporaryPath = _streamPaths.Single();
        IsTemporaryOutput(temporaryPath, 1).Should().BeTrue(temporaryPath);
        await _fileStorageService.Received(1).MoveFileAsync(temporaryPath, Path.Combine(OutputDir, "Track01.wav"));
        await _fileStorageService.Received(1).MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRipEveryTrackAndReportCompletionInOrder()
    {
        // Arrange
        var tracks = CreateTracks(3);
        var completed = new ConcurrentQueue<int>();
        var progress = new InlineProgress<(int TrackNumber, PipelineProgress Progress)>(p =>
        {
            if (p.Progress.CurrentStage == PipelineStage.Completed) completed.Enqueue(p.TrackNumber);
        });

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, tracks, WavSettings(), OutputDir, progress, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        completed.Should().Equal(1, 2, 3);
        _encoderFactory.Received(3).Create(Arg.Any<EncoderSettings>());
        var temporaryPaths = _streamPaths.ToArray();
        temporaryPaths.Should().HaveCount(3);
        for (var n = 1; n <= 3; n++)
        {
            IsTemporaryOutput(temporaryPaths[n - 1], n).Should().BeTrue(temporaryPaths[n - 1]);
            await _fileStorageService.Received(1).MoveFileAsync(temporaryPaths[n - 1], Path.Combine(OutputDir, $"Track{n:D2}.wav"));
        }
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReadExactlyTheTocRange_WhenDiscIsGivenWithOffsetZero()
    {
        // Arrange: HTOA disc; offset 0 must not read before track 1 or past the lead-out
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 300, 400).Value,
            Track.Create(2, 400, 500).Value,
        }).Value;
        var requested = new ConcurrentQueue<(int Start, int Count)>();
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                requested.Enqueue((x.ArgAt<int>(0), x.ArgAt<int>(1)));
                return Result<byte[]>.Success(new byte[x.ArgAt<int>(1) * CdAudio.BytesPerRawSector]);
            });

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, disc.Tracks, WavSettings(), OutputDir, null,
            CancellationToken.None, disc: disc);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        // Cache-defeat reads go 10000 sectors past the chunk; leave them out.
        var audioReads = requested.Where(r => r.Start < 10000).ToList();
        audioReads.Min(r => r.Start).Should().Be(300);
        audioReads.Max(r => r.Start + r.Count).Should().Be(500);
    }

    /// <summary>Rips track 2 of a three-track disc and returns the audio sectors read (cache-defeat reads left out).</summary>
    private async Task<(Result<RipDiscReport> Result, (int Start, int End) Range)> RipMiddleTrackAsync(ReadOffset? readOffset, bool withDisc = true)
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 100).Value,
            Track.Create(2, 100, 200).Value,
            Track.Create(3, 200, 300).Value,
        }).Value;
        var requested = new ConcurrentQueue<(int Start, int Count)>();
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                requested.Enqueue((x.ArgAt<int>(0), x.ArgAt<int>(1)));
                return Result<byte[]>.Success(new byte[x.ArgAt<int>(1) * CdAudio.BytesPerRawSector]);
            });

        var result = await _useCase.ExecuteAsync(DriveInfo, [disc.Tracks[1]], WavSettings(), OutputDir, null,
            CancellationToken.None, disc: withDisc ? disc : null, readOffset: readOffset);

        // Cache-defeat reads go 10000 sectors past the chunk; leave them out.
        var audioReads = requested.Where(r => r.Start < 10000).ToList();
        return (result, audioReads.Count == 0 ? (0, 0)
            : (audioReads.Min(r => r.Start), audioReads.Max(r => r.Start + r.Count)));
    }

    [Theory]
    [InlineData(588, 101, 201)]   // +1 sector: read one sector later
    [InlineData(-588, 99, 199)]   // -1 sector: read one sector earlier
    [InlineData(30, 100, 201)]    // not a whole sector: the next sector is needed for the tail
    [InlineData(-30, 99, 200)]
    public async Task ExecuteAsync_ShouldReadTheSectorsShiftedByTheConfiguredOffset(int samples, int start, int end)
    {
        var (result, range) = await RipMiddleTrackAsync(ReadOffset.Create(samples).Value);

        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        range.Should().Be((start, end));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReadAnOffsetThatIsNotSetAsZero()
    {
        var (result, range) = await RipMiddleTrackAsync(readOffset: null);

        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        range.Should().Be((100, 200));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFail_WhenANonZeroOffsetIsGivenWithoutTheDisc()
    {
        var (result, range) = await RipMiddleTrackAsync(ReadOffset.Create(30).Value, withDisc: false);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        range.Should().Be((0, 0), "nothing is read");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReadTheTocRange_WhenOffsetZeroIsGivenWithoutTheDisc()
    {
        var (result, range) = await RipMiddleTrackAsync(ReadOffset.Create(0).Value, withDisc: false);

        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        range.Should().Be((100, 200));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFail_WhenNoTracks()
    {
        var result = await _useCase.ExecuteAsync(
            DriveInfo,
            Enumerable.Empty<Track>(),
            WavSettings(),
            "out",
            null,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFail_WhenNoEncoders()
    {
        var result = await _useCase.ExecuteAsync(
            DriveInfo,
            CreateTracks(1),
            Enumerable.Empty<EncoderSettings>(),
            "out",
            null,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPreserveExistingOutput_WhenDestinationExists()
    {
        // Arrange
        var expectedOutputFile = Path.Combine(OutputDir, "Track01.wav");
        _fileStorageService.ExistsAsync(expectedOutputFile).Returns(true);

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, CreateTracks(1), WavSettings(), OutputDir, null, CancellationToken.None);

        // Assert: the use case refuses before any encoder is created or any sector read
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        result.Error.Value.Message.Should().Contain("already exists").And.Contain(expectedOutputFile);
        _encoderFactory.DidNotReceive().Create(Arg.Any<EncoderSettings>());
        await _drive.DidNotReceive().ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _fileStorageService.DidNotReceive().DeleteFileAsync(Arg.Any<string>());
        await _fileStorageService.DidNotReceive().MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFailWithEncoderInitializationFailed_WhenEncoderFactoryThrows()
    {
        // Arrange
        _encoderFactory.Create(Arg.Any<EncoderSettings>())
            .Returns(_ => throw new InvalidOperationException("lame.exe missing"));

        // Act
        var result = await _useCase.ExecuteAsync(
            DriveInfo, CreateTracks(1), [new EncoderSettings("MP3", ".mp3")], OutputDir, null, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.EncoderInitializationFailed);
        result.Error.Value.Message.Should().Contain("MP3").And.Contain("lame.exe missing");
        await _drive.DidNotReceive().ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _fileStorageService.DidNotReceive().MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStopBeforeNextTrack_WhenCancelledBetweenTracks()
    {
        // Arrange: cancel as soon as track 1 reports completion
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress<(int TrackNumber, PipelineProgress Progress)>(p =>
        {
            if (p.TrackNumber == 1 && p.Progress.CurrentStage == PipelineStage.Completed) cts.Cancel();
        });

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, CreateTracks(2), WavSettings(), OutputDir, progress, cts.Token);

        // Assert: track 1 stays committed, track 2 is never started
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        await _fileStorageService.Received(1).MoveFileAsync(Arg.Any<string>(), Path.Combine(OutputDir, "Track01.wav"));
        await _fileStorageService.DidNotReceive().MoveFileAsync(Arg.Any<string>(), Path.Combine(OutputDir, "Track02.wav"));
        _encoderFactory.Received(1).Create(Arg.Any<EncoderSettings>());
        _streamPaths.Should().ContainSingle();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldDeleteTemporaryOutput_WhenCancelledMidPipeline()
    {
        // Arrange: the user cancels while the first sectors are being read
        using var cts = new CancellationTokenSource();
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                cts.Cancel();
                return Result<byte[]>.Success(new byte[x.ArgAt<int>(1) * CdAudio.BytesPerRawSector]);
            });
        _fileStorageService.ExistsAsync(Arg.Is<string>(p => IsTemporaryOutput(p, 1))).Returns(true);

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, CreateTracks(1), WavSettings(), OutputDir, null, cts.Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        var temporaryPath = _streamPaths.Single();
        await _fileStorageService.Received().DeleteFileAsync(temporaryPath);
        await _fileStorageService.DidNotReceive().MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFailAndDeleteTemporaryOutput_WhenDriveReturnsShortBuffer()
    {
        // Arrange
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[CdAudio.BytesPerRawSector])); // always one sector, regardless of request

        // Temporary outputs (".01-<guid>.wav") exist; the archive destination does not.
        _fileStorageService.ExistsAsync(Arg.Is<string>(p => IsTemporaryOutput(p, 1))).Returns(true);

        // Act
        var result = await _useCase.ExecuteAsync(DriveInfo, CreateTracks(1), WavSettings(), OutputDir, null, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        await _encoderStream.DidNotReceive().CompleteAsync(Arg.Any<CancellationToken>());
        await _fileStorageService.Received().DeleteFileAsync(_streamPaths.Single());
        await _fileStorageService.DidNotReceive().MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }
}
