namespace ArchiveOne.Tests.TestHelpers;

/// <summary>
/// A fact that is reported as skipped (instead of silently passing) when not
/// running on Windows.
/// </summary>
internal sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        Skip ??= EnvironmentRequirements.WindowsSkipReason();
    }
}

/// <summary>
/// A theory that is reported as skipped when not running on Windows.
/// </summary>
internal sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        Skip ??= EnvironmentRequirements.WindowsSkipReason();
    }
}

/// <summary>
/// A fact that needs a real encoder binary from the test output "encoders"
/// directory; reported as skipped when not on Windows or the binary is absent.
/// </summary>
internal sealed class RealEncoderFactAttribute : FactAttribute
{
    public RealEncoderFactAttribute(string executableName)
    {
        Skip ??= EnvironmentRequirements.WindowsSkipReason()
            ?? EnvironmentRequirements.MissingFileSkipReason(EnvironmentRequirements.RealEncoderPath(executableName));
    }
}

internal static class EnvironmentRequirements
{
    /// <summary>The directory the real lame/flac binaries are copied to.</summary>
    public static string RealEncodersDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "encoders");

    public static string RealEncoderPath(string executableName) => Path.Combine(RealEncodersDirectory, executableName);

    public static string? WindowsSkipReason() =>
        OperatingSystem.IsWindows() ? null : "Requires Windows.";

    public static string? MissingFileSkipReason(string path) =>
        File.Exists(path) ? null : $"Requires {path}.";
}
