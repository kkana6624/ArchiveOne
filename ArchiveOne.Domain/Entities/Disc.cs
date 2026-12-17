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
    /// first session's lead-out, not the start of the data track.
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
    /// is used. When given, it must be greater than the StartFrame of the last audio track.
    /// </param>
    /// <returns>A Result containing the Disc or an error.</returns>
    public static Result<Disc> Create(IEnumerable<Track> tracks, string? barcode = null, int? audioLeadOutFrame = null)
    {
        if (tracks is null)
        {
            return Result<Disc>.Failure(
                new Error(ErrorCodes.InvalidDisc, "Tracks collection cannot be null")
            );
        }

        var trackList = tracks.ToList();

        if (trackList.Count == 0)
        {
            return Result<Disc>.Failure(
                new Error(ErrorCodes.InvalidDisc, "Disc must contain at least one track")
            );
        }

        // A disc without audio cannot be ripped and has no MusicBrainz Disc ID
        if (!trackList.Any(t => t.IsAudioTrack))
        {
            return Result<Disc>.Failure(
                new Error(ErrorCodes.NoAudioTracks, "Disc must contain at least one audio track")
            );
        }

        // Calculate total duration from audio tracks only
        var totalDuration = TimeSpan.Zero;
        foreach (var track in trackList.Where(t => t.IsAudioTrack))
        {
            totalDuration += track.Duration;
        }

        var lastAudio = trackList.Last(t => t.IsAudioTrack);
        int resolvedAudioLeadOut = audioLeadOutFrame ?? lastAudio.EndFrame;
        if (audioLeadOutFrame is not null && audioLeadOutFrame.Value <= lastAudio.StartFrame)
        {
            return Result<Disc>.Failure(
                new Error(ErrorCodes.InvalidDisc,
                    $"Audio lead-out ({audioLeadOutFrame.Value}) must be after the start of the last audio track ({lastAudio.StartFrame})")
            );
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
