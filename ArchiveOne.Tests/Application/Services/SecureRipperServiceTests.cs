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
/// Read verification itself (retries, fallback, read counts) is covered by MultiReadRippingStrategyTests.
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
    public async Task StreamTrackSecurelyAsync_ShouldYieldWholeTrack_WithValidAudioTrack()
    {
        // Arrange
        var track = Track.Create(1, 150, 176).Value; // 26 sectors

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        // Act
        var audio = await ReadAllAsync(track);

        // Assert
        audio.Length.Should().Be(2352 * 26);
        await _mockDrive.Received(1).SupportsC2Async(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldYieldChunksInOrderAndReportProgressPerChunk()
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

        var progressReports = new List<RippingProgress>();

        // Act
        var chunks = new List<byte[]>();
        await foreach (var chunk in _service.StreamTrackSecurelyAsync(track, OffsetReadContext.None, new InlineProgress<RippingProgress>(progressReports.Add)))
        {
            chunks.Add(chunk.ToArray());
        }

        // Assert
        chunks.Select(c => c.Length).Should().Equal(2352 * 26, 2352 * 26, 2352 * 8);
        var audio = chunks.SelectMany(c => c).ToArray();
        audio[0].Should().Be(150);
        audio[^1].Should().Be(209);

        progressReports.Select(p => p.CurrentSector).Should().Equal(0, 26, 52, 60);
        progressReports.Should().OnlyContain(p => p.TotalSectors == 60
            && p.RippingStrategy == "Multiple-Read Verification" && !p.C2Supported);
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldUseMultiReadVerification_WhenDriveReportsC2Support()
    {
        // Arrange
        var track = Track.Create(1, 150, 176).Value; // 26 sectors

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(true);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(new byte[2352 * 26]));

        var progressReports = new List<RippingProgress>();

        // Act
        await ReadAllAsync(track, new InlineProgress<RippingProgress>(progressReports.Add));

        // Assert
        progressReports.Should().NotBeEmpty();
        progressReports.Should().OnlyContain(p => p.RippingStrategy == "Multiple-Read Verification");
        progressReports.Should().OnlyContain(p => p.C2Supported);
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldSumRetryAndErrorCountsIntoProgress()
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

        // Act
        var audio = await ReadAllAsync(track, new InlineProgress<RippingProgress>(progressReports.Add));

        // Assert
        audio.Should().OnlyContain(b => b == 0x02);
        progressReports[^1].RetryCount.Should().Be(2);
        progressReports[^1].ErrorCount.Should().Be(2);
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowReadError_WhenDriveReturnsShortBuffer()
    {
        // Arrange
        var track = Track.Create(1, 150, 176).Value; // 26 sectors

        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Result<byte[]>.Success(new byte[2352 * (callInfo.ArgAt<int>(1) - 1)])); // always one sector short

        // Act
        Func<Task> read = () => ReadAllAsync(track);

        // Assert (the bulk read falls back to 10-sector reads, which are short as well)
        var exception = await read.Should().ThrowAsync<SecureRipException>()
            .WithMessage("Incomplete audio read*");
        exception.Which.Error.Code.Should().Be(ErrorCodes.ReadError);
        exception.Which.Error.Message.Should().Contain("sector 150");
        exception.Which.Error.Message.Should().Contain((2352 * 10).ToString());
        exception.Which.Error.Message.Should().Contain((2352 * 9).ToString());
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowSecureRipExceptionWithOriginalError_WhenReadFails()
    {
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Read failed at sector 0")));
        Func<Task> read = () => ReadAllAsync(Track.Create(1, 0, 26).Value);

        var exception = await read.Should().ThrowAsync<SecureRipException>();
        exception.Which.Error.Code.Should().Be(ErrorCodes.ReadError);
        exception.Which.Error.Message.Should().Be("Read failed at sector 0");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowInvalidOperation_WithDataTrack()
    {
        var track = new Track { Number = 1, StartFrame = 150, EndFrame = 176, Type = TrackType.Data };

        Func<Task> read = () => ReadAllAsync(track);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("Cannot rip non-audio track");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldThrowInvalidOperation_WithInvalidTrackRange()
    {
        var track = new Track { Number = 1, StartFrame = 176, EndFrame = 176, Type = TrackType.Audio };

        Func<Task> read = () => ReadAllAsync(track);

        await read.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Invalid track: end sector must be greater than start sector");
    }

    [Fact]
    public async Task StreamTrackSecurelyAsync_ShouldRespectCancellationToken()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();
        _mockDrive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> read = () => ReadAllAsync(Track.Create(1, 150, 200).Value, null, cts.Token);

        await read.Should().ThrowAsync<OperationCanceledException>();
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

    private async Task<byte[]> ReadAllAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var audio = new List<byte>();
        await foreach (var chunk in _service.StreamTrackSecurelyAsync(track, OffsetReadContext.None, progress, cancellationToken))
        {
            audio.AddRange(chunk.ToArray());
        }
        return audio.ToArray();
    }
}
