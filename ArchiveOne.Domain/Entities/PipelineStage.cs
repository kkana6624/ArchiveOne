namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents the current stage of the ripping pipeline.
/// </summary>
public enum PipelineStage
{
    /// <summary>
    /// Pipeline has not started yet.
    /// </summary>
    NotStarted = 0,

    /// <summary>
    /// Reading audio data from CD drive.
    /// </summary>
    Ripping = 1,

    /// <summary>
    /// Encoding audio data to file(s).
    /// </summary>
    Encoding = 2,

    /// <summary>
    /// All operations completed successfully.
    /// </summary>
    Completed = 3,

    /// <summary>
    /// Operation failed with an error.
    /// </summary>
    Failed = 4,

    /// <summary>
    /// Operation was cancelled by user.
    /// </summary>
    Cancelled = 5
}
