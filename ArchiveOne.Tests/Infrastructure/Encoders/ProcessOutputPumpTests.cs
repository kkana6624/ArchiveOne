using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using ArchiveOne.Infrastructure.Encoders;

namespace ArchiveOne.Tests.Infrastructure.Encoders;

/// <summary>
/// Tests for ProcessOutputPump using cmd.exe and ArchiveOne.Tests.FakeEncoder.exe as
/// stand-ins for external encoders. The process tests only run on Windows.
/// </summary>
public sealed class ProcessOutputPumpTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static readonly string FakeEncoderPath =
        Path.Combine(AppContext.BaseDirectory, "ArchiveOne.Tests.FakeEncoder.exe");

    // 70 characters per line; 3000 lines is about 216 KB, far more than a pipe buffer.
    private const string Line = "0123456789012345678901234567890123456789012345678901234567890123456789";
    private const int LineCount = 3000;

    private static Process StartProcess(string fileName, string arguments, bool redirectStandardInput = false)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = redirectStandardInput,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.Start();
        return process;
    }

    [WindowsFact]
    public async Task LargeStandardErrorOutput_ShouldNotBlockProcess()
    {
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

    [WindowsFact]
    public async Task LargeStandardOutput_ShouldNotBlockProcess()
    {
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

    [WindowsFact]
    public async Task NonZeroExit_ShouldKeepStandardErrorForErrorMessage()
    {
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

    [WindowsFact]
    public async Task StandardErrorLines_ShouldBeSplitOnCarriageReturn()
    {
        // Arrange: the fake encoder writes progress-style output "10%\r20%\rdone\n"
        using var directory = new TempDirectory();
        var outputPath = directory.Combine("progress.out");
        File.WriteAllText(outputPath + ".fake", @"stderrText=10%\r20%\rdone\n");
        using var process = StartProcess(FakeEncoderPath, $"\"{outputPath}\"", redirectStandardInput: true);
        process.StandardInput.Close();
        var lines = new ConcurrentQueue<string>();

        // Act
        var pump = ProcessOutputPump.Start(process, lines.Enqueue);
        await process.WaitForExitAsync().WaitAsync(Timeout);
        await pump.WaitAsync().WaitAsync(Timeout);

        // Assert
        process.ExitCode.Should().Be(0);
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
