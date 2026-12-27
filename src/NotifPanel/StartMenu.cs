using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using NotifPanel.Core;

namespace NotifPanel;

public enum StartPart { None, Start, Search }

/// <summary>
/// Notices when the Start menu opens and closes, and measures it. It only watches: no keys are read or pressed. Typing
/// in Start swaps it for Windows' search window, so that counts as still open.
/// </summary>
public sealed class StartMenu : IDisposable
{
    private delegate void EventCallback(nint hook, uint what, nint window, int item, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);

    // Windows never really closes Start. It hides ("cloaks") it and shows it again.
    private const uint Hidden = 0x8017, Shown = 0x8018, InFront = 3;
    private readonly EventCallback _callback; // Kept, or it would be cleaned up while Windows still uses it.
    private readonly Func<nint, StartPart> _which;
    private readonly nint _hook, _frontHook;
    private readonly Dictionary<nint, (StartPart Part, int Process)> _known = [];
    private bool _start, _search, _wasInFront;
    private nint _lastStart;

    public event Action<nint>? Opened;
    public event Action? Closed;
    /// <summary>Start has completely gone, after fading or at once.</summary>
    public event Action? Gone;
    /// <summary>Search was opened without Start.</summary>
    public event Action<nint>? SearchAlone;
    public bool IsOpen => _start || _search;

    public StartMenu(Func<nint, StartPart>? which = null)
    {
        (_which, _callback) = (which ?? Which, OnEvent);
        _hook = SetWinEventHook(Hidden, Shown, 0, _callback, 0, 0, 0);
        _frontHook = SetWinEventHook(InFront, InFront, 0, _callback, 0, 0, 0);
    }

    private async void OnEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time)
    {
        if (item != 0 || window == 0) return;
        // Looking up a program takes a moment, so remember the answers for Start and Search.
        if (!_known.TryGetValue(window, out var known) || known.Process != Native.ProcessOf(window))
        {
            known = (_which(window), Native.ProcessOf(window));
            if (known.Part != StartPart.None) _known[window] = known;
        }
        var part = known.Part;
        if (what == InFront)
        {
            // Windows only reports Start hidden once it has faded away. It stops being in front as that begins.
            if (part != StartPart.None)
            {
                _wasInFront = true;
                // Its search box is a window of its own, and is the one in front if Start is opened again before it had closed.
                if (part == StartPart.Search && !_start && _lastStart != 0 && Native.IsShowing(_lastStart)) window = _lastStart;
                else if (part != StartPart.Start) return;
                if (_start) return;
                _start = true; // Often a little before Windows says it is showing.
                Opened?.Invoke(window);
            }
            else if (_wasInFront && Native.ProcessOf(window) != Environment.ProcessId)
            {
                _wasInFront = _start = _search = false;
                Closed?.Invoke();
            }
            return;
        }
        if (part == StartPart.None) return;
        if (part == StartPart.Start) _lastStart = window;
        var already = _start;
        if (part == StartPart.Start) _start = what == Shown; else _search = what == Shown;
        if (part == StartPart.Start && _start)
        {
            if (Native.GetForegroundWindow() == window) _wasInFront = true;
            if (!already) Opened?.Invoke(window);
        }
        if (part == StartPart.Start && !_start) Gone?.Invoke();
        if (part == StartPart.Search && _search && !_start)
        {
            await Task.Delay(40); // Start and its search box show one after the other.
            if (_search && !_start) SearchAlone?.Invoke(window);
        }
        if (IsOpen) return;
        await Task.Delay(200); // Search may be about to take over, or a click may be on its way to the panel.
        if (!IsOpen) Closed?.Invoke();
    }

    private static StartPart Which(nint window)
    {
        if (Native.ClassOf(window) != "Windows.UI.Core.CoreWindow") return StartPart.None;
        try
        {
            using var process = Process.GetProcessById(Native.ProcessOf(window));
            return process.ProcessName switch { "StartMenuExperienceHost" => StartPart.Start, "SearchHost" => StartPart.Search, _ => StartPart.None };
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return StartPart.None; } // It just ended.
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string type, string? title);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Windows' own window for Start or Search. They exist all the time.</summary>
    public static nint Find(StartPart part)
    {
        for (nint w = 0; (w = FindWindowEx(0, w, "Windows.UI.Core.CoreWindow", null)) != 0;) if (Which(w) == part) return w;
        return 0;
    }

    /// <summary>How far a window is from the middle of the monitor, which is where Windows puts Start and Search.</summary>
    public static int? Offset(nint window, MonitorInfo monitor) =>
        Native.GetWindowRect(window, out var r) && r.Right > r.Left ? (r.Left + r.Right - monitor.Work.Left - monitor.Work.Right) / 2 : null;

    /// <summary>Put a window this far from the middle. Nothing else about it changes, and Windows forgets it when it restarts.</summary>
    public static void Move(nint window, MonitorInfo monitor, int offset)
    {
        if (Offset(window, monitor) is not { } now || Math.Abs(now - offset) <= 1 || !Native.GetWindowRect(window, out var r)) return;
        SetWindowPos(window, 0, r.Left + offset - now, r.Top, 0, 0, 0x4015); // Only its place, without waiting for it.
    }

    /// <summary>
    /// The edges of what's really showing. The window itself always covers the whole screen, so this looks
    /// at the places of the parts inside it. Their names and contents aren't read. Don't call it on the window's thread.
    /// </summary>
    /// <returns>Null if Windows doesn't say.</returns>
    public static async Task<Box?> MeasureAsync(nint window, double scale)
    {
        Box? last = null;
        // It moves as it opens, so wait until two looks agree.
        for (var i = 0; i < 15; i++, await Task.Delay(40).ConfigureAwait(false))
        {
            var now = Look(window, scale);
            if (now != null && now == last) return now;
            last = now;
        }
        return null;
    }

    /// <summary>Start's own space above its search box and below its bottom row. At the sides, its parts reach the edge.</summary>
    private const int Above = 16, Below = 12;

    private static Box? Look(nint window, double scale)
    {
        try
        {
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            var walker = TreeWalker.RawViewWalker;
            for (var part = walker.GetFirstChild(AutomationElement.FromHandle(window)); part != null; part = walker.GetNextSibling(part))
            {
                var place = part.Current.BoundingRectangle;
                if (place.IsEmpty || place.Width < 1) continue;
                (left, top, right, bottom) = (Math.Min(left, place.Left), Math.Min(top, place.Top), Math.Max(right, place.Right), Math.Max(bottom, place.Bottom));
            }
            return right > left ? new((int)left, (int)(top - Above * scale), (int)right, (int)(bottom + Below * scale)) : null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or TimeoutException or InvalidOperationException or ArgumentException) { return null; }
    }

    public void Dispose()
    {
        UnhookWinEvent(_hook);
        UnhookWinEvent(_frontHook);
    }
}
