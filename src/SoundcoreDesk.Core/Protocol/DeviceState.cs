namespace SoundcoreDesk.Core.Protocol;

public enum AmbientSoundMode : byte
{
    NoiseCanceling = 0,
    Transparency = 1,
    Normal = 2,
}

public enum NoiseCancelingMode : byte
{
    Manual = 0,
    Adaptive = 1,
    Transportation = 2,
}

public enum TransparencyMode : byte
{
    FullyTransparent = 0,
    VocalMode = 1,
}

public enum TransportationMode : byte
{
    Plane = 0,
    Train = 1,
    Bus = 2,
    Car = 3,
}

/// <summary>Sound modes as stored by an A3947 (Liberty 4 NC).</summary>
public sealed class SoundModes
{
    public AmbientSoundMode Ambient { get; set; }
    public int ManualNoiseCanceling { get; set; }
    public int AdaptiveNoiseCanceling { get; set; }
    public TransparencyMode Transparency { get; set; }
    public NoiseCancelingMode NoiseCancelingMode { get; set; }
    public bool WindNoiseSuppression { get; set; }
    public bool WindNoiseDetected { get; set; }
    public bool EnvironmentDetection { get; set; }
    public TransportationMode Transportation { get; set; }

    public SoundModes Clone() => (SoundModes)MemberwiseClone();

    public byte[] ToBytes() =>
    [
        (byte)Ambient,
        (byte)(((ManualNoiseCanceling & 0x0F) << 4) | (AdaptiveNoiseCanceling & 0x0F)),
        (byte)Transparency,
        (byte)NoiseCancelingMode,
        (byte)((WindNoiseSuppression ? 1 : 0) | (WindNoiseDetected ? 2 : 0)),
        (byte)(EnvironmentDetection ? 1 : 0),
        (byte)Transportation,
    ];
}

/// <summary>A snapshot of everything the earbuds reported in one state update.</summary>
public sealed class DeviceState
{
    public bool TwsConnected { get; set; }
    public bool HostIsRightEarbud { get; set; }

    public int LeftBattery { get; set; }
    public int RightBattery { get; set; }
    public bool LeftCharging { get; set; }
    public bool RightCharging { get; set; }
    public int CaseBattery { get; set; } = -1;

    public string SerialNumber { get; set; } = "";
    public string? FirmwareLeft { get; set; }
    public string? FirmwareRight { get; set; }

    /// <summary>0xFEFE when the equalizer is a custom profile.</summary>
    public ushort EqualizerPresetId { get; set; }

    /// <summary>Ten bands per channel, in 0.1 dB (0 == flat, 120 == +12 dB).</summary>
    public int[] EqualizerBands { get; set; } = new int[EqualizerPresets.BandCount];

    /// <summary>Raw 48 byte HearID block, preserved so equalizer writes do not clobber it.</summary>
    public byte[] HearIdBlock { get; set; } = new byte[48];

    public bool HearIdEnabled { get; set; }

    public SoundModes SoundModes { get; set; } = new();

    public bool NoiseCancelingCycleEnabled { get; set; } = true;
    public bool TransparencyCycleEnabled { get; set; } = true;
    public bool NormalCycleEnabled { get; set; } = true;

    public bool SoundLeakCompensation { get; set; }
    public bool GamingMode { get; set; }
    public bool TouchTone { get; set; }
    public bool SurroundSound { get; set; }
    public bool DualConnections { get; set; }
    public bool LimitHighVolume { get; set; }
    public int VolumeLimitDb { get; set; } = 80;
    public int VolumeLimitRefreshRate { get; set; }
    public bool AutoPlayPause { get; set; }
    public bool WearingTone { get; set; }
    public bool TouchLock { get; set; }
    public bool LowBatteryPrompt { get; set; }
    public bool AutoPowerOff { get; set; }
    public int AutoPowerOffIndex { get; set; }

    public bool Ldac { get; set; }

    /// <summary>Length of the state update body, useful for protocol verification.</summary>
    public int RawBodyLength { get; set; }

    public static readonly int[] AutoPowerOffMinutes = [10, 20, 30, 60];

    public string AutoPowerOffText =>
        AutoPowerOff && AutoPowerOffIndex < AutoPowerOffMinutes.Length
            ? $"{AutoPowerOffMinutes[AutoPowerOffIndex]} min"
            : "Off";

    public DeviceState Clone() => (DeviceState)MemberwiseClone();
}
