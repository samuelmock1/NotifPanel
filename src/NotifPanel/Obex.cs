using System.Buffers.Binary;
using System.IO;
using System.Text;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace NotifPanel;

/// <summary>The request-and-answer language Bluetooth uses for messages and contacts (OBEX).</summary>
internal sealed class Obex : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private readonly StreamSocket _socket = new();
    private DataReader? _reader;
    private DataWriter? _writer;
    private byte[] _connection = [];
    private int _largest = 255;

    public static byte[] Header(byte id, byte[] value)
    {
        var b = new byte[value.Length + 3];
        b[0] = id;
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(1), (ushort)b.Length);
        value.CopyTo(b, 3);
        return b;
    }
    public static byte[] Name(string s) => Header(0x01, s.Length == 0 ? [] : Encoding.BigEndianUnicode.GetBytes(s + "\0"));
    public static byte[] Type(string s) => Header(0x42, Encoding.ASCII.GetBytes(s + "\0"));

    public async Task<byte> OpenAsync(RfcommDeviceService service, string target)
    {
        await _socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName, SocketProtectionLevel.BluetoothEncryptionWithAuthentication).AsTask().WaitAsync(Patience);
        (_reader, _writer) = (new DataReader(_socket.InputStream), new DataWriter(_socket.OutputStream));
        var (code, data) = await AskAsync(0x80, [0x10, 0, 0x10, 0, .. Header(0x46, Convert.FromHexString(target))]);
        if (data.Length >= 4) _largest = Math.Clamp((int)BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(2)), 255, 4096);
        if (code == 0xA0) _connection = Headers(data[4..]).Where(h => h.Id == 0xCB).Select(h => (byte[])[0xCB, .. h.Value]).FirstOrDefault() ?? [];
        return code;
    }

    public async Task<byte> EnterAsync(string folder) => (await AskAsync(0x85, [2, 0, .. _connection, .. Name(folder)])).Code;

    public async Task<(byte Code, byte[] Body, byte[] Params)> GetAsync(params byte[][] headers)
    {
        var body = new List<byte>(); var extra = new List<byte>();
        var (code, data) = await AskAsync(0x83, [.. _connection, .. headers.SelectMany(h => h)]);
        while (true)
        {
            foreach (var (id, value) in Headers(data)) if (id is 0x48 or 0x49) body.AddRange(value); else if (id == 0x4C) extra.AddRange(value);
            if (code != 0x90) return (code, body.ToArray(), extra.ToArray());
            (code, data) = await AskAsync(0x83, _connection);
        }
    }

    /// <summary>Hands something over, in pieces if it is long. 0xA0 means it was accepted.</summary>
    public async Task<byte> PutAsync(byte[] body, params byte[][] headers)
    {
        byte[] first = [.. _connection, .. headers.SelectMany(h => h)];
        var sent = 0;
        while (true)
        {
            var room = Math.Min(_largest - first.Length - 6, body.Length - sent);
            var last = sent + room == body.Length;
            var (code, _) = await AskAsync((byte)(last ? 0x82 : 0x02), [.. first, .. Header((byte)(last ? 0x49 : 0x48), body[sent..(sent + room)])]);
            sent += room;
            if (last || code != 0x90) return code;
            first = _connection;
        }
    }

    public Task CloseAsync() => AskAsync(0x81, _connection);

    private static IEnumerable<(byte Id, byte[] Value)> Headers(byte[] d)
    {
        for (var i = 0; i < d.Length;)
        {
            var length = (d[i] >> 6) switch { 2 => 2, 3 => 5, _ => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(i + 1)) };
            yield return (d[i], d[(i + (d[i] >> 6 >= 2 ? 1 : 3))..(i + length)]);
            i += length;
        }
    }

    private async Task<(byte Code, byte[] Data)> AskAsync(byte op, byte[] body)
    {
        var packet = new byte[body.Length + 3];
        packet[0] = op;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), (ushort)packet.Length);
        body.CopyTo(packet, 3);
        _writer!.WriteBytes(packet);
        await _writer.StoreAsync().AsTask().WaitAsync(Patience);
        var head = await ReadAsync(3);
        return (head[0], await ReadAsync(BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(1)) - 3));
    }

    private async Task<byte[]> ReadAsync(int count)
    {
        if (count == 0) return [];
        if (await _reader!.LoadAsync((uint)count).AsTask().WaitAsync(Patience) < count) throw new IOException("The iPhone closed the connection.");
        var b = new byte[count];
        _reader.ReadBytes(b);
        return b;
    }

    public void Dispose() { _reader?.Dispose(); _writer?.Dispose(); _socket.Dispose(); }
}
