using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a CD disc with its tracks.
/// </summary>
public readonly record struct Disc
{
    /// <summary>
    /// Gets the list of tracks on the disc.
    /// </summary>
    public IReadOnlyList<Track> Tracks { get; init; }

    /// <summary>
    /// Gets the total duration of all audio tracks.
    /// Data tracks are excluded from the total duration calculation.
    /// </summary>
    public TimeSpan TotalDuration { get; init; }

    /// <summary>
    /// Gets the barcode of the disc (optional).
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Gets the exclusive end LBA (without the 150-frame offset) of the audio part:
    /// the EndFrame of the last audio track. For a CD-Extra (Enhanced CD) this is the
    /// first session's lead-out, not the start of the data track. 0 when there are no audio tracks.
    /// </summary>
    public int AudioLeadOutFrame { get; init; }

    /// <summary>
    /// Gets a value indicating whether the disc contains at least one data track.
    /// </summary>
    public bool HasDataTracks => Tracks?.Any(t => t.IsDataTrack) ?? false;

    /// <summary>
    /// Creates a new Disc instance with validation.
    /// </summary>
    /// <param name="tracks">The collection of tracks.</param>
    /// <param name="barcode">The optional barcode.</param>
    /// <param name="audioLeadOutFrame">
    /// The exclusive end LBA of the audio part. When null, the EndFrame of the last audio track
    /// is used (0 if there are no audio tracks). When given and the disc has audio tracks,
    /// it must be greater than the StartFrame of the last audio track.
    /// </param>
    /// <returns>A Result containing the Disc or an error.</returns>
    public static Result<Disc> Create(IEnumerable<Track> tracks, string? barcode = null, int? audioLeadOutFrame = null)
    {
        if (tracks is null)
        {
            return Result<Disc>.Failure(
                new Error("INVALID_DISC", "Tracks collection cannot be null")
            );
        }

        var trackList = tracks.ToList();

        if (trackList.Count == 0)
        {
            return Result<Disc>.Failure(
                new Error("INVALID_DISC", "Disc must contain at least one track")
            );
        }

        // Calculate total duration from audio tracks only
        var totalDuration = TimeSpan.Zero;
        foreach (var track in trackList.Where(t => t.IsAudioTrack))
        {
            totalDuration += track.Duration;
        }

        int resolvedAudioLeadOut = audioLeadOutFrame ?? 0;
        int lastAudioIndex = trackList.FindLastIndex(t => t.IsAudioTrack);
        if (lastAudioIndex >= 0)
        {
            var lastAudio = trackList[lastAudioIndex];
            if (audioLeadOutFrame is null)
            {
                resolvedAudioLeadOut = lastAudio.EndFrame;
            }
            else if (audioLeadOutFrame.Value <= lastAudio.StartFrame)
            {
                return Result<Disc>.Failure(
                    new Error(ErrorCodes.InvalidDisc,
                        $"Audio lead-out ({audioLeadOutFrame.Value}) must be after the start of the last audio track ({lastAudio.StartFrame})")
                );
            }
        }

        var disc = new Disc
        {
            Tracks = trackList.AsReadOnly(),
            TotalDuration = totalDuration,
            Barcode = barcode,
            AudioLeadOutFrame = resolvedAudioLeadOut
        };

        return Result<Disc>.Success(disc);
    }
}
