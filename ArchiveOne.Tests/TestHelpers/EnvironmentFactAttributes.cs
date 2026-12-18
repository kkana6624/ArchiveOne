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

/// <summary>
/// A fact that needs real hardware (a CD drive, usually with an audio CD in it).
/// Reported as skipped unless the environment variable ARCHIVEONE_RUN_MANUAL_TESTS
/// is set to 1. To run the manual tests (PowerShell):
///   $env:ARCHIVEONE_RUN_MANUAL_TESTS = "1"
///   dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --filter "FullyQualifiedName~ArchiveOne.Tests.Manual"
/// </summary>
internal sealed class ManualFactAttribute : FactAttribute
{
    public ManualFactAttribute()
    {
        Skip ??= EnvironmentRequirements.ManualSkipReason() ?? EnvironmentRequirements.WindowsSkipReason();
    }
}

/// <summary>
/// A theory that needs real hardware; skipped like <see cref="ManualFactAttribute"/>.
/// </summary>
internal sealed class ManualTheoryAttribute : TheoryAttribute
{
    public ManualTheoryAttribute()
    {
        Skip ??= EnvironmentRequirements.ManualSkipReason() ?? EnvironmentRequirements.WindowsSkipReason();
    }
}

internal static class EnvironmentRequirements
{
    /// <summary>Set this environment variable to 1 to run the manual (real hardware) tests.</summary>
    public const string RunManualTestsVariable = "ARCHIVEONE_RUN_MANUAL_TESTS";

    /// <summary>The directory the real lame/flac binaries are copied to.</summary>
    public static string RealEncodersDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "encoders");

    public static string RealEncoderPath(string executableName) => Path.Combine(RealEncodersDirectory, executableName);

    public static string? WindowsSkipReason() =>
        OperatingSystem.IsWindows() ? null : "Requires Windows.";

    public static string? MissingFileSkipReason(string path) =>
        File.Exists(path) ? null : $"Requires {path}.";

    public static string? ManualSkipReason() =>
        Environment.GetEnvironmentVariable(RunManualTestsVariable) == "1"
            ? null
            : $"Manual test: needs a CD drive with an audio CD. Set {RunManualTestsVariable}=1 to run it.";
}
