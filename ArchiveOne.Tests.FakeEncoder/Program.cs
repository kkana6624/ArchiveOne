// Fake external encoder (stand-in for lame.exe / flac.exe) used by ArchiveOne.Tests.
//
// The output path is taken from the command line the same way the real encoders get it:
// the argument after "-o" (flac) or else the last argument (lame).
// Behavior is read from a sidecar file "<output>.fake" (key=value per line) so that tests
// running in parallel do not share any global state:
//   stderrBytes=<n>      bytes written to standard error (in lines)          default 0
//   stdoutBytes=<n>      bytes written to standard output (in lines)         default 0
//   outputTiming=before  write stdout/stderr before reading stdin (default)
//   outputTiming=during  write stdout/stderr while stdin is being read
//   message=<text>       line written to standard error after stdin reached EOF
//   stderrText=<text>    written verbatim to standard error first, after unescaping
//                        "\r" and "\n" (so progress-style output can be produced)
//   exitCode=<n>         process exit code                                   default 0
//   createOutput=<bool>  write the output file                               default true
//   recordArgs=<bool>    write the raw command line to "<output>.args"       default false
//   recordPid=<bool>     write the process id to "<output>.pid" at startup   default false
//   exitBeforeInput=<bool> write message to stderr and exit with exitCode     default false
//                        without reading stdin (an encoder that gives up early)
//   closeStdin=<bool>    close the stdin handle without reading it, then hang default false
//                        (writes "<output>.closed" once the handle is closed)
//   hangAfterInput=<bool> after stdin reached EOF and the output was written,  default false
//                        never exit (an encoder that has to be killed)
// Unless exitBeforeInput or closeStdin is set, standard input is read to EOF. The output file contains "stdinBytes=<n>".

using System.Runtime.InteropServices;
using System.Text;

var outputPath = GetOutputPath(args);
if (outputPath is null)
{
    Console.Error.WriteLine("fake encoder: no output path");
    return 64;
}

var settings = ReadSettings(outputPath + ".fake");
var stderrBytes = GetLong(settings, "stderrBytes", 0);
var stdoutBytes = GetLong(settings, "stdoutBytes", 0);
var writeDuring = settings.TryGetValue("outputTiming", out var timing)
    && timing.Equals("during", StringComparison.OrdinalIgnoreCase);
var exitCode = (int)GetLong(settings, "exitCode", 0);
var createOutput = !settings.TryGetValue("createOutput", out var create) || bool.Parse(create);
settings.TryGetValue("message", out var message);

if (settings.TryGetValue("recordArgs", out var recordArgs) && bool.Parse(recordArgs))
{
    // The raw command line, quoting included (Environment.CommandLine is rebuilt from args).
    File.WriteAllText(outputPath + ".args", RawCommandLine.Get());
}

if (GetBool(settings, "recordPid"))
{
    File.WriteAllText(outputPath + ".pid", Environment.ProcessId.ToString());
}

if (GetBool(settings, "exitBeforeInput"))
{
    if (!string.IsNullOrEmpty(message))
    {
        Console.Error.WriteLine(message);
    }
    return exitCode;
}

if (GetBool(settings, "closeStdin"))
{
    // Writes to the parent's end of the pipe now fail, while this process keeps running.
    NativeMethods.CloseStandardInput();
    File.WriteAllText(outputPath + ".closed", string.Empty);
    Thread.Sleep(Timeout.Infinite);
}

using var stdin = Console.OpenStandardInput();
using var stdout = Console.OpenStandardOutput();
using var stderr = Console.OpenStandardError();

if (settings.TryGetValue("stderrText", out var stderrText))
{
    var bytes = Encoding.UTF8.GetBytes(stderrText.Replace("\\r", "\r").Replace("\\n", "\n"));
    stderr.Write(bytes, 0, bytes.Length);
    stderr.Flush();
}

Task writeOutput;
if (writeDuring)
{
    writeOutput = Task.Run(() =>
    {
        WriteLines(stderr, stderrBytes, "stderr");
        WriteLines(stdout, stdoutBytes, "stdout");
    });
}
else
{
    // Blocks here (before reading any stdin) if the parent does not drain the pipes.
    WriteLines(stderr, stderrBytes, "stderr");
    WriteLines(stdout, stdoutBytes, "stdout");
    writeOutput = Task.CompletedTask;
}

long stdinBytes = 0;
var buffer = new byte[64 * 1024];
int read;
while ((read = stdin.Read(buffer, 0, buffer.Length)) > 0)
{
    stdinBytes += read;
}

writeOutput.Wait();

if (!string.IsNullOrEmpty(message))
{
    var bytes = Encoding.UTF8.GetBytes(message + "\n");
    stderr.Write(bytes, 0, bytes.Length);
}
stderr.Flush();

if (createOutput)
{
    File.WriteAllText(outputPath, $"stdinBytes={stdinBytes}");
}

if (GetBool(settings, "hangAfterInput"))
{
    Thread.Sleep(Timeout.Infinite);
}

return exitCode;

static string? GetOutputPath(string[] args)
{
    var index = Array.IndexOf(args, "-o");
    if (index >= 0 && index + 1 < args.Length)
    {
        return args[index + 1];
    }
    return args.Length > 0 ? args[^1] : null;
}

static Dictionary<string, string> ReadSettings(string path)
{
    var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (!File.Exists(path))
    {
        return settings;
    }

    foreach (var line in File.ReadAllLines(path))
    {
        var separator = line.IndexOf('=');
        if (separator > 0)
        {
            settings[line[..separator].Trim()] = line[(separator + 1)..];
        }
    }
    return settings;
}

static long GetLong(Dictionary<string, string> settings, string key, long defaultValue) =>
    settings.TryGetValue(key, out var value) ? long.Parse(value) : defaultValue;

static bool GetBool(Dictionary<string, string> settings, string key) =>
    settings.TryGetValue(key, out var value) && bool.Parse(value);

static void WriteLines(Stream stream, long totalBytes, string label)
{
    if (totalBytes <= 0)
    {
        return;
    }

    var line = Encoding.ASCII.GetBytes($"fake {label} output 0123456789012345678901234567890123456789\n");
    long written = 0;
    while (written < totalBytes)
    {
        var count = (int)Math.Min(line.Length, totalBytes - written);
        stream.Write(line, 0, count);
        written += count;
    }
    stream.Flush();
}

static class RawCommandLine
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetCommandLineW();

    public static string Get() => Marshal.PtrToStringUni(GetCommandLineW()) ?? string.Empty;
}

static class NativeMethods
{
    private const int StdInputHandle = -10;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static void CloseStandardInput() => CloseHandle(GetStdHandle(StdInputHandle));
}
