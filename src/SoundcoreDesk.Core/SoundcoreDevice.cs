using System.Collections.Concurrent;
using System.Diagnostics;
using SoundcoreDesk.Core.Bluetooth;
using SoundcoreDesk.Core.Protocol;

namespace SoundcoreDesk.Core;

/// <summary>
/// High level client for Soundcore earbuds (verified against the Liberty 4 NC, model A3947).
/// </summary>
public sealed class SoundcoreDevice : IAsyncDisposable
{
    private readonly RfcommTransport _transport = new();
    private readonly ConcurrentDictionary<SoundcoreCommand, TaskCompletionSource<byte[]?>> _pending = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public DeviceState? State { get; private set; }
    public BluetoothDeviceInfo? DeviceInfo { get; private set; }
    public bool IsConnected => _transport.IsConnected;
    public string TransportName => _transport.TransportName;

    public event Action<DeviceState>? StateUpdated;
    public event Action<bool>? ConnectionChanged;
    public event Action<string>? PacketLogged;

    public SoundcoreDevice()
    {
        _transport.BytesReceived += OnBytesReceived;
        _transport.Disconnected += OnDisconnected;
    }

    public async Task ConnectAsync(BluetoothDeviceInfo info, CancellationToken cancellationToken = default)
    {
        DeviceInfo = info;
        await _transport.ConnectAsync(info, cancellationToken);
        ConnectionChanged?.Invoke(true);
        await RefreshAsync(cancellationToken);
    }

    public async Task DisconnectAsync()
    {
        await _transport.CloseAsync();
        ConnectionChanged?.Invoke(false);
    }

    /// <summary>Asks the earbuds for a fresh state update and the LDAC flag.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await SendAsync(SoundcoreCommand.RequestState, [], cancellationToken);
        try
        {
            var ldac = await SendAsync(SoundcoreCommand.GetLdac, [], cancellationToken);
            if (ldac is { Length: > 0 } && State is not null)
            {
                State.Ldac = ldac[0] != 0;
            }
        }
        catch (TimeoutException)
        {
            // LDAC is not supported on every model; keep the state we already have.
        }

        StateUpdated?.Invoke(State!);
    }

    public Task SetSoundModesAsync(SoundModes modes, CancellationToken cancellationToken = default) =>
        SendAsync(SoundcoreCommand.SetSoundModes, modes.ToBytes(), cancellationToken);

    public Task SetFlagAsync(SoundcoreCommand command, bool value, CancellationToken cancellationToken = default) =>
        SendAsync(command, OutboundPackets.Flag(value), cancellationToken);

    public Task SetAutoPowerOffAsync(bool enabled, int index, CancellationToken cancellationToken = default) =>
        SendAsync(SoundcoreCommand.SetAutoPowerOff, OutboundPackets.AutoPowerOff(enabled, index), cancellationToken);

    public Task SetVolumeLimitAsync(bool enabled, int db, CancellationToken cancellationToken = default) =>
        SendAsync(SoundcoreCommand.SetLimitHighVolume, OutboundPackets.LimitHighVolume(enabled, db), cancellationToken);

    public Task SetAmbientCycleAsync(bool anc, bool transparency, bool normal, CancellationToken cancellationToken = default) =>
        SendAsync(SoundcoreCommand.SetAmbientSoundModeCycle,
            OutboundPackets.AmbientSoundModeCycle(anc, transparency, normal), cancellationToken);

    public Task SetEqualizerAsync(ushort presetId, int[] bands, CancellationToken cancellationToken = default)
    {
        var hearId = State?.HearIdBlock ?? new byte[48];
        return SendAsync(SoundcoreCommand.SetEqualizer, OutboundPackets.Equalizer(presetId, bands, hearId), cancellationToken);
    }

    private async Task<byte[]?> SendAsync(SoundcoreCommand command, byte[] body, CancellationToken cancellationToken)
    {
        var packet = Packet.Build(command, body);
        PacketLogged?.Invoke("TX " + Packet.ToHex(packet));

        var completion = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[command] = completion;

        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                await _transport.SendAsync(packet, cancellationToken);

                var timeout = TimeSpan.FromMilliseconds(600 * attempt);
                var finished = await Task.WhenAny(completion.Task, Task.Delay(timeout, cancellationToken));
                if (finished == completion.Task)
                {
                    return await completion.Task;
                }
            }

            if (command != SoundcoreCommand.RequestState)
            {
                throw new TimeoutException($"The device did not answer command {command}.");
            }

            return null;
        }
        finally
        {
            _pending.TryRemove(command, out _);
            _sendLock.Release();
        }
    }

    private void OnBytesReceived(byte[] chunk)
    {
        PacketLogged?.Invoke("RX " + Packet.ToHex(chunk));

        if (!Packet.TryRead(chunk, out var command, out var body, out _, out var error))
        {
            if (error is not null)
            {
                Debug.WriteLine($"Dropped inbound data: {error} {Packet.ToHex(chunk)}");
            }
            return;
        }

        if (command == SoundcoreCommand.RequestState)
        {
            try
            {
                var parsed = StateParser.Parse(body);
                if (State is not null)
                {
                    parsed.Ldac = State.Ldac;
                }

                State = parsed;
                StateUpdated?.Invoke(parsed);
            }
            catch (InvalidDataException ex)
            {
                Debug.WriteLine(ex.Message);
            }
        }

        if (_pending.TryGetValue(command, out var completion))
        {
            completion.TrySetResult(body);
        }
    }

    private void OnDisconnected()
    {
        foreach (var pending in _pending.Values)
        {
            pending.TrySetException(new IOException("The device disconnected."));
        }
        _pending.Clear();
        ConnectionChanged?.Invoke(false);
    }

    public async ValueTask DisposeAsync()
    {
        await _transport.DisposeAsync();
        _sendLock.Dispose();
    }
}
