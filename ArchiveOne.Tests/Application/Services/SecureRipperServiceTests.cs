using FluentAssertions;
using NSubstitute;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Unit tests for SecureRipperService.
/// </summary>
public sealed class SecureRipperServiceTests
{
    private readonly ICdDrive _mockDrive;
    private readonly ILogger<SecureRipperService> _mockLogger;
    private readonly SecureRipperService _service;

    public SecureRipperServiceTests()
    {
        _mockDrive = Substitute.For<ICdDrive>();
        _mockLogger = Substitute.For<ILogger<SecureRipperService>>();
        // Cache defeat off and no retry delay: keeps read counts deterministic and tests fast.
        _service = new SecureRipperService(_mockDrive, _mockLogger,
            new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0 });
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldSucceed_WithValidAudioTrack()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176, // 26 sectors
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Length.Should().Be(2352 * 26);
        await _mockDrive.Received(1).SupportsC2Async(Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldFail_WithDataTrack()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176,
            Type = TrackType.Data
        };

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        result.Error.Value.Message.Should().Contain("non-audio track");
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldFail_WithInvalidTrackRange()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 176,
            EndFrame = 150, // Invalid: end < start
            Type = TrackType.Audio
        };

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
        result.Error.Value.Message.Should().Contain("end sector must be greater than start sector");
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldReportProgress()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176, // 26 sectors
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        var progressReports = new List<RippingProgress>();
        var progress = new InlineProgress<RippingProgress>(p => progressReports.Add(p));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track, progress);
        


        // Assert
        result.IsSuccess.Should().BeTrue();
        progressReports.Should().NotBeEmpty();
        progressReports.Should().HaveCountGreaterOrEqualTo(2); // At least initial and final progress

        // Check initial progress
        progressReports[0].CurrentSector.Should().Be(0);
        progressReports[0].TotalSectors.Should().Be(26);
        progressReports[0].C2Supported.Should().BeFalse();
        progressReports[0].RippingStrategy.Should().Be("Multiple-Read Verification");
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldReportC2Status()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176,
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        var progressReports = new List<RippingProgress>();
        var progress = new InlineProgress<RippingProgress>(p => progressReports.Add(p));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track, progress);
        


        // Assert
        result.IsSuccess.Should().BeTrue();
        progressReports.Should().NotBeEmpty("progress reports should be recorded");
        
        // Verify all progress reports contain C2 information
        progressReports.Should().OnlyContain(p => p.C2Supported == false);
        progressReports.Should().OnlyContain(p => p.RippingStrategy == "Multiple-Read Verification");
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldFallbackToSmallerChunks_WhenBulkReadFails()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176, // 26 sectors
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);

        // First call (bulk read of 26 sectors) fails
        _mockDrive.ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Bulk read failed")));

        // Subsequent calls (10-sector chunks) succeed
        _mockDrive.ReadSectorsAsync(Arg.Is<int>(s => s >= 150 && s < 176 && s != 150), 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 10]));
        _mockDrive.ReadSectorsAsync(150, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 10]));
        _mockDrive.ReadSectorsAsync(160, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 10]));
        _mockDrive.ReadSectorsAsync(170, 6, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 6]));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Length.Should().Be(2352 * 26);

        // Verify fallback was used
        await _mockDrive.Received(1).ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(150, 10, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(160, 10, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(170, 6, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldPropagateError_WhenAllReadsFail()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176,
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Read failed")));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadError);
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldRespectCancellationToken()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 200, // Multiple chunks
            Type = TrackType.Audio
        };

        var cts = new CancellationTokenSource();
        cts.Cancel(); // Cancel immediately

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _service.ReadTrackSecurelyAsync(track, null, cts.Token)
        );
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldProcessMultipleChunks()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 202, // 52 sectors = 2 chunks of 26
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                int count = callInfo.ArgAt<int>(1);
                return Result<byte[]>.Success(new byte[2352 * count]);
            });

        var progressReports = new List<RippingProgress>();
        var progress = new InlineProgress<RippingProgress>(p => progressReports.Add(p));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track, progress);
        


        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Length.Should().Be(2352 * 52);

        // Verify multiple chunks were read
        await _mockDrive.Received(2).ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(176, 26, Arg.Any<CancellationToken>());

        // Verify progress was reported for each chunk
        progressReports.Should().HaveCountGreaterOrEqualTo(3); // Initial + 2 chunks
    }

    [Fact]
    public void Constructor_ShouldThrowException_WhenDriveIsNull()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new SecureRipperService(null!, _mockLogger));
    }

    [Fact]
    public void Constructor_ShouldThrowException_WhenLoggerIsNull()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new SecureRipperService(_mockDrive, null!));
    }
    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldFail_WhenDriveReturnsShortBuffer()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 150,
            EndFrame = 176, // 26 sectors
            Type = TrackType.Audio
        };

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Result<byte[]>.Success(new byte[2352 * (callInfo.ArgAt<int>(1) - 1)])); // always one sector short

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track);

        // Assert (the bulk read falls back to 10-sector reads, which are short as well)
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadError);
        result.Error.Value.Message.Should().Contain("sector 150");
        result.Error.Value.Message.Should().Contain((2352 * 10).ToString());
        result.Error.Value.Message.Should().Contain((2352 * 9).ToString());
    }

    [Fact]
    public async Task StreamingRejectsShortPcmInsteadOfCompletingWithMissingAudio()
    {
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352]));
        Func<Task> read = async () =>
        {
            await foreach (var _ in _service.StreamTrackSecurelyAsync(Track.Create(1, 0, 26).Value)) { }
        };
        await read.Should().ThrowAsync<IOException>().WithMessage("Incomplete audio read*");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowSecureRipExceptionWithOriginalError_WhenReadFails()
    {
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Read failed at sector 0")));
        Func<Task> read = async () =>
        {
            await foreach (var _ in _service.StreamTrackSecurelyAsync(Track.Create(1, 0, 26).Value)) { }
        };

        var exception = await read.Should().ThrowAsync<SecureRipException>();
        exception.Which.Error.Code.Should().Be(ErrorCodes.ReadError);
        exception.Which.Error.Message.Should().Be("Read failed at sector 0");
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldUseMultiReadVerification_WhenDriveReportsC2Support()
    {
        // Arrange
        var track = Track.Create(1, 150, 176).Value; // 26 sectors

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(true);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        var progressReports = new List<RippingProgress>();
        var progress = new InlineProgress<RippingProgress>(p => progressReports.Add(p));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track, progress);

        // Assert
        result.IsSuccess.Should().BeTrue();
        progressReports.Should().NotBeEmpty();
        progressReports.Should().OnlyContain(p => p.RippingStrategy == "Multiple-Read Verification");
        progressReports.Should().OnlyContain(p => p.C2Supported);
    }

    [Fact]
    public async Task ReadTrackSecurelyAsync_ShouldSumRetryAndErrorCountsIntoProgress()
    {
        // Arrange: 2 chunks; each chunk reads A, B, B (one mismatch, one extra read)
        var track = Track.Create(1, 150, 202).Value; // 52 sectors

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        var callsPerSector = new Dictionary<int, int>();
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                int sector = callInfo.ArgAt<int>(0);
                int count = callInfo.ArgAt<int>(1);
                callsPerSector[sector] = callsPerSector.GetValueOrDefault(sector) + 1;
                var data = new byte[2352 * count];
                Array.Fill<byte>(data, callsPerSector[sector] == 1 ? (byte)0x01 : (byte)0x02);
                return Result<byte[]>.Success(data);
            });

        var progressReports = new List<RippingProgress>();
        var progress = new InlineProgress<RippingProgress>(p => progressReports.Add(p));

        // Act
        var result = await _service.ReadTrackSecurelyAsync(track, progress);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().OnlyContain(b => b == 0x02);
        progressReports[^1].RetryCount.Should().Be(2);
        progressReports[^1].ErrorCount.Should().Be(2);
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowUnverifiableSector_WhenReadsNeverMatch()
    {
        // Arrange: every read returns different content
        var service = new SecureRipperService(_mockDrive, _mockLogger,
            new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0, MaxRetries = 3 });
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        byte counter = 0;
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var data = new byte[2352 * callInfo.ArgAt<int>(1)];
                Array.Fill(data, ++counter);
                return Result<byte[]>.Success(data);
            });
        Func<Task> read = async () =>
        {
            await foreach (var _ in service.StreamTrackSecurelyAsync(Track.Create(1, 0, 10).Value)) { }
        };

        // Act & Assert
        var exception = await read.Should().ThrowAsync<SecureRipException>();
        exception.Which.Error.Code.Should().Be(ErrorCodes.UnverifiableSector);
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowInvalidOperation_WithDataTrack()
    {
        var track = new Track { Number = 1, StartFrame = 150, EndFrame = 176, Type = TrackType.Data };

        Func<Task> read = async () =>
        {
            await foreach (var _ in _service.StreamTrackSecurelyAsync(track)) { }
        };

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("Cannot rip non-audio track");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowInvalidOperation_WithInvalidTrackRange()
    {
        var track = new Track { Number = 1, StartFrame = 176, EndFrame = 176, Type = TrackType.Audio };

        Func<Task> read = async () =>
        {
            await foreach (var _ in _service.StreamTrackSecurelyAsync(track)) { }
        };

        await read.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Invalid track: end sector must be greater than start sector");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldRespectCancellationToken()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> read = async () =>
        {
            await foreach (var _ in _service.StreamTrackSecurelyAsync(Track.Create(1, 150, 200).Value, null, cts.Token)) { }
        };

        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ReadAndStream_ShouldReturnTheSameAudioAndProgressSequence()
    {
        // Arrange: 60 sectors = chunks of 26, 26 and 8; data encodes the sector number
        var track = Track.Create(1, 150, 210).Value;
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                int sector = callInfo.ArgAt<int>(0);
                int count = callInfo.ArgAt<int>(1);
                var data = new byte[2352 * count];
                for (int i = 0; i < count; i++)
                {
                    Array.Fill(data, (byte)(sector + i), i * 2352, 2352);
                }
                return Result<byte[]>.Success(data);
            });

        var readReports = new List<RippingProgress>();
        var streamReports = new List<RippingProgress>();

        // Act
        var read = await _service.ReadTrackSecurelyAsync(track, new InlineProgress<RippingProgress>(readReports.Add));
        var chunks = new List<byte[]>();
        await foreach (var chunk in _service.StreamTrackSecurelyAsync(track, new InlineProgress<RippingProgress>(streamReports.Add)))
        {
            chunks.Add(chunk.ToArray());
        }

        // Assert
        read.IsSuccess.Should().BeTrue();
        chunks.Select(c => c.Length).Should().Equal(2352 * 26, 2352 * 26, 2352 * 8);
        chunks.SelectMany(c => c).Should().Equal(read.Value);
        read.Value[0].Should().Be(150);
        read.Value[^1].Should().Be(209);

        readReports.Select(p => p.CurrentSector).Should().Equal(0, 26, 52, 60);
        readReports.Should().OnlyContain(p => p.TotalSectors == 60
            && p.RippingStrategy == "Multiple-Read Verification" && !p.C2Supported);
        streamReports.Should().BeEquivalentTo(readReports, o => o.WithStrictOrdering());
    }
}
