namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents the overall progress of the ripping and encoding pipeline.
/// </summary>
public readonly record struct PipelineProgress
{
    /// <summary>
    /// Current stage of the pipeline.
    /// </summary>
    public required PipelineStage CurrentStage { get; init; }

    /// <summary>
    /// Progress of the ripping operation.
    /// </summary>
    public required RippingProgress RippingProgress { get; init; }

    /// <summary>
    /// Progress of encoding operations (one per encoder).
    /// </summary>
    public required IReadOnlyList<EncodingProgress> EncodingProgress { get; init; }

    /// <summary>
    /// Overall error message if the pipeline failed, null otherwise.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// Calculates the overall completion percentage.
    /// </summary>
    /// <remarks>
    /// Weighs ripping at 50% and encoding at 50% of total progress.
    /// If multiple encoders are active, their progress is averaged.
    /// </remarks>
    public double OverallPercentComplete
    {
        get
        {
            double rippingWeight = 0.5;
            double encodingWeight = 0.5;

            double rippingPercent = RippingProgress.PercentComplete;
            double encodingPercent = 0.0;

            if (EncodingProgress.Count > 0)
            {
                encodingPercent = EncodingProgress.Average(e => e.PercentComplete);
            }

            return (rippingPercent * rippingWeight) + (encodingPercent * encodingWeight);
        }
    }

    /// <summary>
    /// Indicates whether the pipeline has errors.
    /// </summary>
    public bool HasError => ErrorMessage is not null || 
                            EncodingProgress.Any(e => e.HasError);

    /// <summary>
    /// Indicates whether the pipeline is complete.
    /// </summary>
    public bool IsComplete => CurrentStage is PipelineStage.Completed or 
                                              PipelineStage.Failed or 
                                              PipelineStage.Cancelled;
}
