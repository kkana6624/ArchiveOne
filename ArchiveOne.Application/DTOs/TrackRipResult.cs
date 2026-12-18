using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.DTOs;

/// <summary>
/// Where a track sits among the disc's audio tracks, which decides the AccurateRip
/// exclusions (ADR 003 section 1.2). It refers to the whole disc, not to the selection.
/// </summary>
/// <param name="IsFirstAudioTrack">Whether the track is the disc's first audio track.</param>
/// <param name="IsLastAudioTrack">Whether the track is the disc's last audio track.</param>
public readonly record struct AccurateRipTrackPosition(bool IsFirstAudioTrack, bool IsLastAudioTrack);

/// <summary>
/// The result of ripping and encoding one track.
/// </summary>
/// <param name="Checksum">The AccurateRip checksums of the ripped PCM, or null when no
/// <see cref="AccurateRipTrackPosition"/> was given.</param>
public sealed record TrackRipResult(AccurateRipTrackChecksum? Checksum);
