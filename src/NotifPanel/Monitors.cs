using System.Runtime.InteropServices;

namespace NotifPanel;

/// <param name="Id">Stays the same between restarts, unlike "DISPLAY1".</param>
public sealed record MonitorInfo(string Id, string Name, bool IsMain, double Scale, Native.Rect Work)
{
    public string Label => IsMain ? $"{Name} (main)" : Name;
}

/// <summary>Lists the monitors with the names Windows shows, e.g. "24G2W1G3".</summary>
public static partial class Monitors
{
    [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct PathSource { public Luid Adapter; public uint Id, Mode, Status; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PathTarget
    {
        public Luid Adapter;
        public uint Id, Mode, Technology, Rotation, Scaling, RefreshTop, RefreshBottom, ScanLine, Available, Status;
    }
    [StructLayout(LayoutKind.Sequential)] private struct DisplayPath { public PathSource Source; public PathTarget Target; public uint Flags; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] private struct DisplayMode;
    [StructLayout(LayoutKind.Sequential)] private struct Header { public uint Type, Size; public Luid Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        public Header Header;
        public uint Flags, Technology;
        public ushort Maker, Product;
        public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] DisplayMode[] modes, nint topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SourceName name);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref TargetName name);

    public static List<MonitorInfo> All()
    {
        var names = FriendlyNames();
        var found = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(0, 0, (nint handle, nint _, ref Native.Rect _, nint _) =>
        {
            var info = new Native.MonitorInfoEx { Size = Marshal.SizeOf<Native.MonitorInfoEx>() };
            if (!Native.GetMonitorInfo(handle, ref info)) return true;
            var scale = Native.GetDpiForMonitor(handle, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
            var (id, name) = names.GetValueOrDefault(info.Device, (info.Device, info.Device.TrimStart('\\', '.')));
            found.Add(new MonitorInfo(id, name, (info.Flags & 1) != 0, scale, info.Work));
            return true;
        }, 0);
        return found;
    }

    /// <summary>The chosen monitor, or the main one if it's unplugged or none was chosen.</summary>
    public static MonitorInfo Find(string id)
    {
        var all = All();
        return all.Find(m => m.Id == id) ?? all.Find(m => m.IsMain) ?? all[0];
    }

    /// <summary>The monitor the middle of a window is on, or null.</summary>
    public static MonitorInfo? Of(nint window)
    {
        if (window == 0 || !Native.GetWindowRect(window, out var r)) return null;
        int x = (r.Left + r.Right) / 2, y = (r.Top + r.Bottom) / 2;
        return All().Find(m => x >= m.Work.Left && x < m.Work.Right && y >= m.Work.Top && y < m.Work.Bottom);
    }

    /// <summary>A monitor other than the one a window (e.g. a game) is on. With only one monitor, that one.</summary>
    public static MonitorInfo AwayFrom(nint window, string fallbackId)
    {
        var busy = Of(window) ?? Find(fallbackId);
        return All().Find(m => m.Id != busy.Id) ?? busy;
    }

    private static Dictionary<string, (string Id, string Name)> FriendlyNames()
    {
        var result = new Dictionary<string, (string, string)>();
        const uint activeOnly = 2;
        if (GetDisplayConfigBufferSizes(activeOnly, out var pathCount, out var modeCount) != 0) return result;
        var paths = new DisplayPath[pathCount];
        if (QueryDisplayConfig(activeOnly, ref pathCount, paths, ref modeCount, new DisplayMode[modeCount], 0) != 0) return result;
        foreach (var path in paths.Take((int)pathCount))
        {
            var source = new SourceName { Header = new() { Type = 1, Size = (uint)Marshal.SizeOf<SourceName>(), Adapter = path.Source.Adapter, Id = path.Source.Id } };
            var target = new TargetName { Header = new() { Type = 2, Size = (uint)Marshal.SizeOf<TargetName>(), Adapter = path.Target.Adapter, Id = path.Target.Id } };
            if (DisplayConfigGetDeviceInfo(ref source) != 0 || DisplayConfigGetDeviceInfo(ref target) != 0) continue;
            result[source.Device] = (target.Path, string.IsNullOrWhiteSpace(target.Friendly) ? "Built-in screen" : target.Friendly);
        }
        return result;
    }
}
