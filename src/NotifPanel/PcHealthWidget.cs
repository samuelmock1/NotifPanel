using System.IO;
using System.Runtime.InteropServices;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Reads how busy the PC is, from the same places as Task Manager. The processor's temperature isn't here: that needs a driver and admin rights.
/// </summary>
public sealed class PcHealthWidget : IDisposable
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint items);
    [StructLayout(LayoutKind.Sequential)] private struct CounterValue { public uint Status; public double Number; }
    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public CounterValue Value; }
    private const uint AsNumber = 0x200, NoLimit = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory { public uint Size, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory memory);

    // Windows' graphics layer, which knows the temperature for every make of card.
    [StructLayout(LayoutKind.Sequential)] private struct Adapter { public uint Handle, LuidLow, LuidHigh, Sources, Present; }
    [StructLayout(LayoutKind.Sequential)] private struct AdapterList { public uint Count; public nint Items; }
    [StructLayout(LayoutKind.Sequential)] private struct Question { public uint Handle; public int Kind; public nint Data; public uint Size; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Performance { public uint Index; public ulong MemoryHz, MaxMemoryHz, MaxMemoryHzOver, MemoryBytes, BusBytes; public uint FanRpm, Power, Temperature; public byte PowerState; }
    [DllImport("gdi32.dll")] private static extern int D3DKMTEnumAdapters2(ref AdapterList list);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref Question question);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint handle);

    private readonly object _lock = new();
    private nint _query, _cpu, _mhz, _gpu;
    private int _busy;

    /// <summary>Null if the last look hasn't finished, or after being switched off.</summary>
    public async Task<PcReading?> ReadAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return null;
        try { return await Task.Run(Read); }
        finally { _busy = 0; }
    }

    private bool _closed;

    private PcReading? Read()
    {
        lock (_lock)
        {
            if (_closed) return null;
            var first = _query == 0;
            if (first && PdhOpenQuery(null, 0, out _query) == 0)
            {
                if (PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Utility", 0, out _cpu) != 0
                    && PdhAddEnglishCounter(_query, @"\Processor(_Total)\% Processor Time", 0, out _cpu) != 0) _cpu = 0;
                if (PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\Actual Frequency", 0, out _mhz) != 0) _mhz = 0;
                if (PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _gpu) != 0) _gpu = 0;
                PdhCollectQueryData(_query); // These are measured between two looks.
                Thread.Sleep(250);
            }
            if (_query != 0) PdhCollectQueryData(_query);
            var memory = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
            GlobalMemoryStatusEx(ref memory);
            var (free, total) = (0.0, 0.0);
            try { var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!); (free, total) = (disk.AvailableFreeSpace, disk.TotalSize); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return new(One(_cpu), One(_mhz), PcHealth.GpuUse(Engines()), GpuDegrees(), memory.Total - memory.Free, memory.Total, free, total);
        }
    }

    private static double? One(nint counter) =>
        counter != 0 && PdhGetFormattedCounterValue(counter, AsNumber | NoLimit, 0, out var v) == 0 && v.Status <= 1 ? v.Number : null;

    private List<(string, double)> Engines()
    {
        var found = new List<(string, double)>();
        uint size = 0;
        if (_gpu == 0 || PdhGetFormattedCounterArray(_gpu, AsNumber | NoLimit, ref size, out _, 0) != 0x800007D2 || size == 0) return found; // "More room needed" is how it tells the size.
        var room = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_gpu, AsNumber | NoLimit, ref size, out var count, room) != 0) return found;
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(room + i * Marshal.SizeOf<CounterItem>());
                if (item.Value.Status <= 1) found.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Number));
            }
        }
        finally { Marshal.FreeHGlobal(room); }
        return found;
    }

    /// <summary>The hottest card. Those inside a processor often don't say.</summary>
    private static double? GpuDegrees()
    {
        const int Most = 16;
        var (each, size) = (Marshal.SizeOf<Adapter>(), Marshal.SizeOf<Performance>());
        var (room, answer) = (Marshal.AllocHGlobal(Most * each), Marshal.AllocHGlobal(size));
        try
        {
            var list = new AdapterList { Count = Most, Items = room };
            if (D3DKMTEnumAdapters2(ref list) != 0) return null;
            double? hottest = null;
            for (var i = 0; i < list.Count; i++)
            {
                var handle = Marshal.PtrToStructure<Adapter>(room + i * each).Handle;
                Marshal.StructureToPtr(new Performance(), answer, false);
                var question = new Question { Handle = handle, Kind = 62, Data = answer, Size = (uint)size };
                if (D3DKMTQueryAdapterInfo(ref question) == 0 && Marshal.PtrToStructure<Performance>(answer).Temperature / 10.0 is > 0 and < 150 and var degrees)
                    hottest = Math.Max(hottest ?? 0, degrees);
                D3DKMTCloseAdapter(ref handle);
            }
            return hottest;
        }
        finally { Marshal.FreeHGlobal(room); Marshal.FreeHGlobal(answer); }
    }

    public void Dispose()
    {
        // Not on this thread: a look may be under way.
        _ = Task.Run(() => { lock (_lock) { _closed = true; if (_query != 0) PdhCloseQuery(_query); _query = 0; } });
    }
}
