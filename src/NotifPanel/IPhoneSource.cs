using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using NotifPanel.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace NotifPanel;

/// <summary>Reads notifications straight from an already paired iPhone over Bluetooth, without Phone Link's help.</summary>
public sealed class IPhoneSource : INotificationSource
{
    private static readonly Guid Service = new("7905F431-B5CE-4E99-A40F-4B1E122D00D0");
    private static readonly Guid Events = new("9FBF120D-6301-42D9-8C58-25E699A21DBD");
    private static readonly Guid Control = new("69D1D8F3-45E1-49A8-9821-9BBDFDAAD9D9");
    private static readonly Guid Answers = new("22EAC6E9-24D6-4BB5-BE44-B36ACE7C7BFB");
    /// <summary>Between tries. Windows also keeps a standing request open, so this pause misses nothing.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(5);
    /// <summary>Windows sometimes never answers, for example after sleep. Without a limit that would end reconnecting for good.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan SayAfter = TimeSpan.FromSeconds(15);
    /// <summary>How long to look before listing the paired devices again, in case one was added or removed.</summary>
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(1);
    /// <summary>Paired phones that answered, but without offering their notifications.</summary>
    private readonly ConcurrentDictionary<string, bool> _notSharing = [];

    /// <summary>A phone that answered. The connection stays open until this is disposed of.</summary>
    private sealed record Phone(string Id, BluetoothLEDevice Device, GattSession Session) : IDisposable
    {
        public void Dispose() { Session.Dispose(); Device.Dispose(); }
    }

    /// <summary>For testing: which step failed and why. Never has names, addresses or text from the phone.</summary>
    internal Action<string>? Trace { get; set; }
    private string _step = "connecting";

    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, string> _appNames = [];

    public event Action<Notice>? Arrived;
    public event Action<string?>? ProblemChanged;
    /// <summary>The iPhone's battery in percent, or null once it isn't connected.</summary>
    public event Action<int?>? BatteryChanged;

    /// <summary>What the iPhone is playing, or null once it isn't connected.</summary>
    public event Action<PhoneMusic?>? MusicChanged;
    private GattCharacteristic? _musicButtons;

    /// <summary>Counts for testing: events received, and details that couldn't be fetched.</summary>
    public int EventCount, FailedCount;
    /// <summary>Notifications from before connecting that the iPhone sent again.</summary>
    public int ResentCount;

    /// <summary>Whether an iPhone is connected and sending its notifications.</summary>
    public bool IsConnected { get; private set; }

    public void Start() => _ = Task.Run(RunAsync);
    public void Remove(Notice notice) { } // Never changes anything on the phone.
    public void Dispose() => _stop.Cancel();

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            string? problem = null;
            try
            {
                using var phone = await FindAsync();
                // It answered, so a step that fails is worth trying again while the connection is there.
                Exception? failed = null;
                for (var i = 0; phone != null && problem == null && i < 3; i++)
                {
                    if (i > 0) await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token);
                    failed = null;
                    try { if (await UseAsync(phone.Device)) problem = "The iPhone disconnected. Reconnecting…"; }
                    catch (Exception e) when (!_stop.IsCancellationRequested)
                    {
                        failed = e;
                        Trace?.Invoke($"{_step}: 0x{e.HResult:X8} {e.GetType().Name}, phone {phone.Device.ConnectionStatus}");
                    }
                }
                if (phone != null && problem == null)
                {
                    if (failed != null) problem = $"Found your iPhone, but {_step} didn't work (error 0x{failed.HResult:X8}). Trying again…";
                    else _notSharing[phone.Id] = phone.Device.ConnectionStatus == BluetoothConnectionStatus.Connected;
                }
                problem ??= await TroubleAsync();
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception e) { Trace?.Invoke($"looking: 0x{e.HResult:X8} {e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("IPhoneSource"))?.Trim()}"); problem = $"Bluetooth problem (error 0x{e.HResult:X8}). Trying again…"; }
            IsConnected = false;
            BatteryChanged?.Invoke(null);
            MusicChanged?.Invoke(null);
            ProblemChanged?.Invoke(problem);
            try { await Task.Delay(Retry, _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>
    /// Looks for all paired iPhones at the same time and without a break: an iPhone only answers now and then, and an old
    /// pairing that never answers must not use up the time of the right one.
    /// </summary>
    /// <returns>The first one that answers, or null after a while.</returns>
    private async Task<Phone?> FindAsync()
    {
        var paired = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)).AsTask(_stop.Token).WaitAsync(Patience);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        end.CancelAfter(Round);
        var tries = paired.Select(p => WaitForAsync(p.Id, end.Token)).ToList();
        var say = SayTroubleAsync(end.Token);
        Phone? answered = null;
        while (tries.Count > 0 && answered == null)
        {
            var first = await Task.WhenAny(tries);
            tries.Remove(first);
            answered = await first;
        }
        end.Cancel();
        foreach (var other in await Task.WhenAll(tries)) other?.Dispose(); // They let go of the other devices.
        await say; // So it can't speak up after connecting.
        if (_stop.IsCancellationRequested) answered?.Dispose();
        _stop.Token.ThrowIfCancellationRequested();
        return answered;
    }

    private async Task SayTroubleAsync(CancellationToken end)
    {
        try
        {
            await Task.Delay(SayAfter, end);
            var text = await TroubleAsync();
            if (!end.IsCancellationRequested) ProblemChanged?.Invoke(text);
        }
        catch (Exception) { } // Connected meanwhile, or Bluetooth didn't say. The next round tells.
    }

    /// <summary>What is wrong, in plain words. Only looks at what Windows knows; connects to nothing.</summary>
    private async Task<string> TroubleAsync()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask().WaitAsync(Patience);
        var radio = adapter == null ? null : await adapter.GetRadioAsync().AsTask().WaitAsync(Patience);
        var (forData, forSound) = (false, false);
        if (radio?.State == Windows.Devices.Radios.RadioState.On)
        {
            foreach (var p in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)).AsTask().WaitAsync(Patience))
            {
                try
                {
                    using var device = await BluetoothLEDevice.FromIdAsync(p.Id).AsTask().WaitAsync(Patience);
                    forData |= device?.Appearance.Category == BluetoothLEAppearanceCategories.Phone;
                }
                catch (Exception e) { Trace?.Invoke($"kind of device: 0x{e.HResult:X8}"); } // Windows can't say while it is away.
            }
            forSound = (await IPhonePairing.KnownNamesAsync()).Count > 0;
        }
        return PhoneTroubles.Text(PhoneTroubles.Find(radio != null, radio?.State == Windows.Devices.Radios.RadioState.On, forData, forSound, _notSharing.Values.Any(v => v)));
    }

    /// <summary>Keeps trying one device. Null if it didn't answer as an iPhone before the end.</summary>
    private async Task<Phone?> WaitForAsync(string id, CancellationToken end)
    {
        BluetoothLEDevice? device = null;
        GattSession? session = null;
        Phone? found = null;
        async Task HoldAsync()
        {
            if (session != null) return;
            session = await GattSession.FromDeviceIdAsync(device!.BluetoothDeviceId).AsTask(end).WaitAsync(Patience, end);
            session.MaintainConnection = true;
        }
        try
        {
            var asked = false;
            while (true)
            {
                try
                {
                    device ??= await BluetoothLEDevice.FromIdAsync(id).AsTask(end).WaitAsync(Patience, end);
                    if (device == null) return null;
                    // Windows then connects as soon as it hears the phone. Not for mice and the like: it would keep them awake.
                    var category = device.Appearance.Category;
                    var isMarked = category == BluetoothLEAppearanceCategories.Phone;
                    var isOther = !isMarked && category != BluetoothLEAppearanceCategories.Uncategorized;
                    if (isMarked) await HoldAsync();
                    // Phones first: some PCs can only connect to one device at a time.
                    if (isOther && !asked) await Task.Delay(TimeSpan.FromSeconds(10), end);
                    asked = true;
                    var answer = await device.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached).AsTask(end).WaitAsync(Patience, end);
                    var isPhone = answer.Status == GattCommunicationStatus.Success && answer.Services.Count > 0;
                    foreach (var service in answer.Services) service.Dispose();
                    // A phone that answers without this service has the switch off. One that doesn't answer is out of reach.
                    _notSharing[id] = !isPhone && isMarked && answer.Status == GattCommunicationStatus.Success;
                    if (isPhone)
                    {
                        // Kept open from here on. Letting go and connecting again can fail.
                        await HoldAsync();
                        return found = new(id, device, session!);
                    }
                    if (isOther && answer.Status == GattCommunicationStatus.Success) await Task.Delay(Timeout.Infinite, end); // Something else, like a mouse: leave it alone.
                }
                catch (Exception e) when (!end.IsCancellationRequested) { Trace?.Invoke($"waiting: 0x{e.HResult:X8} {e.GetType().Name}"); } // Bluetooth is off or busy; try again.
                await Task.Delay(Retry, end);
            }
        }
        catch (Exception) when (end.IsCancellationRequested) { return null; }
        finally { if (found == null) { session?.Dispose(); device?.Dispose(); } }
    }

    /// <summary>Press play or pause, next or previous on the iPhone.</summary>
    public async Task PressAsync(MusicButton button)
    {
        if (_musicButtons is not { } buttons) return;
        byte number = button switch { MusicButton.Next => 3, MusicButton.Previous => 4, _ => 2 };
        try { await buttons.WriteValueAsync(new[] { number }.AsBuffer()); }
        catch (Exception) { } // It disconnected or that button isn't available now.
    }

    /// <summary>Follows the iPhone's music (Apple Media Service). Everything else works without it.</summary>
    /// <returns>Keep these for as long as changes are wanted, then dispose of the service.</returns>
    private async Task<(GattDeviceService? Service, GattCharacteristic? Level)> WatchMusicAsync(BluetoothLEDevice device)
    {
        GattDeviceService? service = null;
        GattCharacteristic? updates = null;
        try
        {
            service = (await device.GetGattServicesForUuidAsync(new Guid("89D3502B-0F36-433A-8EF4-C502AD55F8DC"))).Services.FirstOrDefault();
            if (service == null) return default;
            await service.OpenAsync(GattSharingMode.SharedReadAndWrite);
            updates = (await service.GetCharacteristicsForUuidAsync(new Guid("2F7CABCE-808D-411F-9A0C-BB92BA96C102"))).Characteristics.FirstOrDefault();
            if (updates == null) return (service, null);
            var now = new PhoneMusic("", "", false);
            var one = new Lock();
            updates.ValueChanged += (_, e) =>
            {
                lock (one) if (Ancs.ReadMusic(e.CharacteristicValue.ToArray()) is { } u)
                {
                    now = u.Item switch
                    {
                        MusicItem.Playing => now with { Playing = u.Text.StartsWith('1') },
                        MusicItem.Artist => now with { Artist = u.Text },
                        _ => now with { Title = u.Text }
                    };
                    MusicChanged?.Invoke(now);
                }
            };
            await updates.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
            await updates.WriteValueAsync(new byte[] { 0, 1 }.AsBuffer()); // Player: playing or paused.
            await updates.WriteValueAsync(new byte[] { 2, 0, 2 }.AsBuffer()); // Track: artist and title.
            _musicButtons = (await service.GetCharacteristicsForUuidAsync(new Guid("9B3C81D8-57B1-4A8A-B8DF-0E56F7CA51C2"))).Characteristics.FirstOrDefault();
        }
        catch (Exception) when (!_stop.IsCancellationRequested) { }
        return (service, updates);
    }

    /// <summary>Reads the battery now and whenever the iPhone says it changed. Notifications work without it.</summary>
    /// <returns>Keep these for as long as changes are wanted, then dispose of the service.</returns>
    private async Task<(GattDeviceService? Service, GattCharacteristic? Level)> WatchBatteryAsync(BluetoothLEDevice device)
    {
        GattDeviceService? service = null;
        GattCharacteristic? level = null;
        try
        {
            service = (await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery)).Services.FirstOrDefault();
            if (service == null) return default;
            level = (await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel)).Characteristics.FirstOrDefault();
            if (level == null) return (service, null);
            void Tell(Windows.Storage.Streams.IBuffer value) { if (value.Length > 0) BatteryChanged?.Invoke(Math.Min((int)value.GetByte(0), 100)); }
            level.ValueChanged += (_, e) => Tell(e.CharacteristicValue);
            var now = await level.ReadValueAsync(BluetoothCacheMode.Uncached);
            if (now.Status == GattCommunicationStatus.Success) Tell(now.Value);
            await level.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
        }
        catch (Exception) when (!_stop.IsCancellationRequested) { }
        return (service, level);
    }

    /// <summary>Listens to one device until it disconnects. False if it isn't a reachable iPhone.</summary>
    private async Task<bool> UseAsync(BluetoothLEDevice device)
    {
        _step = "asking for notifications";
        var services = await device.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached).AsTask().WaitAsync(Patience);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0) return false;
        using var service = services.Services[0];
        _step = "opening notifications";
        await service.OpenAsync(GattSharingMode.SharedReadAndWrite).AsTask().WaitAsync(Patience);
        var all = (await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask().WaitAsync(Patience)).Characteristics;
        var events = all.FirstOrDefault(c => c.Uuid == Events);
        var control = all.FirstOrDefault(c => c.Uuid == Control);
        var answers = all.FirstOrDefault(c => c.Uuid == Answers);
        if (events == null || control == null || answers == null) return false;

        using var gone = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        void Changed(BluetoothLEDevice d, object _)
        {
            if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) try { gone.Cancel(); } catch (ObjectDisposedException) { }
        }
        var queue = Channel.CreateUnbounded<AncsEvent>();
        var pieces = Channel.CreateUnbounded<byte[]>();
        void OnEvent(GattCharacteristic _, GattValueChangedEventArgs e)
        {
            if (Ancs.ParseEvent(e.CharacteristicValue.ToArray()) is not { } parsed) return;
            Interlocked.Increment(ref EventCount);
            if (parsed.AlreadyThere) Interlocked.Increment(ref ResentCount);
            if (parsed.Kind != AncsEventKind.Removed) queue.Writer.TryWrite(parsed);
        }
        void OnAnswer(GattCharacteristic _, GattValueChangedEventArgs e) => pieces.Writer.TryWrite(e.CharacteristicValue.ToArray());

        Task<(GattDeviceService? Service, GattCharacteristic? Level)>? battery = null, music = null;
        device.ConnectionStatusChanged += Changed;
        answers.ValueChanged += OnAnswer;
        events.ValueChanged += OnEvent;
        try
        {
            // Answers first, so none is missed once events start.
            const GattClientCharacteristicConfigurationDescriptorValue notify = GattClientCharacteristicConfigurationDescriptorValue.Notify;
            _step = "signing up for notifications";
            // Off and on again: a fresh sign-up makes the iPhone resend what is still in its notification centre.
            await events.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None).AsTask().WaitAsync(Patience);
            if (await answers.WriteClientCharacteristicConfigurationDescriptorAsync(notify).AsTask().WaitAsync(Patience) != GattCommunicationStatus.Success ||
                await events.WriteClientCharacteristicConfigurationDescriptorAsync(notify).AsTask().WaitAsync(Patience) != GattCommunicationStatus.Success) return false;
            if (device.ConnectionStatus == BluetoothConnectionStatus.Disconnected) return true; // It left during the steps above.
            IsConnected = true;
            ProblemChanged?.Invoke(null);
            battery = WatchBatteryAsync(device); // Not waited for, so it can't hold up notifications.
            music = WatchMusicAsync(device);

            async Task<Dictionary<byte, string>?> Ask(byte[] request, byte[] header, byte[] wanted)
            {
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    while (pieces.Reader.TryRead(out _)) { }
                    var answer = new AncsAnswer(header, wanted);
                    var sent = await control.WriteValueWithResultAsync(request.AsBuffer(), GattWriteOption.WriteWithResponse);
                    if (sent.Status == GattCommunicationStatus.ProtocolError) return null; // Already gone from the phone.
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(gone.Token);
                    limit.CancelAfter(TimeSpan.FromSeconds(3));
                    try
                    {
                        while (true)
                            if (answer.Add(await pieces.Reader.ReadAsync(limit.Token)) is { } done) return done;
                    }
                    catch (OperationCanceledException) when (!gone.IsCancellationRequested) { }
                }
                return null;
            }

            await foreach (var e in queue.Reader.ReadAllAsync(gone.Token))
            {
                var details = await Ask(Ancs.DetailsRequest(e.Uid), Ancs.DetailsHeader(e.Uid), Ancs.Wanted);
                if (details == null) { Interlocked.Increment(ref FailedCount); continue; }
                var app = details[Ancs.AppId];
                if (!_appNames.TryGetValue(app, out var name))
                {
                    var answer = await Ask(Ancs.AppNameRequest(app), Ancs.AppNameHeader(app), [0]);
                    name = answer?[0] is { Length: > 0 } known ? known : app.Split('.')[^1];
                    if (answer != null) _appNames[app] = name;
                }
                Arrived?.Invoke(Ancs.ToNotice(details, name, e.AlreadyThere, DateTimeOffset.Now));
            }
        }
        catch (OperationCanceledException) when (gone.IsCancellationRequested) { }
        finally
        {
            device.ConnectionStatusChanged -= Changed;
            answers.ValueChanged -= OnAnswer;
            events.ValueChanged -= OnEvent;
            _musicButtons = null;
            foreach (var watch in new[] { battery, music })
                if (watch != null) _ = watch.ContinueWith(b => b.Result.Service?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }
        return true;
    }
}
