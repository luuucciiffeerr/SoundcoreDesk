using System.Buffers.Binary;

namespace SoundcoreDesk.Core.Protocol;

/// <summary>Builds the packet bodies for every setting this app writes.</summary>
public static class OutboundPackets
{
    public static byte[] SoundModes(SoundModes modes) => modes.ToBytes();

    public static byte[] Flag(bool value) => [(byte)(value ? 1 : 0)];

    public static byte[] AutoPowerOff(bool enabled, int index) => [(byte)(enabled ? 1 : 0), (byte)index];

    public static byte[] LimitHighVolume(bool enabled, int db) => [(byte)(enabled ? 1 : 0), (byte)db];

    public static byte[] AmbientSoundModeCycle(bool anc, bool transparency, bool normal)
    {
        var value = (anc ? 0x01 : 0) | (transparency ? 0x02 : 0) | (normal ? 0x04 : 0);
        return [(byte)value];
    }

    /// <summary>
    /// Builds the 103 byte equalizer configuration packet (command 0x0387).
    /// </summary>
    /// <param name="presetId">0xFEFE for a custom profile, otherwise a preset id.</param>
    /// <param name="bands">
    /// Ten band values in 0.1 dB. The last two are not user visible and normally stay at 0 and -120.
    /// </param>
    /// <param name="hearIdBlock">The raw 48 byte HearID block from the last state update.</param>
    public static byte[] Equalizer(ushort presetId, int[] bands, byte[] hearIdBlock)
    {
        if (bands.Length != EqualizerPresets.BandCount)
        {
            throw new ArgumentException("Expected ten equalizer bands.", nameof(bands));
        }

        var body = new List<byte>(103);

        body.Add((byte)(presetId & 0xFF));
        body.Add((byte)(presetId >> 8));

        // HearID music genre, padded to two bytes.
        body.Add(hearIdBlock.Length > 46 ? hearIdBlock[46] : (byte)0);
        body.Add(0x00);

        // Left and right channel raw adjustments.
        for (var channel = 0; channel < 2; channel++)
        {
            body.AddRange(BandsToBytes(bands));
        }

        body.AddRange([0x00, 0x00, 0x00]);

        // HearID data, preserved from the device.
        body.AddRange(hearIdBlock.AsSpan(1, 10).ToArray());   // hear id left
        body.AddRange(hearIdBlock.AsSpan(11, 10).ToArray());  // hear id right
        body.AddRange(hearIdBlock.AsSpan(21, 4).ToArray());   // timestamp
        body.Add(hearIdBlock.Length > 25 ? hearIdBlock[25] : (byte)0); // hear id type
        body.AddRange(hearIdBlock.AsSpan(26, 10).ToArray());  // custom hear id left
        body.AddRange(hearIdBlock.AsSpan(36, 10).ToArray());  // custom hear id right

        // Effective adjustments. The device applies these after its dynamic range correction.
        var corrected = ApplyDynamicRangeCorrection(bands);
        var correctedBytes = BandsToBytes(corrected);
        correctedBytes[9] = 0x00;
        body.AddRange(correctedBytes);
        body.AddRange(correctedBytes);

        body.Add(0x00);

        return body.ToArray();
    }

    public static byte[] BandsToBytes(int[] bands)
    {
        var bytes = new byte[bands.Length];
        for (var i = 0; i < bands.Length; i++)
        {
            var clamped = Math.Clamp(bands[i], -120, 134);
            bytes[i] = (byte)(clamped + 120);
        }
        return bytes;
    }

    private const double SmallerCoefficient = 0.85;
    private const double LargerCoefficient = 0.95;

    private static readonly double[,] BandCoefficients =
    {
        { 1.26, -0.71 * SmallerCoefficient, 0.177, -0.0494, 0.0345, -0.0197, 0.0075, -0.00217 },
        { -0.71 * SmallerCoefficient, 1.73 * LargerCoefficient, 0.0, 0.204, -0.068, 0.045, -0.0235, 0.0075 },
        { 0.177, -0.81 * SmallerCoefficient, 1.73 * LargerCoefficient, -0.81 * SmallerCoefficient, 0.208, -0.07, 0.045, -0.0197 },
        { -0.0494, 0.204, 0.0, 1.73 * LargerCoefficient, -0.82 * SmallerCoefficient, 0.208, -0.068, 0.0345 },
        { 0.0345, -0.068, 0.208, -0.82 * SmallerCoefficient, 1.73 * LargerCoefficient, 0.0, 0.204, -0.0494 },
        { -0.0197, 0.045, -0.07, 0.208, -0.81 * SmallerCoefficient, 1.73 * LargerCoefficient, -0.81 * SmallerCoefficient, 0.177 },
        { 0.0075, -0.0235, 0.045, -0.068, 0.204, 0.0, 1.83 * LargerCoefficient, -0.71 * SmallerCoefficient },
        { -0.00217, 0.0075, -0.0197, 0.0345, -0.0494, 0.177, -0.71 * SmallerCoefficient, 1.5 },
    };

    /// <summary>
    /// Reproduces the correction curve the Soundcore app applies to the first eight bands
    /// before handing them to the DSP.
    /// </summary>
    public static int[] ApplyDynamicRangeCorrection(int[] bands)
    {
        var adjustments = bands.Select(v => v / 10.0).ToArray();
        var lowsSubtraction = adjustments[2] * 0.81 * SmallerCoefficient;
        var highsSubtraction = adjustments[5] * 0.81 * SmallerCoefficient;

        var result = new int[bands.Length];
        for (var band = 0; band < 8; band++)
        {
            var accumulator = 0.0;
            for (var index = 0; index < 8; index++)
            {
                if ((band == 1 || band == 3) && index == 2)
                {
                    accumulator -= lowsSubtraction;
                }
                else if ((band == 4 || band == 6) && index == 5)
                {
                    accumulator -= highsSubtraction;
                }
                else
                {
                    accumulator += adjustments[index] * BandCoefficients[band, index];
                }
            }

            var value = accumulator / 10.0 * 10.0;
            result[band] = (int)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        result[8] = 0;
        result[9] = -120;
        return result;
    }
}
