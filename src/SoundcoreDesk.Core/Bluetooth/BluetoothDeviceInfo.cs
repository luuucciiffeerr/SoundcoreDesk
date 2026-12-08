using Windows.Devices.Bluetooth;

namespace SoundcoreDesk.Core.Bluetooth;

public sealed record BluetoothDeviceInfo(string Name, ulong Address, string Id, bool Connected)
{
    public string MacAddress => string.Join(":", Enumerable.Range(0, 6)
        .Select(i => ((Address >> (8 * (5 - i))) & 0xFF).ToString("X2")));

    public bool LooksLikeSoundcore =>
        Name.Contains("soundcore", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("anker", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("liberty", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => $"{Name} ({MacAddress}){(Connected ? " - connected" : "")}";
}

public static class BluetoothDiscovery
{
    private const string PresenceFilter = "System.Devices.Aep.IsPresent:=System.StructuredQueryType.Boolean#True";

    public static Task<IReadOnlyList<BluetoothDeviceInfo>> GetPairedDevicesAsync() =>
        EnumerateAsync(BluetoothDevice.GetDeviceSelector());

    public static Task<IReadOnlyList<BluetoothDeviceInfo>> GetConnectedDevicesAsync() =>
        EnumerateAsync(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) + " AND " + PresenceFilter);

    private static async Task<IReadOnlyList<BluetoothDeviceInfo>> EnumerateAsync(string aqsFilter)
    {
        var results = new List<BluetoothDeviceInfo>();
        var collection = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(aqsFilter);
        foreach (var info in collection)
        {
            try
            {
                var device = await BluetoothDevice.FromIdAsync(info.Id);
                if (device is null)
                {
                    continue;
                }

                results.Add(new BluetoothDeviceInfo(
                    string.IsNullOrWhiteSpace(device.Name) ? info.Name : device.Name,
                    device.BluetoothAddress,
                    info.Id,
                    device.ConnectionStatus == BluetoothConnectionStatus.Connected));
            }
            catch
            {
                // A single misbehaving device should not break the whole list.
            }
        }

        return results;
    }

    public static bool IsBluetoothRadioOn()
    {
        try
        {
            var radio = Windows.Devices.Radios.Radio.GetRadiosAsync().AsTask().GetAwaiter().GetResult()
                .FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.Bluetooth);
            return radio is not null && radio.State == Windows.Devices.Radios.RadioState.On;
        }
        catch
        {
            return true;
        }
    }
}
