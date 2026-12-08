# SoundcoreDesk — Windows client for Anker Soundcore earbuds

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/luuucciiffeerr/SoundcoreDesk)](https://github.com/luuucciiffeerr/SoundcoreDesk/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-blue.svg)](https://github.com/luuucciiffeerr/SoundcoreDesk)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

**SoundcoreDesk is an unofficial desktop client for Anker Soundcore earbuds and headphones on Windows.**
It talks directly to the earbuds over Bluetooth, so you get the controls the phone app has —
noise cancelling, transparency, the 22 built-in EQ presets plus a custom 8-band equalizer, battery
levels, LDAC, gaming mode and every other toggle — from a native Windows app, without your phone.

No cloud, no account, no telemetry. Everything is sent straight to the earbuds and back.

![SoundcoreDesk screenshot](docs/screenshot.png)

## Features

| Area | What you get |
| --- | --- |
| **Noise cancelling** | Noise cancelling / Transparency / Normal, plus Adaptive, Manual (0–5) and Transport (plane, train, bus, car) modes, environment detection and wind noise reduction |
| **Transparency** | Full transparency or vocal mode, plus wind noise reduction |
| **Equalizer** | All 22 Soundcore presets and a custom 8-band EQ, 100 Hz – 12.8 kHz, ±6 dB in 0.1 dB steps |
| **Battery** | Left, right and charging-case level with charging state |
| **Sound features** | LDAC, gaming mode, 3D surround sound, auto play/pause |
| **Feedback** | Touch tone, wearing tone, touch lock, low battery prompt, sound leak compensation |
| **Limits** | Auto power off (10/20/30/60 min), volume limit (75–100 dB) |
| **Device info** | Name, MAC address, serial number, firmware, host earbud, multipoint state |
| **Diagnostics** | Live packet log of everything sent to and received from the earbuds |
| **Tray** | Runs in the notification area with quick noise-cancelling switching, closes to tray |

Changes apply instantly — the earbuds push their new state back, and the window updates itself.

## Install

### Option 1 — download the release (recommended)

1. Grab **SoundcoreDesk-win-x64-portable.zip** from the
   [latest release](https://github.com/luuucciiffeerr/SoundcoreDesk/releases/latest).
2. Unzip it anywhere.
3. Right-click `install.ps1` → **Run with PowerShell**
   (or open PowerShell in the folder and run `powershell -ExecutionPolicy Bypass -File .\install.ps1`).

That installs the app to `%LOCALAPPDATA%\Programs\SoundcoreDesk`, puts a **SoundcoreDesk shortcut
on your desktop** and in the Start menu, and registers it in *Settings → Apps*.

Prefer no install? Unzip and double-click `SoundcoreDesk.exe` — it runs straight from the folder.

> **Windows SmartScreen:** the executable is not code-signed, so Windows may show
> *"Windows protected your PC"* on first run. Click **More info → Run anyway**. The SHA-256 of every
> release asset is published with the release.

> The **portable** zip needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
> (already present if you have the .NET SDK). Grab **SoundcoreDesk-win-x64-selfcontained.zip**
> instead if you want a single file with no dependencies at all.

### Option 2 — build from source

```powershell
git clone https://github.com/luuucciiffeerr/SoundcoreDesk.git
cd SoundcoreDesk
dotnet run --project src\SoundcoreDesk.App      # run from source
.\build.ps1                                     # or publish to dist\SoundcoreDesk.exe
```

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer.

### Uninstall

Right-click `uninstall.ps1` → **Run with PowerShell**, or remove it from *Settings → Apps*.

## Getting it to connect

1. **Pair the earbuds with Windows** once (Settings → Bluetooth & devices). The app only needs
   them paired and powered on — it uses the control channel, the audio keeps working as usual.
2. **Put the earbuds in your ears** (or at least power them on, case lid open). Asleep earbuds do
   not expose the control channel, and the app will report *"No earbuds found"*.
3. **Close the Soundcore phone app.** Soundcore devices accept **one** control client at a time,
   so the phone app and SoundcoreDesk cannot both be connected.
4. Launch SoundcoreDesk — it finds your earbuds, connects and shows the current state.

## Supported devices

| Model | Name | Status |
| --- | --- | --- |
| A3947 | Soundcore Liberty 4 NC | **Verified against real hardware** |

The rest of the Soundcore range (Liberty, Life Q, AeroFit, Space, P/R series …) speaks the same
packet protocol family, but each model has its own field layout in the state packet. Adding a
model means giving it a profile — contributions welcome.

## How it works

The earbuds expose a private RFCOMM service next to (or instead of) the standard serial port
profile. SoundcoreDesk opens that service with the WinRT Bluetooth socket API — falling back to
raw Winsock when Windows does not enumerate the service — and speaks the Soundcore packet
protocol:

```text
outbound: 08 EE 00 00 00 | command (2) | length (2, LE, includes checksum) | body | checksum
inbound : 09 FF 00 00 01 | command (2) | length (2, LE, includes checksum) | body | checksum
```

The checksum is the wrapping 8-bit sum of every preceding byte. Every outbound packet is
acknowledged by the earbuds, so the client retries up to three times before giving up.

| Command | Purpose |
| --- | --- |
| `0x0101` | request full state (battery, firmware, serial, sound modes, EQ, all flags) |
| `0x0681` | set sound modes (ambient mode, cancelling mode and levels, wind noise, environment detection, transport) |
| `0x0387` | set equalizer (preset id, per-channel band gains, HearID block) |
| `0x01FF` / `0x017F` | set / read LDAC |
| `0x1085` | gaming mode |
| `0x0286` | 3D surround sound |
| `0x0181` | auto play/pause |
| `0x0183` | touch tone |
| `0x018C` | wearing tone |
| `0x0486` | touch lock |
| `0x1082` | low battery prompt |
| `0x1086` | sound leak compensation |
| `0x0186` | auto power off |
| `0x2082` | high volume limit |

The A3947 state update body is 159 bytes; every field offset was confirmed against live packets.
The equalizer is written with the same dynamic range correction curve the official app applies,
so a curve dialled in here sounds like the same curve dialled in on the phone.

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| *"No earbuds found"* | Turn the earbuds on and put them in your ears; make sure they are paired in Windows |
| *"Bluetooth is off"* | Enable Bluetooth from Quick Settings |
| *"No RFCOMM services exposed"* | The earbuds are asleep or connected to the phone app — open the case, take them out, close the phone app, then hit **Connect** |
| Status stuck on *Connecting…* | Use **Disconnect** then **Connect**; only one client can hold the channel, so quit the Soundcore app if it is running |
| Settings do not stick | Changes come back from the earbuds themselves — if a toggle reverts, the earbuds rejected the command; check the **Device → Packet log** |

The **Device** page has a live packet log: every byte sent and received with a timestamp, which is
the fastest way to see whether the earbuds answered.

## Limitations

- One control client at a time — the phone app and SoundcoreDesk cannot be connected together.
- Touch control remapping is not implemented yet (the protocol supports it).
- Windows still pairs the earbuds as an audio device; this app only adds the control channel.
- Only the A3947 has been verified against real hardware.

## Credits

The packet protocol was worked out by the community. Two projects were especially useful:

- [OpenSCQ30](https://github.com/Oppzippy/OpenSCQ30) — cross-platform Soundcore client that
  documents the A3947 packet layout in depth
- [SoundcoreDesktop](https://github.com/DamienStaebler/SoundcoreDesktop) — the original Python
  RFCOMM client for the Life Q30 that inspired this project

SoundcoreDesk is an independent implementation: no source code was copied from those projects.

## Disclaimer

Unofficial and not affiliated with, endorsed by, or supported by Anker Innovations or Soundcore.
"Soundcore" and "Liberty" are trademarks of Anker Innovations. Use at your own risk — you are
sending commands to your own hardware over your own Bluetooth radio, but nothing here is warranted.

## License

[MIT](LICENSE)
