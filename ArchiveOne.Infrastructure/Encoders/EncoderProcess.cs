using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Failure handling shared by the one-shot and the streaming external encoder paths.
/// </summary>
internal static class EncoderProcess
{
    /// <summary>How long to wait for an encoder (or its output pipes) to finish on a failure path.</summary>
    private static readonly TimeSpan FailureWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Explains a failed write to the encoder's standard input. When the encoder has exited
    /// (or exits shortly, as it does after closing its end of the pipe), returns its exit
    /// code and the tail of its standard error; otherwise returns null.
    /// </summary>
    public static async Task<string?> DescribeEarlyExitAsync(Process process, ProcessOutputPump? outputPump)
    {
        try
        {
            if (!process.HasExited)
            {
                using var timeout = new CancellationTokenSource(FailureWait);
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    return null; // Still running: the write failed for another reason.
                }
            }

            if (outputPump != null)
            {
                try
                {
                    await outputPump.Completion.WaitAsync(FailureWait);
                }
                catch (TimeoutException)
                {
                    // Use whatever standard error has been read so far.
                }
            }

            var standardError = outputPump?.GetStandardError() ?? string.Empty;
            return $"encoder exited early (exit code {process.ExitCode}): {ProcessOutputPump.Tail(standardError)}";
        }
        catch (InvalidOperationException)
        {
            return null; // No process is associated (it was never started).
        }
    }

    /// <summary>
    /// Kills the encoder and any child processes if still running, and waits briefly for
    /// it to exit. Never throws.
    /// </summary>
    public static async Task KillAsync(Process process, ILogger logger, string encoderName)
    {
        try
        {
            if (process.HasExited)
            {
                return;
            }

            process.Kill(entireProcessTree: true);
            using var timeout = new CancellationTokenSource(FailureWait);
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception
            or NotSupportedException or OperationCanceledException)
        {
            // InvalidOperationException: never started or already gone.
            logger.LogDebug(ex, "{Encoder} encoder process could not be terminated", encoderName);
        }
    }

    /// <summary>
    /// Deletes a partially written output file. Never throws.
    /// </summary>
    public static void DeletePartialOutput(string outputPath, ILogger logger)
    {
        try
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to delete partial encoder output: {OutputPath}", outputPath);
        }
    }
}
