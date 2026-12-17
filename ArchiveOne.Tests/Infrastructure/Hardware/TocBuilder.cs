using ArchiveOne.Infrastructure.Hardware.Native;

namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// Builds raw <see cref="CDROM_TOC"/> structures (as returned by IOCTL_CDROM_READ_TOC) for tests.
/// Entries are emitted in the order they are added, so malformed TOCs can be built on purpose.
/// Addresses are given as LBA and stored as MSF of (LBA + 150), like a real drive does.
/// </summary>
internal sealed class TocBuilder
{
    public const byte AudioControl = 0x10;
    public const byte DataControl = 0x14;
    public const byte LeadOutTrackNumber = 0xAA;

    private const int MaxEntries = 100;
    private const int PregapFrames = 150;

    private readonly List<TRACK_DATA> _entries = new();
    private byte? _firstTrack;
    private byte? _lastTrack;

    /// <summary>
    /// Adds a track entry.
    /// </summary>
    public TocBuilder AddTrack(int number, int lba, bool isAudio = true) =>
        AddEntry(number, lba, isAudio ? AudioControl : DataControl);

    /// <summary>
    /// Adds a data track entry.
    /// </summary>
    public TocBuilder AddDataTrack(int number, int lba) =>
        AddEntry(number, lba, DataControl);

    /// <summary>
    /// Adds the lead-out (0xAA) entry.
    /// </summary>
    public TocBuilder AddLeadOut(int lba) =>
        AddEntry(LeadOutTrackNumber, lba, AudioControl);

    /// <summary>
    /// Adds an arbitrary entry with the given track number and control byte.
    /// </summary>
    public TocBuilder AddEntry(int trackNumber, int lba, byte control)
    {
        _entries.Add(new TRACK_DATA
        {
            Control = control,
            TrackNumber = (byte)trackNumber,
            Address = LbaToMsfAddress(lba)
        });
        return this;
    }

    /// <summary>
    /// Overrides the FirstTrack header field (by default the lowest added track number).
    /// </summary>
    public TocBuilder WithFirstTrack(int firstTrack)
    {
        _firstTrack = (byte)firstTrack;
        return this;
    }

    /// <summary>
    /// Overrides the LastTrack header field (by default the highest added track number).
    /// </summary>
    public TocBuilder WithLastTrack(int lastTrack)
    {
        _lastTrack = (byte)lastTrack;
        return this;
    }

    /// <summary>
    /// Builds the TOC. Unused entries are zero-filled, as a drive would leave them.
    /// </summary>
    public CDROM_TOC Build()
    {
        if (_entries.Count > MaxEntries)
            throw new InvalidOperationException($"A TOC can hold at most {MaxEntries} entries.");

        var trackNumbers = _entries
            .Select(e => e.TrackNumber)
            .Where(n => n != LeadOutTrackNumber)
            .ToList();

        var trackData = new TRACK_DATA[MaxEntries];
        for (int i = 0; i < MaxEntries; i++)
        {
            trackData[i] = i < _entries.Count
                ? _entries[i]
                : new TRACK_DATA { Address = new byte[4] };
        }

        // Length counts the bytes after the Length field: FirstTrack, LastTrack and 8 bytes per entry.
        int length = 2 + (_entries.Count * 8);

        return new CDROM_TOC
        {
            Length = new[] { (byte)(length >> 8), (byte)(length & 0xFF) },
            FirstTrack = _firstTrack ?? (trackNumbers.Count > 0 ? trackNumbers.Min() : (byte)0),
            LastTrack = _lastTrack ?? (trackNumbers.Count > 0 ? trackNumbers.Max() : (byte)0),
            TrackData = trackData
        };
    }

    /// <summary>
    /// Converts an LBA to a TRACK_DATA address (reserved byte followed by M, S, F of LBA + 150).
    /// </summary>
    public static byte[] LbaToMsfAddress(int lba)
    {
        int frames = lba + PregapFrames;
        return new byte[]
        {
            0,
            (byte)(frames / (60 * 75)),
            (byte)((frames / 75) % 60),
            (byte)(frames % 75)
        };
    }
}
