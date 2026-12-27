using System.IO;
using System.Text;
using NotifPanel.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;

namespace NotifPanel;

/// <summary>
/// Sends replies through a paired iPhone's own Messages app, using the Bluetooth services made for cars. Only connects
/// while sending, and only sends what the user typed and sent. Never tries twice, so nothing can arrive twice.
/// </summary>
internal static class IPhoneTexts
{
    private const string Messages = "BB582B40420C11DBB0DE0800200C9A66", Contacts = "796135F0F0C511D809660800200C9A66";
    private const byte Ok = 0xA0;
    /// <summary>Windows sometimes never answers when looking for the phone.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    private const int AddressInUse = unchecked((int)0x80072740);

    /// <returns>Whether the iPhone took it, and what to tell the user.</returns>
    public static async Task<(bool Sent, string Note)> SendAsync(Notice notice, string text)
    {
        var handedOver = false;
        try
        {
            using var service = await FindAsync("1132");
            if (service == null) return (false, "Not sent. Your iPhone isn't connected over Bluetooth.");
            using var phone = new Obex();
            if (await phone.OpenAsync(service, Messages) != Ok || await phone.EnterAsync("telecom") != Ok || await phone.EnterAsync("msg") != Ok)
                return (false, "Not sent. Your iPhone didn't allow it. On the iPhone, check Settings, Bluetooth, the ⓘ next to this PC, Show Notifications.");
            var (number, problem) = await FindNumberAsync(phone, notice);
            if (number == null) return (false, $"Not sent. {problem}");

            handedOver = true;
            // Settings: 0x0B = don't keep a copy only here (off), 0x14 = the text is UTF-8.
            var answer = await phone.PutAsync(Texting.Write(number, text), Obex.Name("outbox"), Obex.Type("x-bt/message"), Obex.Header(0x4C, [0x0B, 1, 0, 0x14, 1, 1]));
            try { await phone.CloseAsync(); } catch (Exception e) when (e is IOException or TimeoutException or System.Runtime.InteropServices.COMException) { }
            return answer == Ok ? (true, $"Sent to {notice.Title}.") : (false, $"Not sent. Your iPhone refused it (code {answer:X2}).");
        }
        catch (Exception e)
        {
            if (handedOver) return (false, "This may have been sent already. Check Messages on your iPhone before sending it again.");
            return (false, e.HResult == AddressInUse
                ? "Not sent. Phone Link is using your iPhone's messages. Close Phone Link, then press Send again."
                : $"Not sent. The Bluetooth connection failed (0x{e.HResult:X8}). Is your iPhone nearby?");
        }
    }

    /// <summary>
    /// Asks whether replying is allowed, without reading or sending anything. After a new pairing the iPhone showed its
    /// Show Notifications switch only once it had been asked.
    /// </summary>
    public static async Task<string> AskAsync()
    {
        try
        {
            using var service = await FindAsync("1132");
            if (service == null) return "Your iPhone wasn't found. Pair it first (steps 1 to 4), and keep it close.";
            using var phone = new Obex();
            if (await phone.OpenAsync(service, Messages) != Ok)
                return "Not allowed yet. Do steps 9 and 10, then ask again.";
            try { await phone.CloseAsync(); } catch (Exception e) when (e is IOException or TimeoutException or System.Runtime.InteropServices.COMException) { }
            return "Allowed. You can reply to texts and iMessages from the panel.";
        }
        catch (Exception e)
        {
            return e.HResult == AddressInUse ? "Phone Link is using your iPhone's messages. Close Phone Link, then ask again." : "Your iPhone didn't answer. Keep it close and unlocked, then ask again.";
        }
    }

    internal static async Task<(string? Number, string Problem)> FindNumberAsync(Obex phone, Notice notice)
    {
        var inbox = await InboxAsync(phone);
        var found = Texting.FindNumber(notice, inbox, []);
        // Several numbers can't be settled by the contact list, but a missing one can.
        if (found.Number != null || inbox.Exists(m => m.Name.Equals(notice.Title.Trim(), StringComparison.CurrentCultureIgnoreCase))) return found;
        return Texting.FindNumber(notice, inbox, await ContactsAsync());
    }

    /// <summary>The newest 200 messages: text (1), time (2), sender's name (4) and number (8).</summary>
    internal static async Task<List<PhoneEntry>> InboxAsync(Obex phone)
    {
        var (code, body, _) = await phone.GetAsync(Obex.Name("inbox"), Obex.Type("x-bt/MAP-msg-listing"), Obex.Header(0x4C, [1, 2, 0, 200, 0x10, 4, 0, 0, 0, 15]));
        return code == Ok ? Texting.ReadInbox(Encoding.UTF8.GetString(body)) : [];
    }

    /// <summary>Names and numbers only.</summary>
    internal static async Task<List<PhoneEntry>> ContactsAsync()
    {
        using var service = await FindAsync("112f");
        if (service == null) return [];
        using var phone = new Obex();
        if (await phone.OpenAsync(service, Contacts) != Ok) return [];
        var (code, body, _) = await phone.GetAsync(Obex.Name("telecom/pb.vcf"), Obex.Type("x-bt/phonebook"),
            Obex.Header(0x4C, [6, 8, 0, 0, 0, 0, 0, 0, 0, 0x87, 7, 1, 1, 4, 2, 0xFF, 0xFF]));
        await phone.CloseAsync();
        return code == Ok ? Texting.ReadContacts(Encoding.UTF8.GetString(body)) : [];
    }

    /// <summary>
    /// The service on the iPhone that is connected now, or else on a paired phone: this link is separate from the one for
    /// notifications, and opens when it is used. Phone Link keeps it open; without Phone Link it is usually closed.
    /// </summary>
    internal static async Task<RfcommDeviceService?> FindAsync(string id)
    {
        var selector = RfcommDeviceService.GetDeviceSelector(RfcommServiceId.FromUuid(new Guid($"0000{id}-0000-1000-8000-00805f9b34fb")));
        RfcommDeviceService? resting = null;
        var phones = 0;
        foreach (var info in await DeviceInformation.FindAllAsync(selector).AsTask().WaitAsync(Patience))
        {
            var service = await RfcommDeviceService.FromIdAsync(info.Id).AsTask().WaitAsync(Patience);
            if (service?.Device is { ConnectionStatus: BluetoothConnectionStatus.Connected })
            {
                resting?.Dispose();
                return service;
            }
            if (service?.Device?.ClassOfDevice.MajorClass == BluetoothMajorClass.Phone && phones++ == 0) resting = service;
            else service?.Dispose();
        }
        // With several phones and none connected, it could be the wrong one.
        if (phones == 1) return resting;
        resting?.Dispose();
        return null;
    }
}
