using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.UseCases;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.UseCases;

public sealed class LoadDiscUseCaseTests
{
    private readonly ICdDrive _drive;
    private readonly LoadDiscUseCase _useCase;

    public LoadDiscUseCaseTests()
    {
        _drive = Substitute.For<ICdDrive>();
        _useCase = new LoadDiscUseCase(_drive);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnDisc_WhenDiscIsPresentAndTocReadSucceeds()
    {
        // Arrange
        var expectedTracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 },
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000 }
        };
        var expectedDisc = Disc.Create(expectedTracks).Value;

        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(true);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Result<Disc>.Success(expectedDisc));

        // Act
        var result = await _useCase.ExecuteAsync();

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Tracks.Should().HaveCount(2);
        result.Value.Tracks.Should().BeEquivalentTo(expectedTracks);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnNoDiscError_WhenDiscIsNotPresent()
    {
        // Arrange
        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(false);

        // Act
        var result = await _useCase.ExecuteAsync();

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("NO_DISC");
        result.Error.Value.Message.Should().Contain("No disc in drive");

        // Verify that ReadTocAsync was never called
        await _drive.DidNotReceive().ReadTocAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPropagateError_WhenReadTocFails()
    {
        // Arrange
        var expectedError = new Error("READ_ERROR", "Failed to read TOC");

        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(true);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Result<Disc>.Failure(expectedError));

        // Act
        var result = await _useCase.ExecuteAsync();

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(expectedError);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRespectCancellationToken()
    {
        // Arrange
        var cts = new CancellationTokenSource();
        cts.Cancel();

        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync<OperationCanceledException>();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await _useCase.ExecuteAsync(cts.Token)
        );
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPassCancellationToken_ToBothDriveMethods()
    {
        // Arrange
        var cts = new CancellationTokenSource();
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 }
        };
        var disc = Disc.Create(tracks).Value;

        _drive.IsDiscPresentAsync(Arg.Any<CancellationToken>()).Returns(true);
        _drive.ReadTocAsync(Arg.Any<CancellationToken>()).Returns(Result<Disc>.Success(disc));

        // Act
        await _useCase.ExecuteAsync(cts.Token);

        // Assert
        await _drive.Received(1).IsDiscPresentAsync(cts.Token);
        await _drive.Received(1).ReadTocAsync(cts.Token);
    }
}
