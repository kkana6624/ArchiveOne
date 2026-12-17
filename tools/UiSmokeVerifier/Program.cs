using ArchiveOne.Infrastructure.Metadata;
using Microsoft.Extensions.Logging.Abstractions;

if (args.Length != 2) throw new ArgumentException("Expected output directory and first track title.");
var files = Directory.GetFiles(args[0], "*", SearchOption.AllDirectories).Order().ToArray();
if (files.Length != 2 || files.Any(p => Path.GetExtension(p) != ".wav" || Path.GetFileName(p).StartsWith('.')))
    throw new InvalidDataException("Expected exactly two committed WAV files and no temporary outputs.");
var writer = new TagLibWriter(NullLogger<TagLibWriter>.Instance);
var ids = new HashSet<Guid>();
foreach (var file in files)
{
    var metadata = writer.ReadMetadata(file);
    // ReadMetadata fails with ErrorCodes.NoArchiveOneId when the UUID is missing.
    if (metadata.IsFailure || !ids.Add(metadata.Value.ArchiveOneId))
        throw new InvalidDataException("Missing, duplicate or unreadable archive UUID: " + file);
    if (Path.GetFileName(file) == "Track01.wav" && metadata.Value.Title != args[1])
        throw new InvalidDataException("UI-edited title was not embedded in the output.");
    if (metadata.Value.Artist != "Test artist" || metadata.Value.Album != "Test album")
        throw new InvalidDataException("Selected release was not preserved.");
}
Console.WriteLine("Verified two GUI-produced WAV files, edited metadata and distinct UUIDs.");
