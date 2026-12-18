using ArchiveOne.Application.DTOs;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Client for the AccurateRip database (ADR 003 sections 1.5 to 1.7).
/// </summary>
/// <remarks>
/// Access to the database requires prior agreement with Illustrate (ADR 003 section 1.7).
/// Until it is granted, implementations are disabled by default and return
/// <see cref="AccurateRipLookupStatus.Disabled"/> without contacting the server (decision 1).
/// </remarks>
public interface IAccurateRipClient
{
    /// <summary>
    /// Fetches and parses the dBAR file of a disc.
    /// </summary>
    /// <param name="id">The disc's AccurateRip identity.</param>
    /// <param name="cancellationToken">Cancellation token. Caller cancellation is rethrown.</param>
    /// <returns>
    /// On success, <see cref="AccurateRipLookupStatus.Found"/> with the parsed response,
    /// <see cref="AccurateRipLookupStatus.NotInDatabase"/> (HTTP 404) or
    /// <see cref="AccurateRipLookupStatus.Disabled"/>. On failure,
    /// <see cref="ErrorCodes.NetworkError"/> (connection failure or timeout),
    /// <see cref="ErrorCodes.AccurateRipServiceError"/> (any other non-success status),
    /// <see cref="ErrorCodes.AccurateRipInvalidResponse"/> (malformed body) or
    /// <see cref="ErrorCodes.UnknownError"/>.
    /// </returns>
    Task<Result<AccurateRipLookup>> LookupAsync(AccurateRipDiscId id, CancellationToken cancellationToken);
}
