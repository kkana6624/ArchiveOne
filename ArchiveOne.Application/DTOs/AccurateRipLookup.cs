using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.DTOs;

/// <summary>
/// The normal (non-error) outcomes of an AccurateRip database lookup.
/// </summary>
/// <remarks>
/// Network, timeout and server errors and malformed responses are not statuses: they are
/// failures of the surrounding <c>Result</c> (ADR 003 sections 1.5 and 4.1).
/// </remarks>
public enum AccurateRipLookupStatus
{
    /// <summary>
    /// The server returned the disc's dBAR file, and it parsed successfully.
    /// </summary>
    Found = 0,

    /// <summary>
    /// The server answered HTTP 404: the disc is not in the database (ADR 003 section 1.5).
    /// </summary>
    NotInDatabase = 1,

    /// <summary>
    /// The lookup is turned off by configuration, and no request was sent (ADR 003 decision 1).
    /// </summary>
    Disabled = 2
}

/// <summary>
/// The result of a successful AccurateRip database lookup.
/// </summary>
/// <remarks>
/// <see cref="Response"/> is set exactly when <see cref="Status"/> is
/// <see cref="AccurateRipLookupStatus.Found"/>. Create instances through
/// <see cref="Found"/>, <see cref="NotInDatabase"/> and <see cref="Disabled"/>.
/// </remarks>
public sealed record AccurateRipLookup
{
    private AccurateRipLookup(AccurateRipLookupStatus status, AccurateRipResponse? response)
    {
        Status = status;
        Response = response;
    }

    /// <summary>
    /// Gets the outcome of the lookup.
    /// </summary>
    public AccurateRipLookupStatus Status { get; }

    /// <summary>
    /// Gets the parsed dBAR file, or null unless <see cref="Status"/> is
    /// <see cref="AccurateRipLookupStatus.Found"/>.
    /// </summary>
    public AccurateRipResponse? Response { get; }

    /// <summary>
    /// The disc is not in the database.
    /// </summary>
    public static AccurateRipLookup NotInDatabase { get; } = new(AccurateRipLookupStatus.NotInDatabase, null);

    /// <summary>
    /// The lookup is disabled.
    /// </summary>
    public static AccurateRipLookup Disabled { get; } = new(AccurateRipLookupStatus.Disabled, null);

    /// <summary>
    /// Creates a lookup result that carries the disc's parsed dBAR file.
    /// </summary>
    /// <param name="response">The parsed response.</param>
    /// <returns>A result with <see cref="AccurateRipLookupStatus.Found"/>.</returns>
    public static AccurateRipLookup Found(AccurateRipResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return new AccurateRipLookup(AccurateRipLookupStatus.Found, response);
    }
}
