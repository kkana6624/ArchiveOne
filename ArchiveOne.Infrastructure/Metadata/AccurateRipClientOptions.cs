namespace ArchiveOne.Infrastructure.Metadata;

/// <summary>
/// Configuration of <see cref="AccurateRipClient"/>.
/// </summary>
public sealed record AccurateRipClientOptions
{
    /// <summary>
    /// The default server root. CUETools uses https; whipper and arver use http, and which
    /// one is required is unconfirmed (ADR 003 section 1.5).
    /// </summary>
    public static readonly Uri DefaultBaseAddress = new("https://www.accuraterip.com/");

    /// <summary>
    /// Gets a value indicating whether requests may be sent to the server. False by default:
    /// access to the database needs Illustrate's prior agreement (ADR 003 section 1.7, decision 1).
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Gets the absolute server root that <c>AccurateRipDiscId.ToDatabasePath()</c> is appended to.
    /// A missing trailing slash is added by the client.
    /// </summary>
    public Uri BaseAddress { get; init; } = DefaultBaseAddress;
}
