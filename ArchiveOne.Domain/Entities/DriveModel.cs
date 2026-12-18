namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The model of a CD drive as reported by the device (vendor, product and firmware revision).
/// Settings that belong to the drive hardware, such as the read offset, are keyed by
/// <see cref="Key"/> rather than by the drive letter, which can change.
/// </summary>
public sealed record DriveModel
{
    private DriveModel(string vendor, string product, string? revision)
    {
        Vendor = vendor;
        Product = product;
        Revision = revision;
    }

    /// <summary>Gets the vendor ID, trimmed (may be empty).</summary>
    public string Vendor { get; }

    /// <summary>Gets the product ID, trimmed (never empty).</summary>
    public string Product { get; }

    /// <summary>Gets the firmware revision, trimmed, or <c>null</c> when the device reports none.</summary>
    public string? Revision { get; }

    /// <summary>
    /// Gets the key that identifies the model: <c>"{Vendor} {Product}"</c>, or the product alone
    /// when there is no vendor. The revision is left out so that a firmware update keeps the
    /// drive's settings.
    /// </summary>
    public string Key => Vendor.Length == 0 ? Product : $"{Vendor} {Product}";

    /// <summary>
    /// Creates a drive model from the device strings, trimming the padding of the fixed-length
    /// INQUIRY fields.
    /// </summary>
    /// <returns>The model, or <c>null</c> when the product ID is missing or blank.</returns>
    public static DriveModel? TryCreate(string? vendor, string? product, string? revision)
    {
        var trimmedProduct = product?.Trim();
        if (string.IsNullOrEmpty(trimmedProduct)) return null;
        var trimmedRevision = revision?.Trim();
        return new DriveModel(vendor?.Trim() ?? string.Empty, trimmedProduct,
            string.IsNullOrEmpty(trimmedRevision) ? null : trimmedRevision);
    }

    /// <inheritdoc/>
    public override string ToString() => Key;
}
