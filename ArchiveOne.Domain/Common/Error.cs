namespace ArchiveOne.Domain.Common;

/// <summary>
/// Represents an error with a code and message.
/// </summary>
public readonly record struct Error(string Code, string Message);
