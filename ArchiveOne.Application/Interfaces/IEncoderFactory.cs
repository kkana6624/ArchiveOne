using ArchiveOne.Application.DTOs;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Factory for creating encoder instances.
/// </summary>
public interface IEncoderFactory
{
    /// <summary>
    /// Creates an encoder instance based on the provided settings.
    /// </summary>
    /// <param name="settings">The encoder settings.</param>
    /// <returns>An instance of IEncoder.</returns>
    IEncoder Create(EncoderSettings settings);
}
