namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// Progress reporter that invokes the callback synchronously on the reporting thread,
/// unlike <see cref="Progress{T}"/>, which posts to the captured synchronization context.
/// </summary>
internal sealed class InlineProgress<T>(Action<T> callback) : IProgress<T>
{
    public void Report(T value) => callback(value);
}
