using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Encoders;

/// <summary>
/// Continuously drains the redirected standard output and standard error of an external process.
/// </summary>
/// <remarks>
/// A redirected pipe that nobody reads fills up (a few KB) and blocks the child process on its next
/// write. The child then stops reading stdin, and our stdin writes block as well (deadlock).
/// Start the pump right after <see cref="Process.Start()"/> and keep it running until the process exits.
/// Standard output is discarded. Standard error is kept (only the last <c>maxBufferedChars</c>
/// characters) for error messages, and can be observed line by line; both '\r' and '\n' end a line
/// so that progress lines of flac/lame (which use '\r') are delivered as they arrive.
/// </remarks>
internal sealed class ProcessOutputPump
{
    /// <summary>Default number of standard error characters kept in memory.</summary>
    public const int DefaultMaxBufferedChars = 64 * 1024;

    /// <summary>Number of trailing standard error characters included in error messages.</summary>
    public const int ErrorMessageTailChars = 4 * 1024;

    private readonly object _gate = new();
    private readonly StringBuilder _standardError = new();
    private readonly int _maxBufferedChars;
    private readonly Action<string>? _onStandardErrorLine;
    private readonly ILogger? _logger;
    private bool _truncated;

    private ProcessOutputPump(Action<string>? onStandardErrorLine, int maxBufferedChars, ILogger? logger)
    {
        _onStandardErrorLine = onStandardErrorLine;
        _maxBufferedChars = maxBufferedChars;
        _logger = logger;
        Completion = Task.CompletedTask;
    }

    /// <summary>
    /// Completes when both standard output and standard error reached end of stream.
    /// Never faults: read errors end the pump and are logged.
    /// </summary>
    public Task Completion { get; private set; }

    /// <summary>
    /// Starts draining the redirected streams of an already started process.
    /// </summary>
    /// <param name="process">The started process.</param>
    /// <param name="onStandardErrorLine">Optional callback for each non-empty standard error line.</param>
    /// <param name="maxBufferedChars">Maximum number of standard error characters kept (the tail is kept).</param>
    /// <param name="logger">Optional logger for pump errors.</param>
    public static ProcessOutputPump Start(
        Process process,
        Action<string>? onStandardErrorLine = null,
        int maxBufferedChars = DefaultMaxBufferedChars,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(process);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBufferedChars);

        var pump = new ProcessOutputPump(onStandardErrorLine, maxBufferedChars, logger);

        var stdoutTask = process.StartInfo.RedirectStandardOutput
            ? Task.Run(() => pump.DrainStandardOutputAsync(process.StandardOutput.BaseStream))
            : Task.CompletedTask;
        var stderrTask = process.StartInfo.RedirectStandardError
            ? Task.Run(() => pump.ReadStandardErrorAsync(process.StandardError))
            : Task.CompletedTask;

        pump.Completion = Task.WhenAll(stdoutTask, stderrTask);
        return pump;
    }

    /// <summary>
    /// Waits until both streams have been read to the end.
    /// </summary>
    public Task WaitAsync(CancellationToken cancellationToken = default) =>
        Completion.WaitAsync(cancellationToken);

    /// <summary>
    /// Gets the buffered standard error output (the last characters when it exceeded the buffer).
    /// </summary>
    public string GetStandardError()
    {
        lock (_gate)
        {
            return _truncated
                ? "..." + _standardError.ToString()
                : _standardError.ToString();
        }
    }

    /// <summary>
    /// Returns at most the last <paramref name="maxChars"/> characters of <paramref name="text"/>.
    /// </summary>
    public static string Tail(string text, int maxChars = ErrorMessageTailChars)
    {
        text = text.Trim();
        return text.Length <= maxChars ? text : "..." + text[^maxChars..];
    }

    private async Task DrainStandardOutputAsync(Stream stdout)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (await stdout.ReadAsync(buffer).ConfigureAwait(false) > 0)
            {
                // Discard: encoders write their output to a file.
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _logger?.LogDebug(ex, "Standard output pump stopped");
        }
    }

    private async Task ReadStandardErrorAsync(StreamReader stderr)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        try
        {
            int read;
            while ((read = await stderr.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                Append(buffer.AsSpan(0, read));

                for (int i = 0; i < read; i++)
                {
                    var ch = buffer[i];
                    if (ch == '\r' || ch == '\n')
                    {
                        EmitLine(line);
                    }
                    else
                    {
                        line.Append(ch);
                    }
                }
            }

            EmitLine(line);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _logger?.LogDebug(ex, "Standard error pump stopped");
        }
    }

    private void Append(ReadOnlySpan<char> chars)
    {
        lock (_gate)
        {
            _standardError.Append(chars);
            int excess = _standardError.Length - _maxBufferedChars;
            if (excess > 0)
            {
                _standardError.Remove(0, excess);
                _truncated = true;
            }
        }
    }

    private void EmitLine(StringBuilder line)
    {
        if (line.Length == 0)
        {
            return;
        }

        var text = line.ToString();
        line.Clear();

        if (_onStandardErrorLine is null)
        {
            return;
        }

        try
        {
            _onStandardErrorLine(text);
        }
        catch (Exception ex)
        {
            // A faulty observer must not stop draining (that would bring the deadlock back).
            _logger?.LogWarning(ex, "Standard error line handler failed");
        }
    }
}
