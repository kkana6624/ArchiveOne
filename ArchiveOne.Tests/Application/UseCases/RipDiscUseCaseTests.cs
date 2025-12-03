using System.Runtime.InteropServices;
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
    private readonly ICdDriveFactory _driveFactory;
    private readonly IEncoderFactory _encoderFactory;
    private readonly IFileStorageService _fileStorageService;
    private readonly IOutputPathStrategy _outputPathStrategy;
    private readonly ITagWriter _tagWriter;
    private readonly ILogger<RipDiscUseCase> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly RipDiscUseCase _useCase;
    private readonly ICdDrive _drive;
    private readonly IEncoder _encoder;

    public RipDiscUseCaseTests()
    {
        _driveFactory = Substitute.For<ICdDriveFactory>();
        _encoderFactory = Substitute.For<IEncoderFactory>();
        _fileStorageService = Substitute.For<IFileStorageService>();
        _outputPathStrategy = Substitute.For<IOutputPathStrategy>();
        _tagWriter = Substitute.For<ITagWriter>();
        _logger = Substitute.For<ILogger<RipDiscUseCase>>();
        _loggerFactory = Substitute.For<ILoggerFactory>();
        _loggerFactory.CreateLogger(Arg.Any<string>()).Returns(Substitute.For<ILogger>());

        _drive = Substitute.For<ICdDrive>();
        _driveFactory.Create(Arg.Any<CdDriveInfo>()).Returns(_drive);

        _encoder = Substitute.For<IEncoder>();
        _encoderFactory.Create(Arg.Any<EncoderSettings>()).Returns(_encoder);

        _useCase = new RipDiscUseCase(
            _driveFactory,
            _encoderFactory,
            _fileStorageService,
            _outputPathStrategy,
            _tagWriter,
            _logger,
            _loggerFactory);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSucceed_WhenEverythingWorks()
    {
        // Skip on Windows if needed, but here we mock everything so it should run anywhere.
        // However, the prompt said: "If any existing tests try to run .exe files, mark them...".
        // This test mocks everything so it shouldn't run .exe files.

        // Arrange
        var driveInfo = new CdDriveInfo("D:", "Test Drive");
        var tracks = new List<Track>
        {
            Track.Create(1, 0, 7500, TrackType.Audio).Value
        };
        var items = tracks.Select(t => (t, (TrackMetadata?)null));

        var settings = new List<EncoderSettings>
        {
            new("WAV", ".wav")
        };
        var outputDir = Path.Combine(Path.GetTempPath(), "output");
        var progress = Substitute.For<IProgress<(int, PipelineProgress)>>();

        // Setup Drive behavior
        _drive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false); // Use MultiRead strategy

        // 7500 frames * 2352 bytes/frame / 26 sectors/chunk approx...
        // Actually, just ensuring ReadSectorsAsync returns success is enough for the loop.
        // The loop in SecureRipperService reads in chunks.
        // We need to make sure ReadSectorsAsync returns valid data for the range requested.
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                int count = x.ArgAt<int>(1);
                return Result<byte[]>.Success(new byte[count * 2352]);
            });

        // Setup Encoder behavior
        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        _encoder.EncoderName.Returns("WAV");
        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        // Setup Strategy
        _outputPathStrategy.GenerateRelativePath(Arg.Any<Track>(), Arg.Any<TrackMetadata?>(), Arg.Any<string>())
            .Returns("Relative/Path.wav");

        // Act
        var result = await _useCase.ExecuteAsync(driveInfo, items, settings, outputDir, progress, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _fileStorageService.Received(1).CreateDirectoryAsync(outputDir);
        _driveFactory.Received(1).Create(driveInfo);
        _encoderFactory.Received(1).Create(settings[0]);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFail_WhenNoTracks()
    {
        var result = await _useCase.ExecuteAsync(
            new CdDriveInfo("D:", "Drive"),
            Enumerable.Empty<(Track, TrackMetadata?)>(),
            new List<EncoderSettings> { new("WAV", ".wav") },
            "out",
            null!,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFail_WhenNoEncoders()
    {
        var tracks = new List<Track> { Track.Create(1, 0, 100).Value };
        var items = tracks.Select(t => (t, (TrackMetadata?)null));

        var result = await _useCase.ExecuteAsync(
            new CdDriveInfo("D:", "Drive"),
            items,
            Enumerable.Empty<EncoderSettings>(),
            "out",
            null!,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldCleanup_WhenEncoderFails()
    {
        // Arrange
        var driveInfo = new CdDriveInfo("D:", "Test Drive");
        var tracks = new List<Track>
        {
            Track.Create(1, 0, 7500, TrackType.Audio).Value
        };
        var items = tracks.Select(t => (t, (TrackMetadata?)null));

        var settings = new List<EncoderSettings>
        {
            new("WAV", ".wav")
        };
        var outputDir = Path.Combine(Path.GetTempPath(), "output");
        var mockRelativePath = Path.Combine("MockAlbum", "Track01.wav");
        var expectedOutputFile = Path.Combine(outputDir, mockRelativePath);

        _drive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352])); // Just one sector to start

        // Setup Encoder to fail at start
        _encoder.EncoderName.Returns("WAV");
        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Failure(new Error("ENC_FAIL", "Encoder failed")));

        // Setup Strategy
        _outputPathStrategy.GenerateRelativePath(Arg.Any<Track>(), Arg.Any<TrackMetadata?>(), Arg.Any<string>())
            .Returns(mockRelativePath);

        _fileStorageService.ExistsAsync(expectedOutputFile).Returns(true);

        // Act
        var result = await _useCase.ExecuteAsync(driveInfo, items, settings, outputDir, null!, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        // The failure happens inside RippingPipeline -> InitializeEncoderStreamsAsync
        // RippingPipeline catches and returns failure. UseCase receives failure.
        // UseCase sees failure and calls DeleteIncompleteFilesAsync.

        await _fileStorageService.Received(1).DeleteFileAsync(expectedOutputFile);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldUseMetadata_WhenPresent()
    {
        // Arrange
        var driveInfo = new CdDriveInfo("D:", "Test Drive");
        var track = Track.Create(1, 0, 7500, TrackType.Audio).Value;
        var metadata = new TrackMetadata
        {
            Title = "Come Together",
            Album = "Abbey Road",
            Artist = "The Beatles",
            Genre = "Rock",
            Year = 1969,
            TrackNumber = 1,
            ArchiveOneId = Guid.NewGuid()
        };
        var items = new List<(Track, TrackMetadata?)> { (track, metadata) };

        var settings = new List<EncoderSettings> { new("WAV", ".wav") };
        var outputDir = Path.Combine(Path.GetTempPath(), "output");
        var mockRelativePath = Path.Combine("Abbey Road", "01. Come Together.wav");
        var expectedOutputFile = Path.Combine(outputDir, mockRelativePath);
        var expectedAlbumDir = Path.GetDirectoryName(expectedOutputFile);

        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352]));

        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        // Setup Strategy
        _outputPathStrategy.GenerateRelativePath(Arg.Any<Track>(), Arg.Any<TrackMetadata?>(), Arg.Any<string>())
            .Returns(mockRelativePath);

        // Act
        await _useCase.ExecuteAsync(driveInfo, items, settings, outputDir, null, CancellationToken.None);

        // Assert
        // Verify strategy usage
        _outputPathStrategy.Received(1).GenerateRelativePath(track, metadata, ".wav");

        // Verify album directory created (parent of the full path)
        await _fileStorageService.Received(1).CreateDirectoryAsync(expectedAlbumDir);

        // Verify encoder initialized with correct path
        _encoderFactory.Received(1).Create(Arg.Is<EncoderSettings>(s => s == settings[0]));

        // RippingPipeline calls encoder.BeginStreamAsync with the outputPath.
        // So we should verify _encoder.BeginStreamAsync was called with expectedOutputFile.
        await _encoder.Received(1).BeginStreamAsync(expectedOutputFile, Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>());

        // Verify tags written
        _tagWriter.Received(1).WriteMetadata(expectedOutputFile, metadata);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldUseFallback_WhenMetadataMissing()
    {
        // Arrange
        var driveInfo = new CdDriveInfo("D:", "Test Drive");
        var track = Track.Create(2, 0, 7500, TrackType.Audio).Value;
        var items = new List<(Track, TrackMetadata?)> { (track, null) };

        var settings = new List<EncoderSettings> { new("WAV", ".wav") };
        var outputDir = Path.Combine(Path.GetTempPath(), "output");
        var mockRelativePath = Path.Combine("Unknown Album", "Track02.wav");
        var expectedOutputFile = Path.Combine(outputDir, mockRelativePath);
        var expectedAlbumDir = Path.GetDirectoryName(expectedOutputFile);

        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352]));

        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        // Setup Strategy
        _outputPathStrategy.GenerateRelativePath(Arg.Any<Track>(), Arg.Any<TrackMetadata?>(), Arg.Any<string>())
            .Returns(mockRelativePath);

        // Act
        await _useCase.ExecuteAsync(driveInfo, items, settings, outputDir, null, CancellationToken.None);

        // Assert
        // Verify strategy usage
        _outputPathStrategy.Received(1).GenerateRelativePath(track, null, ".wav");

        // Verify album directory created
        await _fileStorageService.Received(1).CreateDirectoryAsync(expectedAlbumDir);
        await _encoder.Received(1).BeginStreamAsync(expectedOutputFile, Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSanitizePaths()
    {
        // Arrange
        var driveInfo = new CdDriveInfo("D:", "Test Drive");
        var track = Track.Create(1, 0, 7500, TrackType.Audio).Value;
        // Metadata with invalid chars
        var metadata = new TrackMetadata
        {
            Title = "Love/Hate: A Story",
            Album = "AC/DC",
            Artist = "Artist",
            Genre = "Genre",
            Year = 2020,
            TrackNumber = 1,
            ArchiveOneId = Guid.NewGuid()
        };
        var items = new List<(Track, TrackMetadata?)> { (track, metadata) };

        var settings = new List<EncoderSettings> { new("WAV", ".wav") };
        var outputDir = Path.Combine(Path.GetTempPath(), "output");

        // Strategy is responsible for sanitization now, so we just mock the result
        var mockRelativePath = Path.Combine("AC_DC", "01. Love_Hate_ A Story.wav");
        var expectedOutputFile = Path.Combine(outputDir, mockRelativePath);
        var expectedAlbumDir = Path.GetDirectoryName(expectedOutputFile);

        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352]));

        var encoderStream = Substitute.For<IEncoderStream>();
        encoderStream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        encoderStream.CompleteAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        _encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(encoderStream));

        // Setup Strategy
        _outputPathStrategy.GenerateRelativePath(Arg.Any<Track>(), Arg.Any<TrackMetadata?>(), Arg.Any<string>())
            .Returns(mockRelativePath);

        // Act
        await _useCase.ExecuteAsync(driveInfo, items, settings, outputDir, null, CancellationToken.None);

        // Assert
        // Verify strategy usage
        _outputPathStrategy.Received(1).GenerateRelativePath(track, metadata, ".wav");

        await _fileStorageService.Received(1).CreateDirectoryAsync(expectedAlbumDir);
        await _encoder.Received(1).BeginStreamAsync(expectedOutputFile, Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }
}
