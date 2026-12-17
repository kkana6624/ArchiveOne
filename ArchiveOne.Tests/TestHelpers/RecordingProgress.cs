using System.Collections.Concurrent;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// Thread-safe progress reporter that records every encoding progress report.
/// </summary>
internal sealed class RecordingProgress : IProgress<EncodingProgress>
{
    public ConcurrentQueue<EncodingProgress> Reports { get; } = new();

    public void Report(EncodingProgress value) => Reports.Enqueue(value);
}
