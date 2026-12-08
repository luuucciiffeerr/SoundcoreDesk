using SoundcoreDesk.Core;
using SoundcoreDesk.Core.Bluetooth;
using SoundcoreDesk.Core.Protocol;

var paired = await BluetoothDiscovery.GetPairedDevicesAsync();
var target = paired.FirstOrDefault(d => d.LooksLikeSoundcore);
if (target is null)
{
    Console.WriteLine("No Soundcore device found.");
    return;
}

var device = new SoundcoreDevice();
device.PacketLogged += line => Console.WriteLine("  " + line);
device.StateUpdated += state => Console.WriteLine(
    $"state <- amb={state.SoundModes.Ambient} nc={state.SoundModes.NoiseCancelingMode} preset=0x{state.EqualizerPresetId:X4} " +
    $"gaming={state.GamingMode} surround={state.SurroundSound} ldac={state.Ldac} touchTone={state.TouchTone} " +
    $"wearing={state.WearingTone} touchLock={state.TouchLock} lowBat={state.LowBatteryPrompt} leak={state.SoundLeakCompensation} " +
    $"autoplay={state.AutoPlayPause} limit={state.LimitHighVolume}/{state.VolumeLimitDb} apo={state.AutoPowerOff}/{state.AutoPowerOffIndex}");

try
{
    await device.ConnectAsync(target);
}
catch (Exception ex)
{
    Console.WriteLine("connect failed: " + ex.Message);
    return;
}

Console.WriteLine("connected via " + device.TransportName + "\n");

if (args.Length == 0)
{
    await device.RefreshAsync();
    return;
}

switch (args[0].ToLowerInvariant())
{
    case "anc":
    {
        var modes = device.State!.SoundModes.Clone();
        modes.Ambient = args.Length > 1 ? Enum.Parse<AmbientSoundMode>(args[1]) : AmbientSoundMode.NoiseCanceling;
        if (args.Length > 2)
        {
            modes.NoiseCancelingMode = Enum.Parse<NoiseCancelingMode>(args[2]);
        }
        if (args.Length > 3)
        {
            modes.AdaptiveNoiseCanceling = int.Parse(args[3]);
            modes.ManualNoiseCanceling = int.Parse(args[3]);
        }
        await device.SetSoundModesAsync(modes);
        break;
    }
    case "eq":
    {
        var preset = EqualizerPresets.FindById(ushort.Parse(args[1]));
        var bands = preset?.Values ?? [60, 20, -20, -20, 20, 30, 30, 40, 0, -120];
        await device.SetEqualizerAsync(preset?.Id ?? EqualizerPresets.CustomPresetId, bands);
        break;
    }
    case "flag":
    {
        var command = args[1].ToLowerInvariant() switch
        {
            "gaming" => SoundcoreCommand.SetGamingMode,
            "surround" => SoundcoreCommand.SetSurroundSound,
            "ldac" => SoundcoreCommand.SetLdac,
            "touchlock" => SoundcoreCommand.SetTouchLock,
            "autoplay" => SoundcoreCommand.SetAutoPlayPause,
            "wearingtone" => SoundcoreCommand.SetWearingTone,
            "lowbattery" => SoundcoreCommand.SetLowBatteryPrompt,
            "leakcomp" => SoundcoreCommand.SetSoundLeakCompensation,
            "touchtone" => SoundcoreCommand.SetTouchTone,
            _ => throw new ArgumentException("unknown flag"),
        };
        await device.SetFlagAsync(command, args[2] == "1");
        break;
    }
    case "limit":
        await device.SetVolumeLimitAsync(args[1] == "1", int.Parse(args[2]));
        break;
    case "apo":
        await device.SetAutoPowerOffAsync(args[1] == "1", int.Parse(args[2]));
        break;
}

await Task.Delay(400);
await device.RefreshAsync();
Console.WriteLine("done");
