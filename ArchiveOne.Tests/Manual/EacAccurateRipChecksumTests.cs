using System.Globalization;
using System.Text.Json;
using Xunit.Abstractions;
using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Manual;

/// <summary>
/// Manual test: computes the AccurateRip checksum of WAV files ripped by EAC and compares it
/// with the AccurateRip values from the EAC log. Usage: docs/MANUAL_ACCURATERIP_TEST.md.
/// REQUIRES: EAC-ripped WAV files listed in the JSON file named by
/// <see cref="CasesVariable"/>. No audio is stored in the repository.
/// </summary>
/// <remarks>
/// EAC applies the drive read offset before it writes the WAV and computes the AccurateRip
/// value, so the checksum of the file must equal the logged value without any offset here.
/// </remarks>
public sealed class EacAccurateRipChecksumTests
{
    /// <summary>The environment variable holding the path of the JSON cases file.</summary>
    public const string CasesVariable = "ARCHIVEONE_EAC_AR_CASES";

    /// <summary>Bytes fed to the checksum per call: 16 sectors.</summary>
    private const int ChunkBytes = 16 * CdAudio.BytesPerRawSector;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly ITestOutputHelper _output;

    public EacAccurateRipChecksumTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [ManualFact]
    public void AccurateRipChecksum_ShouldMatchEacLog_ForEveryListedTrack()
    {
        var cases = LoadCases();
        var failures = new List<string>();

        foreach (var testCase in cases)
        {
            var actual = Compute(testCase.WavPath, testCase.IsFirstAudioTrack, testCase.IsLastAudioTrack);
            _output.WriteLine(
                $"{testCase.WavPath} (first={testCase.IsFirstAudioTrack}, last={testCase.IsLastAudioTrack}): " +
                $"v1 {actual.V1:X8}, v2 {actual.V2:X8}");

            Check("v1", testCase.ExpectedV1, actual.V1, testCase, failures);
            Check("v2", testCase.ExpectedV2, actual.V2, testCase, failures);
        }

        failures.Should().BeEmpty("every computed AccurateRip value should equal the EAC log value");
    }

    private void Check(string version, uint? expected, uint actual, EacCase testCase, List<string> failures)
    {
        if (expected is null)
        {
            return;
        }

        string verdict = expected == actual ? "match" : "MISMATCH";
        _output.WriteLine($"  {version}: expected {expected:X8}, computed {actual:X8} -> {verdict}");

        if (expected != actual)
        {
            failures.Add($"{testCase.WavPath}: {version} expected {expected:X8} but computed {actual:X8}");
        }
    }

    private static AccurateRipTrackChecksum Compute(string wavPath, bool isFirst, bool isLast)
    {
        using var stream = File.OpenRead(wavPath);
        var data = WavPcmReader.Locate(stream);

        var checksumResult = AccurateRipChecksum.Create(data.SampleCount, isFirst, isLast);
        checksumResult.IsSuccess.Should().BeTrue(checksumResult.IsFailure ? checksumResult.Error!.Value.Message : null);
        var checksum = checksumResult.Value;

        stream.Position = data.Offset;
        var buffer = new byte[ChunkBytes];
        long remaining = data.Length;
        while (remaining > 0)
        {
            int count = (int)Math.Min(buffer.Length, remaining);
            stream.ReadExactly(buffer, 0, count);
            var append = checksum.Append(buffer.AsSpan(0, count));
            append.IsSuccess.Should().BeTrue(append.IsFailure ? append.Error!.Value.Message : null);
            remaining -= count;
        }

        var result = checksum.GetResult();
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error!.Value.Message : null);
        return result.Value;
    }

    private static List<EacCase> LoadCases()
    {
        string? casesPath = Environment.GetEnvironmentVariable(CasesVariable);
        if (string.IsNullOrWhiteSpace(casesPath))
        {
            throw new InvalidOperationException(
                $"Set {CasesVariable} to the path of a JSON file listing EAC-ripped WAV files and their " +
                "AccurateRip values. See docs/MANUAL_ACCURATERIP_TEST.md.");
        }

        if (!File.Exists(casesPath))
        {
            throw new InvalidOperationException($"{CasesVariable} points to '{casesPath}', which does not exist.");
        }

        var entries = JsonSerializer.Deserialize<List<EacCaseJson>>(File.ReadAllText(casesPath), JsonOptions);
        if (entries is null || entries.Count == 0)
        {
            throw new InvalidOperationException($"'{casesPath}' must contain a non-empty JSON array of cases.");
        }

        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(casesPath))!;
        var cases = new List<EacCase>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            cases.Add(ToCase(entries[i], i, baseDirectory, casesPath));
        }

        return cases;
    }

    private static EacCase ToCase(EacCaseJson entry, int index, string baseDirectory, string casesPath)
    {
        string where = $"'{casesPath}' entry {index}";

        if (string.IsNullOrWhiteSpace(entry.Wav))
        {
            throw new InvalidOperationException($"{where}: \"wav\" is required.");
        }

        if (entry.IsFirstAudioTrack is null || entry.IsLastAudioTrack is null)
        {
            throw new InvalidOperationException(
                $"{where}: \"isFirstAudioTrack\" and \"isLastAudioTrack\" are required (true or false).");
        }

        uint? v1 = ParseHex(entry.V1, "v1", where);
        uint? v2 = ParseHex(entry.V2, "v2", where);
        if (v1 is null && v2 is null)
        {
            throw new InvalidOperationException($"{where}: give at least one of \"v1\" or \"v2\".");
        }

        string wavPath = Path.GetFullPath(entry.Wav, baseDirectory);
        if (!File.Exists(wavPath))
        {
            throw new InvalidOperationException($"{where}: WAV file '{wavPath}' does not exist.");
        }

        return new EacCase(wavPath, entry.IsFirstAudioTrack.Value, entry.IsLastAudioTrack.Value, v1, v2);
    }

    /// <summary>
    /// Parses an 8-digit hex value as EAC prints it; surrounding brackets ("[FB4541D5]") are
    /// accepted so the value can be pasted straight from the log.
    /// </summary>
    private static uint? ParseHex(string? text, string name, string where)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string trimmed = text.Trim().TrimStart('[').TrimEnd(']').Trim();
        if (trimmed.Length != 8
            || !uint.TryParse(trimmed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            throw new InvalidOperationException($"{where}: \"{name}\" must be 8 hex digits, but was \"{text}\".");
        }

        return value;
    }

    private sealed record EacCaseJson(string? Wav, bool? IsFirstAudioTrack, bool? IsLastAudioTrack, string? V1, string? V2);

    private sealed record EacCase(string WavPath, bool IsFirstAudioTrack, bool IsLastAudioTrack, uint? ExpectedV1, uint? ExpectedV2);
}
