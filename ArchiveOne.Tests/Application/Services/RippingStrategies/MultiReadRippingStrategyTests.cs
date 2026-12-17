using FluentAssertions;
using NSubstitute;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services.RippingStrategies;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Application.Services.RippingStrategies;

/// <summary>
/// Unit tests for MultiReadRippingStrategy (secure multi-read verification).
/// </summary>
public sealed class MultiReadRippingStrategyTests
{
    private const int BytesPerSector = 2352;

    private readonly ICdDrive _mockDrive;
    private readonly ILogger _mockLogger;

    public MultiReadRippingStrategyTests()
    {
        _mockDrive = Substitute.For<ICdDrive>();
        _mockLogger = Substitute.For<ILogger>();
    }

    private MultiReadRippingStrategy CreateStrategy(RippingConfiguration? config = null) =>
        new(_mockDrive, _mockLogger, config ?? new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0 });

    private static byte[] Filled(int sectors, byte value)
    {
        var data = new byte[sectors * BytesPerSector];
        Array.Fill(data, value);
        return data;
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldSucceedWithoutRetries_WhenTwoReadsMatch()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(Filled(10, 0xAA)));
        var strategy = CreateStrategy();

        // Act
        var result = await strategy.ReadChunkAsync(100, 10, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Data.Should().Equal(Filled(10, 0xAA));
        result.Value.RetryCount.Should().Be(0);
        result.Value.ErrorCount.Should().Be(0);
        await _mockDrive.Received(2).ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldAcceptMatchingContent_WhenFirstReadDiffers()
    {
        // Arrange: A, B, B
        _mockDrive.ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>())
            .Returns(
                Result<byte[]>.Success(Filled(10, 0x0A)),
                Result<byte[]>.Success(Filled(10, 0x0B)),
                Result<byte[]>.Success(Filled(10, 0x0B)));
        var strategy = CreateStrategy();

        // Act
        var result = await strategy.ReadChunkAsync(100, 10, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Data.Should().Equal(Filled(10, 0x0B));
        result.Value.RetryCount.Should().BeGreaterOrEqualTo(1);
        result.Value.ErrorCount.Should().Be(1);
        await _mockDrive.Received(3).ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldFailWithUnverifiableSector_WhenReadsNeverMatch()
    {
        // Arrange: every read returns different content
        byte counter = 0;
        _mockDrive.ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>())
            .Returns(_ => Result<byte[]>.Success(Filled(10, ++counter)));
        var strategy = CreateStrategy(new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0, MaxRetries = 3 });

        // Act
        var result = await strategy.ReadChunkAsync(100, 10, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.UnverifiableSector);
        result.Error.Value.Message.Should().Contain("100");
        await _mockDrive.Received(5).ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldReturnReadError_WhenAllReadsFail()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Read failed")));
        var strategy = CreateStrategy(new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0, MaxRetries = 3 });

        // Act
        var result = await strategy.ReadChunkAsync(100, 10, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadError);
        await _mockDrive.Received(5).ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldTreatShortBufferAsFailedRead()
    {
        // Arrange: short, then two full identical reads
        _mockDrive.ReadSectorsAsync(100, 10, Arg.Any<CancellationToken>())
            .Returns(
                Result<byte[]>.Success(Filled(5, 0xAA)),
                Result<byte[]>.Success(Filled(10, 0xAA)),
                Result<byte[]>.Success(Filled(10, 0xAA)));
        var strategy = CreateStrategy();

        // Act
        var result = await strategy.ReadChunkAsync(100, 10, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Data.Length.Should().Be(10 * BytesPerSector);
        result.Value.ErrorCount.Should().Be(1);
        result.Value.RetryCount.Should().Be(1);
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldReadFarAwayDummySectorBetweenPasses_WhenCacheDefeatEnabled()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Result<byte[]>.Success(new byte[callInfo.ArgAt<int>(1) * BytesPerSector]));
        var strategy = CreateStrategy(new RippingConfiguration
        {
            CacheDefeatEnabled = true,
            CacheDefeatDistanceSectors = 10000,
            CacheDefeatSectorCount = 1,
            RetryDelayMs = 0
        });

        // Act
        var result = await strategy.ReadChunkAsync(20000, 10, CancellationToken.None);

        // Assert: read, dummy read (sector - distance), read
        result.IsSuccess.Should().BeTrue();
        Received.InOrder(() =>
        {
            _mockDrive.ReadSectorsAsync(20000, 10, Arg.Any<CancellationToken>());
            _mockDrive.ReadSectorsAsync(10000, 1, Arg.Any<CancellationToken>());
            _mockDrive.ReadSectorsAsync(20000, 10, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldPlaceDummyReadAfterChunk_WhenSectorIsNearDiscStart()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Result<byte[]>.Success(new byte[callInfo.ArgAt<int>(1) * BytesPerSector]));
        var strategy = CreateStrategy(new RippingConfiguration { CacheDefeatEnabled = true, RetryDelayMs = 0 });

        // Act
        var result = await strategy.ReadChunkAsync(150, 10, CancellationToken.None);

        // Assert: target = sector + count + distance
        result.IsSuccess.Should().BeTrue();
        await _mockDrive.Received(1).ReadSectorsAsync(150 + 10 + 10000, 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldIgnoreCacheDefeatReadFailure()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Out of range")));
        _mockDrive.ReadSectorsAsync(150, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(Filled(10, 0x11)));
        var strategy = CreateStrategy(new RippingConfiguration { CacheDefeatEnabled = true, RetryDelayMs = 0 });

        // Act
        var result = await strategy.ReadChunkAsync(150, 10, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ErrorCount.Should().Be(0);
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldSplitIntoVerifiedSubChunks_WhenBulkReadFails()
    {
        // Arrange
        _mockDrive.ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "Bulk read failed")));
        _mockDrive.ReadSectorsAsync(150, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(Filled(10, 0x01)));
        _mockDrive.ReadSectorsAsync(160, 10, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(Filled(10, 0x02)));
        _mockDrive.ReadSectorsAsync(170, 6, Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Success(Filled(6, 0x03)));
        var strategy = CreateStrategy();

        // Act
        var result = await strategy.ReadChunkAsync(150, 26, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Data.Should().Equal(Filled(10, 0x01).Concat(Filled(10, 0x02)).Concat(Filled(6, 0x03)));
        result.Value.ErrorCount.Should().Be(1); // the failed bulk read
        await _mockDrive.Received(1).ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(150, 10, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(160, 10, Arg.Any<CancellationToken>());
        await _mockDrive.Received(2).ReadSectorsAsync(170, 6, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadChunkAsync_ShouldNotSplit_WhenBulkReadsSucceedButMismatch()
    {
        // Arrange: bulk reads always differ
        byte counter = 0;
        _mockDrive.ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>())
            .Returns(_ => Result<byte[]>.Success(Filled(26, ++counter)));
        var strategy = CreateStrategy(new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0, MaxRetries = 2 });

        // Act
        var result = await strategy.ReadChunkAsync(150, 26, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.UnverifiableSector);
        await _mockDrive.Received(4).ReadSectorsAsync(150, 26, Arg.Any<CancellationToken>());
        await _mockDrive.DidNotReceive().ReadSectorsAsync(Arg.Any<int>(), 10, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(1, 10, 0, 26, 10, 1, 10000)]   // RequiredMatches < 2
    [InlineData(2, -1, 0, 26, 10, 1, 10000)]   // MaxRetries < 0
    [InlineData(2, 10, -1, 26, 10, 1, 10000)]  // RetryDelayMs < 0
    [InlineData(2, 10, 0, 0, 10, 1, 10000)]    // BulkSectorCount <= 0
    [InlineData(2, 10, 0, 26, 0, 1, 10000)]    // FallbackSectorCount <= 0
    [InlineData(2, 10, 0, 26, 10, 0, 10000)]   // CacheDefeatSectorCount <= 0
    [InlineData(2, 10, 0, 26, 10, 1, 0)]       // CacheDefeatDistanceSectors <= 0 while enabled
    public void Constructor_ShouldThrow_WhenConfigurationIsInvalid(
        int requiredMatches, int maxRetries, int retryDelayMs, int bulk, int fallback, int defeatCount, int defeatDistance)
    {
        var config = new RippingConfiguration
        {
            RequiredMatches = requiredMatches,
            MaxRetries = maxRetries,
            RetryDelayMs = retryDelayMs,
            BulkSectorCount = bulk,
            FallbackSectorCount = fallback,
            CacheDefeatEnabled = true,
            CacheDefeatSectorCount = defeatCount,
            CacheDefeatDistanceSectors = defeatDistance
        };

        var act = () => new MultiReadRippingStrategy(_mockDrive, _mockLogger, config);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
