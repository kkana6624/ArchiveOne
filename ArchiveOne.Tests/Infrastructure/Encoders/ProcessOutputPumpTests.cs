using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Tests for ProcessOutputPump using cmd.exe / powershell.exe as stand-ins for external encoders.
/// These tests only run on Windows.
/// </summary>
public sealed class ProcessOutputPumpTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // 70 characters per line; 3000 lines is about 216 KB, far more than a pipe buffer.
    private const string Line = "0123456789012345678901234567890123456789012345678901234567890123456789";
    private const int LineCount = 3000;

    private static Process StartProcess(string fileName, string arguments)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.Start();
        return process;
    }

    [Fact]
    public async Task LargeStandardErrorOutput_ShouldNotBlockProcess()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        using var process = StartProcess("cmd.exe", $"/d /c \"for /L %i in (1,1,{LineCount}) do @echo {Line} 1>&2\"");
        var lines = new ConcurrentQueue<string>();

        // Act
        var pump = ProcessOutputPump.Start(process, lines.Enqueue);
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await pump.WaitAsync().WaitAsync(Timeout);

        // Assert
        process.ExitCode.Should().Be(0);
        lines.Should().HaveCount(LineCount);
        lines.Should().OnlyContain(l => l.Trim() == Line);
        var stderr = pump.GetStandardError();
        stderr.Length.Should().BeLessOrEqualTo(ProcessOutputPump.DefaultMaxBufferedChars + 3);
        stderr.TrimEnd().Should().EndWith(Line);
    }

    [Fact]
    public async Task LargeStandardOutput_ShouldNotBlockProcess()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        using var process = StartProcess("cmd.exe", $"/d /c \"for /L %i in (1,1,{LineCount}) do @echo {Line}\"");

        // Act
        var pump = ProcessOutputPump.Start(process);
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await pump.WaitAsync().WaitAsync(Timeout);

        // Assert
        process.ExitCode.Should().Be(0);
        pump.GetStandardError().Should().BeEmpty();
    }

    [Fact]
    public async Task NonZeroExit_ShouldKeepStandardErrorForErrorMessage()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange
        using var process = StartProcess("cmd.exe", "/d /c \"echo encoder exploded 1>&2 & exit /b 3\"");

        // Act
        var pump = ProcessOutputPump.Start(process);
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await pump.WaitAsync().WaitAsync(Timeout);

        // Assert
        process.ExitCode.Should().Be(3);
        pump.GetStandardError().Should().Contain("encoder exploded");
    }

    [Fact]
    public async Task StandardErrorLines_ShouldBeSplitOnCarriageReturn()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Arrange: progress-style output "10%\r20%\rdone\n"
        using var process = StartProcess("powershell.exe",
            "-NoProfile -NonInteractive -Command \"[Console]::Error.Write('10%' + [char]13 + '20%' + [char]13 + 'done' + [char]10)\"");
        var lines = new ConcurrentQueue<string>();

        // Act
        var pump = ProcessOutputPump.Start(process, lines.Enqueue);
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await pump.WaitAsync().WaitAsync(Timeout);

        // Assert
        lines.Should().Equal("10%", "20%", "done");
    }

    [Fact]
    public void Tail_ShouldKeepOnlyTheEndOfLongText()
    {
        var text = new string('a', 10_000) + "END";

        var tail = ProcessOutputPump.Tail(text, 100);

        tail.Should().StartWith("...");
        tail.Should().EndWith("END");
        tail.Length.Should().Be(103);
    }
}
