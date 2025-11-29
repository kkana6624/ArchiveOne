namespace ArchiveOne.Domain.Common;

/// <summary>
/// Represents the result of an operation that can either succeed or fail without returning a value.
/// </summary>
public readonly record struct Result
{
    /// <summary>
    /// Gets the error if the result is a failure.
    /// </summary>
    public Error? Error { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result is successful.
    /// </summary>
    public bool IsSuccess { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result is a failure.
    /// </summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    /// <returns>A successful result.</returns>
    public static Result Success() => new()
    {
        IsSuccess = true,
        Error = null
    };

    /// <summary>
    /// Creates a failed result with the specified error.
    /// </summary>
    /// <param name="error">The error information.</param>
    /// <returns>A failed result.</returns>
    public static Result Failure(Error error) => new()
    {
        IsSuccess = false,
        Error = error
    };

    /// <summary>
    /// Implicitly converts an Error to a failed Result.
    /// </summary>
    /// <param name="error">The error.</param>
    public static implicit operator Result(Error error) => Failure(error);

    /// <summary>
    /// Matches the result and executes the appropriate action based on success or failure.
    /// </summary>
    /// <param name="onSuccess">Action to execute if successful.</param>
    /// <param name="onFailure">Action to execute if failed.</param>
    public void Match(
        Action onSuccess,
        Action<Error> onFailure)
    {
        if (IsSuccess)
            onSuccess();
        else
            onFailure(Error!.Value);
    }
}

/// <summary>
/// Represents the result of an operation that can either succeed with a value or fail with an error.
/// </summary>
/// <typeparam name="T">The type of the success value.</typeparam>
public readonly record struct Result<T>
{
    /// <summary>
    /// Gets the value if the result is successful.
    /// </summary>
    public T Value { get; init; }

    /// <summary>
    /// Gets the error if the result is a failure.
    /// </summary>
    public Error? Error { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result is successful.
    /// </summary>
    public bool IsSuccess { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result is a failure.
    /// </summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    /// Creates a successful result with the specified value.
    /// </summary>
    /// <param name="value">The success value.</param>
    /// <returns>A successful result.</returns>
    public static Result<T> Success(T value) => new()
    {
        Value = value,
        IsSuccess = true,
        Error = null
    };

    /// <summary>
    /// Creates a failed result with the specified error.
    /// </summary>
    /// <param name="error">The error information.</param>
    /// <returns>A failed result.</returns>
    public static Result<T> Failure(Error error) => new()
    {
        Value = default!,
        IsSuccess = false,
        Error = error
    };

    /// <summary>
    /// Implicitly converts a value to a successful Result.
    /// </summary>
    /// <param name="value">The value.</param>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>
    /// Implicitly converts an Error to a failed Result.
    /// </summary>
    /// <param name="error">The error.</param>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>
    /// Matches the result and executes the appropriate function based on success or failure.
    /// </summary>
    /// <typeparam name="TResult">The type of the return value.</typeparam>
    /// <param name="onSuccess">Function to execute if successful.</param>
    /// <param name="onFailure">Function to execute if failed.</param>
    /// <returns>The result of the executed function.</returns>
    public TResult Match<TResult>(
        Func<T, TResult> onSuccess,
        Func<Error, TResult> onFailure)
    {
        return IsSuccess 
            ? onSuccess(Value) 
            : onFailure(Error!.Value);
    }
}
