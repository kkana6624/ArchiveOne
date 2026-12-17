using ArchiveOne.Domain.Common;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Thrown by streaming rip APIs (<see cref="IAsyncEnumerable{T}"/>), which cannot return a
/// <see cref="Result"/>, to carry the original <see cref="Domain.Common.Error"/> to the consumer
/// so that error codes such as <see cref="ErrorCodes.ReadError"/> are not lost.
/// </summary>
public sealed class SecureRipException : IOException
{
    public SecureRipException(Error error)
        : base(error.Message)
    {
        Error = error;
    }

    public SecureRipException(Error error, Exception? innerException)
        : base(error.Message, innerException)
    {
        Error = error;
    }

    /// <summary>
    /// Gets the error that caused the streaming rip to fail.
    /// </summary>
    public Error Error { get; }
}
