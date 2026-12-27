using System.Text;
using NotifPanel.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using System.Runtime.InteropServices.WindowsRuntime;

namespace NotifPanel;

/// <summary>
/// Pairs the iPhone over Bluetooth LE, which carries its notifications. Windows' own settings sometimes pair it for sound
/// only, and then the iPhone doesn't offer "Share System Notifications". Only runs when the user presses the button.
/// </summary>
internal static class IPhonePairing
{
    private const ushort Apple = 0x004C;
    private static readonly TimeSpan Listen = TimeSpan.FromSeconds(8), Patience = TimeSpan.FromSeconds(12);

    /// <param name="tell">Progress, in plain words.</param>
    /// <param name="sameCode">Asks whether the iPhone shows this code.</param>
    /// <param name="onlyLook">For testing: stop before pairing.</param>
    /// <returns>Whether it is paired now, and what to tell the user.</returns>
    public static async Task<(bool Done, string Text)> RunAsync(Action<string> tell, Func<string, Task<bool>> sameCode, bool onlyLook = false)
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter == null) return (false, PhoneTroubles.Text(PhoneTrouble.NoBluetooth));
        if (!adapter.IsLowEnergySupported) return (false, "This PC's Bluetooth is too old for this: it has no Bluetooth LE, which carries the notifications.");
        if ((await adapter.GetRadioAsync())?.State != Windows.Devices.Radios.RadioState.On) return (false, PhoneTroubles.Text(PhoneTrouble.BluetoothOff));

        tell("Looking for your iPhone. Keep it unlocked, on its Bluetooth screen, right beside the PC…");
        var known = await KnownNamesAsync();
        var heard = await ListenAsync();
        var devices = new Dictionary<ulong, BluetoothLEDevice>();
        try
        {
            var found = new List<NearbyPhone>();
            foreach (var (address, strength, type) in heard.Where(h => h.Strength > PhoneChoice.Near).Take(8))
            {
                try
                {
                    var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address, type).AsTask().WaitAsync(Patience);
                    if (device == null) continue;
                    devices[address] = device;
                    var name = await ReadAsync(device, GattServiceUuids.GenericAccess, GattCharacteristicUuids.GapDeviceName);
                    var model = await ReadAsync(device, GattServiceUuids.DeviceInformation, GattCharacteristicUuids.ModelNumberString);
                    found.Add(new(address, strength, model?.StartsWith("iPhone") == true, name != null && known.Contains(name), device.DeviceInformation.Pairing.IsPaired));
                    if (found[^1].IsKnown) break;
                }
                catch (Exception) { } // It went away or doesn't let us look. Try the next one.
            }
            if (PhoneChoice.Best(found) is not { } best)
                return (false, "Didn't find an iPhone. Unlock it, open Settings, Bluetooth on it, hold it beside the PC and try again.");
            if (best.IsPaired)
                return (false, "This part is paired already. On the iPhone, tap the i beside this PC and turn on Share System Notifications. Not there? Remove the iPhone from this PC's Bluetooth list, choose Forget This Device on the iPhone, then press Finish pairing again.");

            if (onlyLook) return (false, $"Would pair: known {best.IsKnown}, iPhone {best.IsIPhone}");

            tell("Found it. Your iPhone now asks to pair: accept it there.");
            var pairing = devices[best.Address].DeviceInformation.Pairing.Custom;
            var refused = false;
            async void Asked(DeviceInformationCustomPairing _, DevicePairingRequestedEventArgs e)
            {
                using var wait = e.GetDeferral();
                try
                {
                    // Without a code only the iPhone asks, and its owner has to accept there.
                    if (e.PairingKind != DevicePairingKinds.ConfirmPinMatch || await sameCode(e.Pin)) e.Accept();
                    else refused = true;
                }
                catch (Exception) { refused = true; }
            }
            pairing.PairingRequested += Asked;
            try
            {
                var result = await pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch, DevicePairingProtectionLevel.EncryptionAndAuthentication);
                if (result.Status == DevicePairingResultStatus.ProtectionLevelCouldNotBeMet)
                    result = await pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch, DevicePairingProtectionLevel.Encryption);
                return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired
                    ? (true, "Paired. Now close Settings on the iPhone and open it again, go to Bluetooth, tap the i beside this PC and turn on Share System Notifications.")
                    : (false, refused ? "Not paired, because the codes weren't the same."
                        : $"The iPhone didn't pair ({result.Status}). Choose Forget This Device for this PC on the iPhone, turn its Bluetooth off and on, and try again.");
            }
            finally { pairing.PairingRequested -= Asked; }
        }
        finally { foreach (var d in devices.Values) d.Dispose(); }
    }

    /// <summary>Names of phones that are paired for sound, to recognise the right iPhone.</summary>
    public static async Task<HashSet<string>> KnownNamesAsync()
    {
        // The list itself says what kind of device it is. Asking the device itself fails now and then.
        const string kind = "System.Devices.Aep.Bluetooth.Cod.Major";
        var found = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true), [kind]).AsTask().WaitAsync(Patience);
        return [.. found.Where(f => f.Properties.TryGetValue(kind, out var k) && k != null && Convert.ToInt32(k) == (int)BluetoothMajorClass.Phone).Select(f => f.Name)];
    }

    /// <summary>Apple devices that can be connected to, the closest first.</summary>
    private static async Task<List<(ulong Address, int Strength, BluetoothAddressType Type)>> ListenAsync()
    {
        var heard = new Dictionary<ulong, (int Strength, BluetoothAddressType Type)>();
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += (_, e) =>
        {
            if (!e.IsConnectable || !e.Advertisement.ManufacturerData.Any(m => m.CompanyId == Apple)) return;
            lock (heard) heard[e.BluetoothAddress] = (heard.TryGetValue(e.BluetoothAddress, out var h) ? Math.Max(h.Strength, e.RawSignalStrengthInDBm) : e.RawSignalStrengthInDBm, e.BluetoothAddressType);
        };
        watcher.Start();
        await Task.Delay(Listen);
        watcher.Stop();
        lock (heard) return [.. heard.Select(h => (h.Key, h.Value.Strength, h.Value.Type)).OrderByDescending(h => h.Strength)];
    }

    private static async Task<string?> ReadAsync(BluetoothLEDevice device, Guid service, Guid what)
    {
        var services = await device.GetGattServicesForUuidAsync(service, BluetoothCacheMode.Uncached).AsTask().WaitAsync(Patience);
        try
        {
            if (services.Services.FirstOrDefault() is not { } one) return null;
            var parts = await one.GetCharacteristicsForUuidAsync(what, BluetoothCacheMode.Uncached).AsTask().WaitAsync(Patience);
            if (parts.Characteristics.FirstOrDefault() is not { } part) return null;
            var value = await part.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask().WaitAsync(Patience);
            return value.Status == GattCommunicationStatus.Success ? Encoding.UTF8.GetString(value.Value.ToArray()) : null;
        }
        finally { foreach (var s in services.Services) s.Dispose(); }
    }
}
