using System.Buffers.Binary;
using System.Text;

namespace SoundcoreDesk.Core.Protocol;

/// <summary>
/// Parses the body of the A3947 state update packet (command 0x0101).
/// Field order and sizes follow the reverse engineered layout used by OpenSCQ30.
/// </summary>
public static class StateParser
{
    public const int ExpectedBodyLength = 158;

    // Offsets inside the packet body.
    private const int OffTwsStatus = 0;        // 2
    private const int OffBattery = 2;          // 4
    private const int OffFirmware = 6;         // 10
    private const int OffSerial = 16;          // 16
    private const int OffUnknownVersion = 32;  // 5
    private const int OffEqualizer = 37;       // 22
    private const int OffUnknown = 59;         // 1
    private const int OffHearId = 60;          // 48
    private const int OffUnknown2 = 108;       // 1
    private const int OffButtons = 109;        // 16 (8 buttons x 2 bytes)
    private const int OffAmbientCycle = 125;   // 1
    private const int OffSoundModes = 126;     // 7
    private const int OffUnknown3 = 133;       // 6
    private const int OffCaseBattery = 139;    // 1
    private const int OffUnknown4 = 140;       // 1
    private const int OffSoundLeak = 141;      // 1
    private const int OffUnknown5 = 142;       // 1
    private const int OffGaming = 143;         // 1
    private const int OffTouchTone = 144;      // 1
    private const int OffUnknown6 = 145;       // 2
    private const int OffDualConnections = 147; // 1
    private const int OffSurround = 148;       // 1
    private const int OffLimitHighVolume = 149; // 3
    private const int OffAutoPlayPause = 152;  // 1
    private const int OffWearingTone = 153;    // 1
    private const int OffAutoPowerOff = 154;   // 2
    private const int OffTouchLock = 156;      // 1
    private const int OffLowBatteryPrompt = 157; // 1

    public static DeviceState Parse(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedBodyLength)
        {
            throw new InvalidDataException(
                $"State update body is {body.Length} bytes, expected at least {ExpectedBodyLength}.");
        }

        var state = new DeviceState
        {
            RawBodyLength = body.Length,
            HostIsRightEarbud = body[OffTwsStatus] == 0x01,
            TwsConnected = body[OffTwsStatus + 1] != 0,
            LeftBattery = body[OffBattery],
            RightBattery = body[OffBattery + 1],
            LeftCharging = body[OffBattery + 2] == 1,
            RightCharging = body[OffBattery + 3] == 1,
        };

        var (fwLeft, fwRight) = ParseFirmware(body.Slice(OffFirmware, 10));
        state.FirmwareLeft = fwLeft;
        state.FirmwareRight = fwRight;

        state.SerialNumber = ParseAscii(body.Slice(OffSerial, 16));

        state.EqualizerPresetId = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(OffEqualizer, 2));
        var bands = new int[EqualizerPresets.BandCount];
        for (var channel = 0; channel < 2; channel++)
        {
            for (var band = 0; band < EqualizerPresets.BandCount; band++)
            {
                var value = body[OffEqualizer + 2 + channel * EqualizerPresets.BandCount + band];
                // Only the first channel is mirrored in the UI; both are usually identical.
                if (channel == 0)
                {
                    bands[band] = value == 0xFF ? 0 : value - 120;
                }
            }
        }
        state.EqualizerBands = bands;

        state.HearIdBlock = body.Slice(OffHearId, 48).ToArray();
        state.HearIdEnabled = state.HearIdBlock[0] != 0;

        var modes = new SoundModes
        {
            Ambient = (AmbientSoundMode)body[OffSoundModes],
            ManualNoiseCanceling = (body[OffSoundModes + 1] >> 4) & 0x0F,
            AdaptiveNoiseCanceling = body[OffSoundModes + 1] & 0x0F,
            Transparency = (TransparencyMode)body[OffSoundModes + 2],
            NoiseCancelingMode = (NoiseCancelingMode)body[OffSoundModes + 3],
            WindNoiseSuppression = (body[OffSoundModes + 4] & 1) != 0,
            WindNoiseDetected = (body[OffSoundModes + 4] & 2) != 0,
            EnvironmentDetection = body[OffSoundModes + 5] != 0,
            Transportation = (TransportationMode)body[OffSoundModes + 6],
        };
        state.SoundModes = modes;

        var cycle = body[OffAmbientCycle];
        state.NoiseCancelingCycleEnabled = (cycle & 0x01) != 0;
        state.TransparencyCycleEnabled = (cycle & 0x02) != 0;
        state.NormalCycleEnabled = (cycle & 0x04) != 0;

        state.CaseBattery = body[OffCaseBattery];
        state.SoundLeakCompensation = body[OffSoundLeak] != 0;
        state.GamingMode = body[OffGaming] != 0;
        state.TouchTone = body[OffTouchTone] != 0;
        state.DualConnections = body[OffDualConnections] != 0;
        state.SurroundSound = body[OffSurround] != 0;
        state.LimitHighVolume = body[OffLimitHighVolume] != 0;
        state.VolumeLimitDb = body[OffLimitHighVolume + 1];
        state.VolumeLimitRefreshRate = body[OffLimitHighVolume + 2];
        state.AutoPlayPause = body[OffAutoPlayPause] != 0;
        state.WearingTone = body[OffWearingTone] != 0;
        state.AutoPowerOff = body[OffAutoPowerOff] != 0;
        state.AutoPowerOffIndex = body[OffAutoPowerOff + 1];
        state.TouchLock = body[OffTouchLock] != 0;
        state.LowBatteryPrompt = body[OffLowBatteryPrompt] != 0;

        return state;
    }

    private static string ParseAscii(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder(data.Length);
        foreach (var b in data)
        {
            if (b >= 0x20 && b < 0x7F)
            {
                builder.Append((char)b);
            }
        }
        return builder.ToString();
    }

    private static (string? Left, string? Right) ParseFirmware(ReadOnlySpan<byte> data)
    {
        static string? ParseOne(ReadOnlySpan<byte> entry)
        {
            var text = ParseAscii(entry);
            if (text.Length == 0 || text.All(c => c == '0' || c == '.' || c == ' '))
            {
                return null;
            }
            return text;
        }

        return (ParseOne(data[..5]), ParseOne(data[5..]));
    }
}
