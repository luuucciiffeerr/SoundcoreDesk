namespace SoundcoreDesk.Core.Protocol;

/// <summary>
/// The two-byte command inside a Soundcore packet.
/// Values below were derived from packet captures of the Soundcore app and the
/// OpenSCQ30 project's protocol notes (A3947 = Liberty 4 NC).
/// </summary>
public readonly record struct SoundcoreCommand(byte High, byte Low)
{
    public static readonly SoundcoreCommand RequestState = new(0x01, 0x01);
    public static readonly SoundcoreCommand SetSoundModes = new(0x06, 0x81);
    public static readonly SoundcoreCommand SetAmbientSoundModeCycle = new(0x06, 0x82);
    public static readonly SoundcoreCommand SetEqualizer = new(0x03, 0x87);

    public static readonly SoundcoreCommand SetLdac = new(0x01, 0xFF);
    public static readonly SoundcoreCommand GetLdac = new(0x01, 0x7F);
    public static readonly SoundcoreCommand SetGamingMode = new(0x10, 0x85);
    public static readonly SoundcoreCommand SetSurroundSound = new(0x02, 0x86);
    public static readonly SoundcoreCommand SetAutoPlayPause = new(0x01, 0x81);
    public static readonly SoundcoreCommand SetWearingTone = new(0x01, 0x8C);
    public static readonly SoundcoreCommand SetTouchLock = new(0x04, 0x86);
    public static readonly SoundcoreCommand SetLowBatteryPrompt = new(0x10, 0x82);
    public static readonly SoundcoreCommand SetSoundLeakCompensation = new(0x10, 0x86);
    public static readonly SoundcoreCommand SetTouchTone = new(0x01, 0x83);
    public static readonly SoundcoreCommand SetAutoPowerOff = new(0x01, 0x86);
    public static readonly SoundcoreCommand SetLimitHighVolume = new(0x20, 0x82);
    public static readonly SoundcoreCommand SetVolumeLimitRefreshRate = new(0x20, 0x81);

    public override string ToString() => $"{High:X2}{Low:X2}";
}
