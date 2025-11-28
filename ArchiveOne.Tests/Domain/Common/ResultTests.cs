using FluentAssertions;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Domain.Common;

public sealed class ResultTests
{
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
