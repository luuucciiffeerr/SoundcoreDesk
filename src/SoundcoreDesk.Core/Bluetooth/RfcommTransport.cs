using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using SoundcoreDesk.Core.Protocol;

namespace SoundcoreDesk.Core.Bluetooth;

/// <summary>
/// RFCOMM connection to a Soundcore device. Prefers the WinRT socket API and falls back to a
/// raw Winsock connection (Windows performs the SDP lookup itself in that case).
/// </summary>
public sealed class RfcommTransport : IAsyncDisposable
{
    // Soundcore exposes its own RFCOMM service next to (or instead of) the standard serial port profile.
    private static readonly Guid VendorServiceUuid = new("0cf12d31-fac3-4553-bd80-d6832e700000");
    private static readonly Guid VendorServicePrefix = new("0cf12d31-fac3-4553-bd80-d6832e700000");
    private static readonly Guid SerialPortServiceUuid = new("00001101-0000-1000-8000-00805f9b34fb");

    private StreamSocket? _socket;
    private Stream? _readStream;
    private Stream? _writeStream;
    private BluetoothDevice? _device;
    private RfcommDeviceService? _service;
    private WinsockConnection? _winsock;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;

    public event Action<byte[]>? BytesReceived;
    public event Action? Disconnected;

    public bool IsConnected { get; private set; }
    public string TransportName { get; private set; } = "none";

    public static bool MatchesVendorService(Guid uuid)
    {
        var text = uuid.ToString("N");
        return text.StartsWith("0cf12d31fac34553bd80d6832e7", StringComparison.OrdinalIgnoreCase);
    }

    public async Task ConnectAsync(BluetoothDeviceInfo info, CancellationToken cancellationToken = default)
    {
        await CloseAsync();

        Exception? winrtFailure = null;
        try
        {
            await ConnectWinRtAsync(info, cancellationToken);
            TransportName = "WinRT";
        }
        catch (Exception ex)
        {
            winrtFailure = ex;
            Debug.WriteLine($"WinRT connection failed: {ex.Message}");
        }

        if (_readStream is null || _writeStream is null)
        {
            await ConnectWinsockAsync(info, cancellationToken);
            TransportName = "WinSock";
            if (_readStream is null || _writeStream is null)
            {
                throw new IOException($"Could not open an RFCOMM channel to the device: {winrtFailure?.Message ?? "unknown error"}", winrtFailure);
            }
        }

        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token));
        IsConnected = true;
    }

    private async Task ConnectWinRtAsync(BluetoothDeviceInfo info, CancellationToken cancellationToken)
    {
        var device = await BluetoothDevice.FromIdAsync(info.Id);
        if (device is null)
        {
            throw new InvalidOperationException("The Bluetooth device is not reachable. Is it switched on?");
        }

        _device = device;
        var result = await device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
        if (result.Error != BluetoothError.Success || result.Services.Count == 0)
        {
            throw new InvalidOperationException($"No RFCOMM services exposed ({result.Error}).");
        }

        var service =
            result.Services.FirstOrDefault(s => MatchesVendorService(s.ServiceId.Uuid)) ??
            result.Services.FirstOrDefault(s => s.ServiceId.Uuid == SerialPortServiceUuid) ??
            result.Services.FirstOrDefault();

        if (service is null)
        {
            throw new InvalidOperationException("No usable RFCOMM service found.");
        }

        _service = service;

        var socket = new StreamSocket();
        await socket.ConnectAsync(
            service.ConnectionHostName,
            service.ConnectionServiceName,
            SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);

        _socket = socket;
        _readStream = socket.InputStream.AsStreamForRead();
        _writeStream = socket.OutputStream.AsStreamForWrite();
    }

    private Task ConnectWinsockAsync(BluetoothDeviceInfo info, CancellationToken cancellationToken)
    {
        foreach (var uuid in new[] { VendorServiceUuid, SerialPortServiceUuid })
        {
            var connection = WinsockConnection.TryConnect(info.Address, uuid, out var error);
            if (connection is not null)
            {
                _winsock = connection;
                _readStream = new WinsockStream(connection, writable: false);
                _writeStream = new WinsockStream(connection, writable: true);
                return Task.CompletedTask;
            }
            Debug.WriteLine($"WinSock connect to {uuid} failed: {error}");
        }

        return Task.CompletedTask;
    }

    public async Task SendAsync(byte[] data, CancellationToken cancellationToken = default)
    {
        if (_writeStream is null)
        {
            throw new InvalidOperationException("Not connected.");
        }

        await _writeStream.WriteAsync(data, cancellationToken);
        await _writeStream.FlushAsync(cancellationToken);
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var pending = new List<byte>(8192);

        try
        {
            while (!cancellationToken.IsCancellationRequested && _readStream is not null)
            {
                var read = await _readStream.ReadAsync(buffer, cancellationToken);
                if (read <= 0)
                {
                    break;
                }

                pending.AddRange(buffer.AsSpan(0, read).ToArray());

                while (pending.Count > 0 && Packet.TryRead(pending.ToArray(), out _, out _, out var consumed, out var error))
                {
                    var chunk = pending.GetRange(0, consumed).ToArray();
                    pending.RemoveRange(0, consumed);
                    BytesReceived?.Invoke(chunk);
                }

                // Drop garbage so a resynchronisation cannot loop forever.
                for (var i = 0; i < 4 && pending.Count > 0; i++)
                {
                    if (pending.Count >= 5 &&
                        !(pending[0] == 0x08 && pending[1] == 0xEE) &&
                        !(pending[0] == 0x09 && pending[1] == 0xFF))
                    {
                        pending.RemoveAt(0);
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Read loop ended: {ex.Message}");
        }
        finally
        {
            IsConnected = false;
            Disconnected?.Invoke();
        }
    }

    public async Task CloseAsync()
    {
        IsConnected = false;
        try
        {
            _readCts?.Cancel();
        }
        catch
        {
            // ignored
        }

        try
        {
            if (_readTask is not null)
            {
                await Task.WhenAny(_readTask, Task.Delay(500));
            }
        }
        catch
        {
            // ignored
        }

        _socket?.Dispose();
        _socket = null;
        _winsock?.Dispose();
        _winsock = null;
        _readStream = null;
        _writeStream = null;
        _readTask = null;
        _readCts?.Dispose();
        _readCts = null;
    }

    public async ValueTask DisposeAsync() => await CloseAsync();
}

/// <summary>Minimal Winsock RFCOMM socket, used when the WinRT service enumeration comes up empty.</summary>
internal sealed class WinsockConnection : IDisposable
{
    private const int AF_BTH = 32;
    private const int BTHPROTO_RFCOMM = 3;
    private const int SOCK_STREAM = 1;

    private IntPtr _socket;

    private WinsockConnection(IntPtr socket) => _socket = socket;

    public static WinsockConnection? TryConnect(ulong address, Guid serviceUuid, out string? error)
    {
        error = null;
        try
        {
            Wsa.Startup();
            var socket = WsaNative.socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
            if (socket == new IntPtr(-1))
            {
                error = $"socket() failed: {Marshal.GetLastWin32Error()}";
                return null;
            }

            var addressBytes = BuildSockaddr(address, serviceUuid);
            var result = WsaNative.connect(socket, addressBytes, addressBytes.Length);
            if (result != 0)
            {
                error = $"connect() failed: {Marshal.GetLastWin32Error()}";
                WsaNative.closesocket(socket);
                return null;
            }

            return new WinsockConnection(socket);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static byte[] BuildSockaddr(ulong address, Guid serviceUuid)
    {
        // SOCKADDR_BTH: family(2) pad(6) address(8) guid(16) port(4) = 40 bytes on x64.
        var buffer = new byte[40];
        BitConverter.GetBytes((ushort)AF_BTH).CopyTo(buffer, 0);
        BitConverter.GetBytes(address).CopyTo(buffer, 8);
        serviceUuid.ToByteArray().CopyTo(buffer, 16);
        BitConverter.GetBytes(0u).CopyTo(buffer, 32); // port 0 -> Windows resolves it via SDP
        return buffer;
    }

    public int Send(byte[] data)
    {
        var sent = WsaNative.send(_socket, data, data.Length, 0);
        return sent;
    }

    public int Receive(byte[] buffer)
    {
        var received = WsaNative.recv(_socket, buffer, buffer.Length, 0);
        return received;
    }

    public void Dispose()
    {
        if (_socket != IntPtr.Zero)
        {
            WsaNative.closesocket(_socket);
            _socket = IntPtr.Zero;
        }
    }
}

internal static class Wsa
{
    private static bool _started;
    private static readonly object Gate = new();

    public static void Startup()
    {
        lock (Gate)
        {
            if (_started)
            {
                return;
            }

            var data = new byte[408]; // WSADATA is 400 bytes on x64; a little slack is harmless.
            var result = WsaNative.WSAStartup(0x0202, data);
            if (result != 0)
            {
                throw new InvalidOperationException($"WSAStartup failed with {result}.");
            }

            _started = true;
        }
    }
}

internal static class WsaNative
{
    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern int WSAStartup(ushort version, byte[] data);

    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern IntPtr socket(int addressFamily, int socketType, int protocol);

    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern int connect(IntPtr socket, byte[] address, int addressLength);

    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern int send(IntPtr socket, byte[] buffer, int length, int flags);

    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern int recv(IntPtr socket, byte[] buffer, int length, int flags);

    [DllImport("ws2_32.dll", SetLastError = true)]
    public static extern int closesocket(IntPtr socket);
}

/// <summary>Adapts a raw Winsock socket to <see cref="Stream"/> so the read loop is transport agnostic.</summary>
internal sealed class WinsockStream : Stream
{
    private readonly WinsockConnection _connection;
    private readonly bool _writable;

    public WinsockStream(WinsockConnection connection, bool writable)
    {
        _connection = connection;
        _writable = writable;
    }

    public override bool CanRead => !_writable;
    public override bool CanSeek => false;
    public override bool CanWrite => _writable;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) => _connection.Receive(buffer);

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var array = buffer.ToArray();
        var read = await Task.Run(() => _connection.Receive(array), cancellationToken);
        array.AsSpan(0, Math.Max(read, 0)).CopyTo(buffer.Span);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count)
    {
        var payload = new byte[count];
        Array.Copy(buffer, offset, payload, 0, count);
        _connection.Send(payload);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var array = buffer.ToArray();
        await Task.Run(() => _connection.Send(array), cancellationToken);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
