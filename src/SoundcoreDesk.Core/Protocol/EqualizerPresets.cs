namespace SoundcoreDesk.Core.Protocol;

/// <summary>A built-in Soundcore equalizer preset. Values are in 0.1 dB (60 == +6.0 dB).</summary>
public sealed record EqualizerPreset(string Name, ushort Id, int[] Values)
{
    public override string ToString() => Name;
}

public static class EqualizerPresets
{
    public const ushort CustomPresetId = 0xFEFE;
    public const int BandCount = 10;
    public const int VisibleBandCount = 8;

    /// <summary>Centre frequencies of the eight bands exposed by the Soundcore app.</summary>
    public static readonly int[] BandFrequencies = [100, 200, 400, 800, 1600, 3200, 6400, 12800];

    /// <summary>Bands 9 and 10 are not exposed in the UI and are always left at their defaults.</summary>
    public static readonly int[] InvisibleBandValues = [0, -120];

    public static readonly IReadOnlyList<EqualizerPreset> All =
    [
        new("Soundcore Signature", 0,  [0, 0, 0, 0, 0, 0, 0, 0, 0, -120]),
        new("Acoustic",            1,  [40, 10, 20, 20, 40, 40, 40, 20, 0, -120]),
        new("Bass Booster",        2,  [40, 30, 10, 0, 0, 0, 0, 0, 0, -120]),
        new("Bass Reducer",        3,  [-40, -30, -10, 0, 0, 0, 0, 0, 0, -120]),
        new("Classical",           4,  [30, 30, -20, -20, 0, 20, 30, 40, 0, -120]),
        new("Podcast",             5,  [-30, 20, 40, 40, 30, 20, 0, -20, 0, -120]),
        new("Dance",               6,  [20, -30, -10, 10, 20, 20, 10, -30, 0, -120]),
        new("Deep",                7,  [20, 10, 30, 30, 20, -20, -40, -50, 0, -120]),
        new("Electronic",          8,  [30, 20, -20, 20, 10, 20, 30, 30, 0, -120]),
        new("Flat",                9,  [-20, -20, -10, 0, 0, 0, -20, -20, 0, -120]),
        new("Hip-Hop",             10, [20, 30, -10, -10, 20, -10, 20, 30, 0, -120]),
        new("Jazz",                11, [20, 20, -20, -20, 0, 20, 30, 40, 0, -120]),
        new("Latin",               12, [0, 0, -20, -20, -20, 0, 30, 50, 0, -120]),
        new("Lounge",              13, [-10, 20, 40, 30, 0, -20, 20, 10, 0, -120]),
        new("Piano",               14, [0, 30, 30, 20, 40, 50, 30, 40, 0, -120]),
        new("Pop",                 15, [-10, 10, 30, 30, 10, -10, -20, -30, 0, -120]),
        new("R&B",                 16, [60, 20, -20, -20, 20, 30, 30, 40, 0, -120]),
        new("Rock",                17, [30, 20, -10, -10, 10, 30, 40, 50, 0, -120]),
        new("Small Speakers",      18, [40, 30, 10, 0, -20, -30, -40, -40, 0, -120]),
        new("Spoken Word",         19, [-30, -20, 10, 20, 20, 10, 0, -30, 0, -120]),
        new("Treble Booster",      20, [-20, -20, -20, -10, 10, 20, 20, 40, 0, -120]),
        new("Treble Reducer",      21, [0, 0, 0, -20, -30, -40, -40, -60, 0, -120]),
    ];

    public static EqualizerPreset? FindById(ushort id) => All.FirstOrDefault(p => p.Id == id);
}
