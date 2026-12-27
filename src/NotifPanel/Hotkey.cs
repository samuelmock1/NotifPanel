using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NotifPanel;

/// <summary>A key with optional Ctrl/Alt/Shift/Win, saved as text such as "Ctrl+Alt+N".</summary>
public readonly record struct KeyCombo(ModifierKeys Modifiers, Key Key)
{
    public static readonly KeyCombo Default = new(ModifierKeys.None, Key.F12);

    public static KeyCombo Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !Enum.TryParse<Key>(parts[^1], true, out var key) || key == Key.None) return Default;
        var modifiers = ModifierKeys.None;
        foreach (var p in parts[..^1])
            modifiers |= p.ToLowerInvariant() switch
            {
                "ctrl" => ModifierKeys.Control, "alt" => ModifierKeys.Alt,
                "shift" => ModifierKeys.Shift, "win" => ModifierKeys.Windows, _ => ModifierKeys.None
            };
        return new(modifiers, key);
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }
}

/// <summary>
/// Notices the hotkey whichever program is in front. Uses Windows' normal hotkey service and, only if that
/// refuses (it reserves F12 on many PCs), watches the keyboard for that one key instead.
/// </summary>
public sealed class HotkeyListener : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private readonly HwndSource _window = new(new HwndSourceParameters("NotifPanel hotkey") { ParentWindow = -3 });
    private readonly Native.HookCallback _callback;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private nint _hook;
    private bool _registered, _held;
    private KeyCombo _combo;

    public event Action? Pressed;
    /// <summary>Windows+N, which normally opens Windows' own notifications.</summary>
    public event Action? NotificationsPressed;
    private bool _takeWinN, _heldN;

    /// <summary>How the key is being watched, for the settings page.</summary>
    public string Status { get; private set; } = "";

    public HotkeyListener()
    {
        _callback = OnKey; // Kept in a field so it isn't thrown away while Windows still uses it.
        _window.AddHook(OnMessage);
    }

    public void Start(KeyCombo combo, bool takeWinN = false)
    {
        Stop();
        (_combo, _takeWinN) = (combo, takeWinN);
        // Windows keeps Windows+N for itself, so it can only be noticed by watching the keyboard for that one key.
        if (takeWinN) _hook = Native.SetWindowsHookEx(13, _callback, Native.GetModuleHandle(null), 0);
        const uint noRepeat = 0x4000;
        _registered = Native.RegisterHotKey(_window.Handle, 1, (uint)combo.Modifiers | noRepeat, (uint)KeyInterop.VirtualKeyFromKey(combo.Key));
        if (_registered) { Status = $"{combo} is ready."; return; }

        var error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
        if (_hook == 0) _hook = Native.SetWindowsHookEx(13, _callback, Native.GetModuleHandle(null), 0);
        Status = _hook != 0
            ? $"{combo} is ready (using the backup method, because Windows or another program has reserved it)."
            : $"{combo} can't be used: {error} Please choose another key.";
    }

    public void Stop()
    {
        if (_registered) Native.UnregisterHotKey(_window.Handle, 1);
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
        _registered = _held = _heldN = _takeWinN = false;
        _hook = 0;
        Status = "";
    }

    /// <summary>Key events the backup method was shown, and how many another program had already taken. For testing.</summary>
    public int Seen { get; private set; }
    public int Taken { get; private set; }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotkeyMessage) Pressed?.Invoke();
        return 0;
    }

    private nint OnKey(int code, nint wParam, nint lParam)
    {
        Seen++;
        // Let other watchers go first. If one swallows the key (Deskflow does while the mouse is on the Mac), stay out of it.
        var result = Native.CallNextHookEx(_hook, code, wParam, lParam);
        if (result != 0) Taken++;
        if (code < 0 || result != 0) return result;
        var key = Marshal.ReadInt32(lParam);
        var down = wParam is 0x100 or 0x104;
        if (_takeWinN && key == 0x4E && IsWinN(down)) return 1;
        if (_registered || key != KeyInterop.VirtualKeyFromKey(_combo.Key)) return result;

        if (!down)
        {
            if (!_held) return result;
            _held = false;
            return 1;
        }
        if (CurrentModifiers() != _combo.Modifiers) return result;
        if (!_held)
        {
            _held = true;
            _dispatcher.BeginInvoke(() => Pressed?.Invoke());
        }
        return 1;
    }

    /// <returns>Whether to keep the key from Windows.</returns>
    private bool IsWinN(bool down)
    {
        if (!down)
        {
            var was = _heldN;
            _heldN = false;
            return was;
        }
        if (_heldN) return true;
        if (CurrentModifiers() != ModifierKeys.Windows) return false;
        _heldN = true;
        // Windows never sees the N, so letting go of the Windows key would open Start. A key no keyboard has prevents that.
        Native.keybd_event(0xE8, 0, 0, 0);
        Native.keybd_event(0xE8, 0, 2, 0);
        _dispatcher.BeginInvoke(() => NotificationsPressed?.Invoke());
        return true;
    }

    private static ModifierKeys CurrentModifiers()
    {
        static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;
        return (Down(0x11) ? ModifierKeys.Control : 0) | (Down(0x12) ? ModifierKeys.Alt : 0) |
               (Down(0x10) ? ModifierKeys.Shift : 0) | (Down(0x5B) || Down(0x5C) ? ModifierKeys.Windows : 0);
    }

    public void Dispose()
    {
        Stop();
        _window.Dispose();
    }
}
