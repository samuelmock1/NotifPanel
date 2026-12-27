using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Notices a game filling the screen, and remembers it until it closes. It only asks Windows for the program's
/// name, as Task Manager does; it never touches the game itself.
/// </summary>
public sealed class GameDetector
{
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder name, ref uint size);

    private uint _game;
    private string _path = "";

    public bool IsPlaying()
    {
        if (_game != 0)
        {
            if (PathOf(_game) == _path) return true; // Still open, even if you've switched to another window.
            _game = 0;
        }
        var window = Native.GetForegroundWindow();
        if (window == 0 || !FillsMonitor(window)) return false;
        GetWindowThreadProcessId(window, out var process);
        var path = PathOf(process);
        if (path.Length == 0 || !Games.IsGame(path, KnownToWindows())) return false;
        (_game, _path) = (process, path);
        return true;
    }

    private static bool FillsMonitor(nint window)
    {
        var info = new Native.MonitorInfoEx { Size = Marshal.SizeOf<Native.MonitorInfoEx>() };
        return Native.GetWindowRect(window, out var r) && Native.GetMonitorInfo(MonitorFromWindow(window, 2), ref info)
            && r.Left <= info.Monitor.Left && r.Top <= info.Monitor.Top && r.Right >= info.Monitor.Right && r.Bottom >= info.Monitor.Bottom;
    }

    private static string PathOf(uint process)
    {
        const uint nameOnly = 0x1000; // PROCESS_QUERY_LIMITED_INFORMATION
        var handle = OpenProcess(nameOnly, false, process);
        if (handle == 0) return "";
        try
        {
            var name = new StringBuilder(1024);
            var size = (uint)name.Capacity;
            return QueryFullProcessImageName(handle, 0, name, ref size) ? name.ToString() : "";
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>The list the Xbox Game Bar keeps for this user. Read only.</summary>
    internal static List<string> KnownToWindows()
    {
        var found = new List<string>();
        using var games = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        foreach (var id in games?.GetSubKeyNames() ?? [])
        {
            using var game = games!.OpenSubKey(id);
            if (game?.GetValue("MatchedExeFullPath") is string path) found.Add(path);
        }
        return found;
    }
}
