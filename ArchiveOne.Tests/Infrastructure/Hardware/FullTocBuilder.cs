namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// Builds the raw output of IOCTL_CDROM_READ_TOC_EX with Format = FULL_TOC and MSF addresses:
/// a 4-byte header (Length[2] big-endian, FirstCompleteSession, LastCompleteSession) followed by
/// 11-byte descriptors (SessionNumber, Control/Adr, Reserved1, Point, MsfExtra[3], Zero, Msf[3]).
/// Addresses are given as LBA and stored as MSF of (LBA + 150), like a real drive does.
/// </summary>
internal sealed class FullTocBuilder
{
    public const byte AudioControl = 0x00;
    public const byte DataControl = 0x04;

    private const int PregapFrames = 150;
    private const byte PointFirstTrack = 0xA0;
    private const byte PointLastTrack = 0xA1;
    private const byte PointLeadOut = 0xA2;

    private readonly List<byte[]> _descriptors = new();

    /// <summary>
    /// Adds a track descriptor (point = track number) starting at the given LBA.
    /// </summary>
    public FullTocBuilder AddTrackPoint(int session, int track, int lba, byte control = AudioControl) =>
        AddDescriptor(session, (byte)track, control, LbaToMsf(lba));

    /// <summary>
    /// Adds the A0 descriptor (first track number of the session in PMIN).
    /// </summary>
    public FullTocBuilder AddFirstTrackPoint(int session, int firstTrack, byte control = AudioControl) =>
        AddDescriptor(session, PointFirstTrack, control, new byte[] { (byte)firstTrack, 0, 0 });

    /// <summary>
    /// Adds the A1 descriptor (last track number of the session in PMIN).
    /// </summary>
    public FullTocBuilder AddLastTrackPoint(int session, int lastTrack, byte control = AudioControl) =>
        AddDescriptor(session, PointLastTrack, control, new byte[] { (byte)lastTrack, 0, 0 });

    /// <summary>
    /// Adds the A2 descriptor (lead-out start of the session).
    /// </summary>
    public FullTocBuilder AddSessionLeadOut(int session, int lba, int adr = 1) =>
        AddDescriptor(session, PointLeadOut, AudioControl, LbaToMsf(lba), adr);

    /// <summary>
    /// Adds a descriptor with an arbitrary point and raw MSF bytes.
    /// </summary>
    public FullTocBuilder AddDescriptor(int session, byte point, byte control, byte[] msf, int adr = 1)
    {
        _descriptors.Add(new byte[]
        {
            (byte)session,
            (byte)((adr << 4) | (control & 0x0F)),
            0,
            point,
            0, 0, 0,
            0,
            msf[0], msf[1], msf[2]
        });
        return this;
    }

    /// <summary>
    /// Builds the raw response bytes.
    /// </summary>
    public byte[] Build()
    {
        var sessions = _descriptors.Select(d => d[0]).DefaultIfEmpty((byte)1).ToList();
        int length = 2 + (_descriptors.Count * 11);

        var bytes = new List<byte>
        {
            (byte)(length >> 8),
            (byte)(length & 0xFF),
            sessions.Min(),
            sessions.Max()
        };
        foreach (var descriptor in _descriptors)
        {
            bytes.AddRange(descriptor);
        }

        return bytes.ToArray();
    }

    private static byte[] LbaToMsf(int lba)
    {
        int frames = lba + PregapFrames;
        return new byte[]
        {
            (byte)(frames / (60 * 75)),
            (byte)((frames / 75) % 60),
            (byte)(frames % 75)
        };
    }
}
