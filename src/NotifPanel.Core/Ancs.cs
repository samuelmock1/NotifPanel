using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace NotifPanel.Core;

public enum AncsEventKind : byte { Added, Modified, Removed }

/// <summary>One message from the iPhone saying that a notification appeared, changed or went away.</summary>
public readonly record struct AncsEvent(AncsEventKind Kind, bool AlreadyThere, uint Uid);

/// <summary>
/// The message format of Apple's published "Apple Notification Center Service", which iPhones offer to paired
/// Bluetooth devices. Only reads: the service's accept and decline actions are deliberately left out.
/// </summary>
public static class Ancs
{
    public const byte AppId = 0, Title = 1, Subtitle = 2, Message = 3, Date = 5;
    public static readonly byte[] Wanted = [AppId, Title, Subtitle, Message, Date];

    public static AncsEvent? ParseEvent(ReadOnlySpan<byte> data) =>
        data.Length < 8 || data[0] > 2 ? null
            : new((AncsEventKind)data[0], (data[1] & 4) != 0, BinaryPrimitives.ReadUInt32LittleEndian(data[4..]));

    /// <summary>Asks for a notification's app, title, subtitle, message and date.</summary>
    public static byte[] DetailsRequest(uint uid) =>
        [.. DetailsHeader(uid), AppId, Title, 255, 0, Subtitle, 255, 0, Message, 0, 4, Date];

    public static byte[] DetailsHeader(uint uid)
    {
        var header = new byte[5];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(1), uid);
        return header;
    }

    /// <summary>One update from the iPhone's music service: which part of the player or song, flags, then text.</summary>
    public static (MusicItem Item, string Text)? ReadMusic(byte[] b) => b.Length < 3 ? null : (b[0], b[1]) switch
    {
        (0, 1) => (MusicItem.Playing, Encoding.UTF8.GetString(b, 3, b.Length - 3)),
        (2, 0) => (MusicItem.Artist, Encoding.UTF8.GetString(b, 3, b.Length - 3)),
        (2, 2) => (MusicItem.Title, Encoding.UTF8.GetString(b, 3, b.Length - 3)),
        _ => null
    };

    /// <summary>Asks for an app's display name, e.g. "Instagram" for com.burbn.instagram.</summary>
    public static byte[] AppNameRequest(string appId) => [.. AppNameHeader(appId), 0];
    public static byte[] AppNameHeader(string appId) => [1, .. Encoding.UTF8.GetBytes(appId), 0];

    public static Notice ToNotice(IReadOnlyDictionary<byte, string> d, string appName, bool backlog, DateTimeOffset now)
    {
        string Get(byte id) => d.GetValueOrDefault(id, "").Trim();
        var time = DateTime.TryParseExact(Get(Date), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal, out var t) ? new DateTimeOffset(t) : now;
        return new Notice
        {
            // The iPhone's own numbers change when it reconnects, so use what stays the same (lengths, never the text).
            Key = $"ios-{Get(AppId)}-{time.UtcTicks}-{Get(Title).Length}-{Get(Message).Length}",
            SourceApp = NoticeParser.IPhone, App = appName, Title = Get(Title), Subtitle = Get(Subtitle), Text = Get(Message),
            Parts = [Get(Title), Get(Subtitle), Get(Message)], Time = time, IsBacklog = backlog
        };
    }
}

/// <summary>
/// Joins the pieces of one answer. Phone Link shares the same connection, so its answers can show up here too;
/// anything that isn't the answer being waited for is skipped.
/// </summary>
public sealed class AncsAnswer(byte[] header, byte[] wanted)
{
    private readonly List<byte> _data = [];

    /// <summary>Returns the values once every wanted one has arrived, otherwise null.</summary>
    public Dictionary<byte, string>? Add(byte[] piece)
    {
        if (piece.AsSpan().StartsWith(header)) _data.Clear();
        else if (_data.Count == 0) return null;
        _data.AddRange(piece);

        var found = new Dictionary<byte, string>();
        var bytes = _data.ToArray();
        var i = header.Length;
        while (i + 3 <= bytes.Length)
        {
            var id = bytes[i];
            var length = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 1));
            if (id > 7) { _data.Clear(); return null; } // Someone else's data got mixed in; the request is repeated.
            if (i + 3 + length > bytes.Length) return null;
            found[id] = Encoding.UTF8.GetString(bytes, i + 3, length);
            i += 3 + length;
            if (Array.TrueForAll(wanted, found.ContainsKey)) return found;
        }
        return null;
    }
}

public enum MusicItem { Playing, Artist, Title }
