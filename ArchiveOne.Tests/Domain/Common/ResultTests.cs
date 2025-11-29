using FluentAssertions;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Domain.Common;

public sealed class ResultTests
{
    // Non-generic Result tests
    [Fact]
    public void NonGeneric_Success_ShouldCreateSuccessfulResult()
    {
        // Act
        var result = Result.Success();

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        result.Error.Should().BeNull();
    }

    [Fact]
    public void NonGeneric_Failure_ShouldCreateFailedResult()
    {
        // Arrange
        var error = new Error("TEST_ERROR", "Test error message");

        // Act
        var result = Result.Failure(error);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().NotBeNull();
        result.Error!.Value.Code.Should().Be("TEST_ERROR");
        result.Error.Value.Message.Should().Be("Test error message");
    }

    [Fact]
    public void NonGeneric_Match_ShouldCallOnSuccess_WhenResultIsSuccessful()
    {
        // Arrange
        var result = Result.Success();
        bool successCalled = false;
        bool failureCalled = false;

        // Act
        result.Match(
            onSuccess: () => successCalled = true,
            onFailure: _ => failureCalled = true
        );

        // Assert
        successCalled.Should().BeTrue();
        failureCalled.Should().BeFalse();
    }

    [Fact]
    public void NonGeneric_Match_ShouldCallOnFailure_WhenResultIsFailed()
    {
        // Arrange
        var error = new Error("TEST_ERROR", "Test error");
        var result = Result.Failure(error);
        bool successCalled = false;
        bool failureCalled = false;
        Error? receivedError = null;

        // Act
        result.Match(
            onSuccess: () => successCalled = true,
            onFailure: e =>
            {
                failureCalled = true;
                receivedError = e;
            }
        );

        // Assert
        successCalled.Should().BeFalse();
        failureCalled.Should().BeTrue();
        receivedError.Should().NotBeNull();
        receivedError!.Value.Code.Should().Be("TEST_ERROR");
    }

    // Generic Result<T> tests
    [Fact]
    public void Success_ShouldCreateSuccessResult()
    {
        // Arrange
        const int expectedValue = 42;

        // Act
        var result = Result<int>.Success(expectedValue);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        result.Value.Should().Be(expectedValue);
        result.Error.Should().BeNull();
    }

    [Fact]
    public void Failure_ShouldCreateFailureResult()
    {
        // Arrange
        var error = new Error("TEST_ERROR", "Test error message");

        // Act
        var result = Result<int>.Failure(error);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(error);
        result.Value.Should().Be(default);
    }

    [Fact]
    public void Match_ShouldExecuteOnSuccess_WhenResultIsSuccess()
    {
        // Arrange
        var result = Result<int>.Success(10);

        // Act
        var output = result.Match(
            onSuccess: value => $"Success: {value}",
            onFailure: error => $"Failure: {error.Message}"
        );

        // Assert
        output.Should().Be("Success: 10");
    }

    [Fact]
    public void Match_ShouldExecuteOnFailure_WhenResultIsFailure()
    {
        // Arrange
        var error = new Error("ERROR", "Something went wrong");
        var result = Result<int>.Failure(error);

        // Act
        var output = result.Match(
            onSuccess: value => $"Success: {value}",
            onFailure: error => $"Failure: {error.Message}"
        );

        // Assert
        output.Should().Be("Failure: Something went wrong");
    }

    [Fact]
    public void Error_ShouldContainCodeAndMessage()
    {
        // Arrange & Act
        var error = new Error("NOT_FOUND", "Resource not found");

        // Assert
        error.Code.Should().Be("NOT_FOUND");
        error.Message.Should().Be("Resource not found");
    }
}
