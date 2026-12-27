using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace NotifPanel;

/// <summary>Direct calls into Windows, kept in one place.</summary>
public static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MonitorInfoEx
    {
        public int Size; public Rect Monitor; public Rect Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    public delegate bool MonitorCallback(nint monitor, nint dc, ref Rect rect, nint data);
    public delegate nint HookCallback(int code, nint wParam, nint lParam);

    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(nint monitor, ref MonitorInfoEx info);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookEx(int type, HookCallback callback, nint module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    /// <summary>A position no monitor covers.</summary>
    public const int FarAway = -20000;

    /// <summary>Show a window off-screen without taking the keyboard. For picture tests.</summary>
    public static void ShowQuietly(Window window)
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = FarAway;
        MakeToolWindow(window, neverFocus: true);
        window.Show();
    }

    /// <summary>Place a window using real screen pixels, on top, without taking focus.</summary>
    public static void Place(Window window, int x, int y, int width, int height)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        const uint noActivate = 0x10;
        // Twice: moving to a monitor with different scaling makes Windows resize the window after the first call.
        SetWindowPos(handle, -1, x, y, width, height, noActivate);
        SetWindowPos(handle, -1, x, y, width, height, noActivate);
    }

    /// <summary>Keep a window out of Alt+Tab, and optionally never let it take the keyboard.</summary>
    public static void MakeToolWindow(Window window, bool neverFocus)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        nint style = GetWindowLongPtr(handle, -20) | 0x80;
        if (neverFocus) style |= 0x08000000;
        SetWindowLongPtr(handle, -20, style);
    }

    /// <summary>Let a window take the keyboard, or stop it from doing so.</summary>
    public static void SetNeverFocus(Window window, bool never)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var style = GetWindowLongPtr(handle, -20);
        SetWindowLongPtr(handle, -20, never ? style | 0x08000000 : style & ~(nint)0x08000000);
    }

    /// <summary>Let clicks go straight through a window, or not.</summary>
    public static void SetClickThrough(Window window, bool through)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var style = GetWindowLongPtr(handle, -20);
        SetWindowLongPtr(handle, -20, through ? style | 0x20 : style & ~(nint)0x20);
    }

    [StructLayout(LayoutKind.Sequential)] public struct Spot { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot spot);
    /// <summary>Where the mouse is, in real screen pixels.</summary>
    public static Spot MousePlace() => GetCursorPos(out var spot) ? spot : default;

    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);


    /// <summary>Time since any key press or mouse movement. For testing.</summary>
    public static long IdleMilliseconds()
    {
        var info = new LastInput { Size = 8 };
        GetLastInputInfo(ref info);
        return unchecked((uint)Environment.TickCount - info.Time);
    }

    /// <summary>Bring a window to the front, even when Windows would rather only flash it.</summary>
    public static void BringToFront(Window window)
    {
        window.Activate();
        var handle = new WindowInteropHelper(window).Handle;
        if (GetForegroundWindow() == handle) return;
        // Windows lets a program come to the front when its own hotkey is pressed. So claim a key that no keyboard has,
        // press it, and finish when Windows reports it. The game never sees the key.
        var source = HwndSource.FromHwnd(handle);
        source.RemoveHook(WhenFrontKey);
        source.AddHook(WhenFrontKey);
        RegisterHotKey(handle, FrontKeyId, 0, 0xE8);
        keybd_event(0xE8, 0, 0, 0);
        keybd_event(0xE8, 0, 2, 0);
    }

    private const int FrontKeyId = 0x4E50;

    private static nint WhenFrontKey(nint handle, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x312 || wParam != FrontKeyId) return 0;
        handled = true;
        UnregisterHotKey(handle, FrontKeyId);
        if (HwndSource.FromHwnd(handle)?.RootVisual is not Window { IsVisible: true } window) return 0;
        SetForegroundWindow(handle);
        window.Activate();
        return 0;
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int size);

    public static string ClassOf(nint window)
    {
        var kind = new System.Text.StringBuilder(200);
        GetClassName(window, kind, 200);
        return kind.ToString();
    }

    public static int ProcessOf(nint window)
    {
        GetWindowThreadProcessId(window, out var process);
        return (int)process;
    }

    /// <summary>For tests: hide or show a window the way Windows does with the Start menu.</summary>
    /// <summary>Not hidden by Windows. Start is "visible" even while closed.</summary>
    public static bool IsShowing(nint window) => IsWindowVisible(window) && DwmGetWindowAttribute(window, 14, out var hidden, sizeof(int)) == 0 && hidden == 0;
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    public static void Cloak(Window window, bool hidden)
    {
        var on = hidden ? 1 : 0;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).EnsureHandle(), 13, ref on, sizeof(int));
    }

    /// <summary>For tests: the title and kind of one of this app's own windows.</summary>
    public static string Describe(nint window)
    {
        var kind = new System.Text.StringBuilder(200);
        GetClassName(window, kind, 200);
        var title = HwndSource.FromHwnd(window)?.RootVisual is Window w ? w.Title : "?";
        return $"'{title}' {kind.ToString().Split(';')[0]}";
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);

    /// <summary>
    /// WPF makes an invisible window as the app starts, and Windows may give it the keyboard a moment later, which would
    /// leave a game or other program without it. For the first two seconds, this gives it straight back.
    /// </summary>
    /// <param name="before">The window in front when the program began.</param>
    /// <returns>How many times it had to.</returns>
    public static async Task<int> GiveKeyboardBackAsync(nint before)
    {
        var times = 0;
        for (var end = Environment.TickCount64 + 2000; before != 0 && Environment.TickCount64 < end; await Task.Delay(10).ConfigureAwait(false))
        {
            var front = GetForegroundWindow();
            if (front == 0 || OtherWindowInFront() != 0 || IsWindowVisible(front)) continue;
            SetForegroundWindow(before);
            times++;
        }
        return times;
    }

    /// <summary>The window being used right now, or 0 if it's one of ours.</summary>
    public static nint OtherWindowInFront()
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId ? 0 : window;
    }

    /// <summary>Dark or light, to match the theme.</summary>
    /// <param name="colour">Exactly this colour, where Windows can (Windows 11).</param>
    public static void MatchTitleBar(Window window, System.Windows.Media.Color? colour = null)
    {
        if (colour is { } c)
        {
            var mixed = c.R | c.G << 8 | c.B << 16;
            _ = DwmSetWindowAttribute(new WindowInteropHelper(window).EnsureHandle(), 35, ref mixed, sizeof(int));
        }
        var on = Themes.Now.Light ? 0 : 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).EnsureHandle(), 20, ref on, sizeof(int));
    }
}
