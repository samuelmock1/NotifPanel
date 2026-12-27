using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Makes the clock in the taskbar open NotifPanel. Windows has no setting for that, so a see-through button lies exactly over
/// each clock. It goes away while anything covers the taskbar, such as a game. Nothing in Windows is changed: without
/// NotifPanel, the clock is as before.
/// </summary>
public sealed class ClockButton : IDisposable
{
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    private delegate void EventCallback(nint hook, uint what, nint window, int item, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);

    private sealed class Place
    {
        public required Window Cover { get; init; }
        public Native.Rect Bar;
        /// <summary>The clock, from the taskbar's top left corner.</summary>
        public Box? Clock;
        public DateTime Measured;
        public bool Measuring;
        /// <summary>Times in a row the clock wasn't found. The first look at a taskbar often fails, so soon look again, but not for ever.</summary>
        public int Misses;
        public TimeSpan Wait => TimeSpan.FromSeconds(Misses is > 0 and < 10 ? 2 : 20);
        public (int, int, int, int) Now;
    }

    private readonly Dictionary<nint, Place> _places = [];
    private readonly DispatcherTimer _timer;
    private readonly EventCallback _callback; // Kept, or it would be cleaned up while Windows still uses it.
    private readonly nint _hook;
    private bool _stopped;
    private readonly Action _press;
    private readonly Action<MonitorInfo?> _open;

    /// <param name="press">As the mouse button goes down.</param>
    /// <param name="open">As it is let go.</param>
    public ClockButton(Action press, Action<MonitorInfo?> open)
    {
        (_press, _open) = (press, open);
        _timer = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Check(), Dispatcher.CurrentDispatcher);
        // Another window coming to the front can lift the taskbar above the button, and then a click would reach Windows' own clock.
        _callback = (_, _, _, _, _, _, _) => _ = CheckSoonAsync();
        _hook = SetWinEventHook(3, 3, 0, _callback, 0, 0, 0);
        Check();
    }

    /// <summary>Windows' own notifications and calendar.</summary>
    public static void OpenWindowsOwn() => Run("ms-actioncenter:");
    private static void Run(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Every monitor's taskbar, from front to back.</summary>
    internal static List<nint> Taskbars()
    {
        var found = new List<nint>();
        for (var w = GetTopWindow(0); w != 0; w = GetWindow(w, 2)) if (IsTaskbar(w)) found.Add(w);
        return found;
    }

    private static bool IsTaskbar(nint window) => IsWindowVisible(window) && Native.ClassOf(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

    /// <summary>The clock's place within a taskbar. Its text isn't read. Takes a moment, so not on the window's thread.</summary>
    internal static Box? Find(nint taskbar)
    {
        try
        {
            var bar = AutomationElement.FromHandle(taskbar);
            var clock = bar.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.OmniButton"));
            if (clock == null || !Native.GetWindowRect(taskbar, out var r)) return null;
            var place = clock.Current.BoundingRectangle;
            return place.IsEmpty || place.Width < 10 ? null : new((int)place.Left - r.Left, (int)place.Top - r.Top, (int)place.Right - r.Left, (int)place.Bottom - r.Top);
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or TimeoutException or InvalidOperationException or ArgumentException) { return null; }
    }

    /// <summary>Whether the taskbar is what you'd see at a point, leaving out this app's own button and things clicks go through.</summary>
    internal static bool IsOnTop(nint taskbar, int x, int y, IReadOnlyCollection<nint> skip)
    {
        for (var w = GetTopWindow(0); w != 0; w = GetWindow(w, 2))
        {
            if (w == taskbar) return true;
            if (Native.ProcessOf(w) == Environment.ProcessId) continue; // Such as the button's own explanation. The panel never covers the taskbar.
            if (skip.Contains(w) || !IsWindowVisible(w) || !Native.GetWindowRect(w, out var r) || x < r.Left || x >= r.Right || y < r.Top || y >= r.Bottom) continue;
            if ((GetWindowLongPtr(w, -20) & 0x20) != 0) continue; // Clicks go through it.
            if (Native.ClassOf(w) is "Xaml_WindowedPopupClass" or "tooltips_class32") continue; // The taskbar's own explanations.
            if (DwmGetWindowAttribute(w, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0) continue; // Hidden, though it says it's there.
            return false;
        }
        return false;
    }

    private async Task CheckSoonAsync()
    {
        foreach (var wait in new[] { 0, 30, 90 })
        {
            if (wait > 0) await Task.Delay(wait);
            Check();
        }
    }

    private void Check()
    {
        if (_stopped) return;
        var bars = Taskbars();
        foreach (var gone in _places.Keys.Except(bars).ToList()) { _places[gone].Cover.Close(); _places.Remove(gone); }
        foreach (var bar in bars)
        {
            if (!_places.TryGetValue(bar, out var place)) _places[bar] = place = new() { Cover = MakeCover() };
            if (!Native.GetWindowRect(bar, out var r)) continue;
            var moved = r.Left != place.Bar.Left || r.Right != place.Bar.Right || r.Bottom - r.Top != place.Bar.Bottom - place.Bar.Top;
            place.Bar = r;
            // The clock gets wider and narrower with the time.
            if (!place.Measuring && (moved || DateTime.Now - place.Measured > place.Wait)) _ = MeasureAsync(bar, place);
            if (place.Clock is not { } c) { place.Cover.Hide(); continue; }
            var (x, y) = (r.Left + c.Left, r.Top + c.Top);
            var covers = _places.Values.Select(p => new WindowInteropHelper(p.Cover).Handle).ToList();
            if (!IsOnTop(bar, x + c.Width / 2, y + c.Height / 2, covers)) { place.Cover.Hide(); continue; }
            var handle = new WindowInteropHelper(place.Cover).Handle;
            if (place.Cover.IsVisible && place.Now == (x, y, c.Width, c.Height) && IsAbove(handle, bar)) continue;
            place.Now = (x, y, c.Width, c.Height);
            Native.Place(place.Cover, x, y, c.Width, c.Height);
            place.Cover.Show();
        }
    }

    private static bool IsAbove(nint first, nint second)
    {
        for (var w = GetWindow(first, 2); w != 0; w = GetWindow(w, 2)) if (w == second) return true;
        return false;
    }

    private static async Task MeasureAsync(nint bar, Place place)
    {
        place.Measuring = true;
        var clock = await Task.Run(() => Find(bar));
        // Windows sometimes doesn't answer. The clock is still where it was then.
        (place.Clock, place.Measured, place.Measuring) = (clock ?? place.Clock, DateTime.Now, false);
        place.Misses = clock == null ? place.Misses + 1 : 0;
    }

    private Window MakeCover()
    {
        var box = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255)), CornerRadius = new(4), Margin = new(0, 4, 0, 4) };
        var window = new Window
        {
            Title = "NotifPanel clock button", WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            ShowActivated = false, Topmost = true, Focusable = false,
            // Not quite see-through: clicks fall through what is completely clear.
            Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255)), Content = box
        };
        window.SourceInitialized += (_, _) => Native.MakeToolWindow(window, neverFocus: true);
        window.MouseEnter += (_, _) => { box.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); window.ToolTip = $"{DateTime.Now:D}\nClick: NotifPanel\nShift+click: Windows' own calendar and notifications"; };
        window.MouseLeave += (_, _) => box.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
        window.PreviewMouseLeftButtonDown += (_, _) => _press();
        window.MouseLeftButtonUp += (_, _) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) OpenWindowsOwn();
            else _open(Monitors.Of(new WindowInteropHelper(window).Handle) ?? OnMonitor(window));
        };
        window.MouseRightButtonUp += (_, _) =>
        {
            var menu = Menus.New();
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.Items.Add(Menus.Item("Windows' calendar and notifications", OpenWindowsOwn));
            menu.Items.Add(Menus.Item("Adjust date and time", () => Run("ms-settings:dateandtime")));
            menu.Items.Add(Menus.Item("Windows' notification settings", () => Run("ms-settings:notifications")));
            menu.IsOpen = true;
            if (PresentationSource.FromVisual(menu) is HwndSource source) Native.SetForegroundWindow(source.Handle);
        };
        return window;
    }

    /// <summary>The taskbar isn't part of a monitor's working space, so look just above it.</summary>
    private static MonitorInfo? OnMonitor(Window window)
    {
        if (!Native.GetWindowRect(new WindowInteropHelper(window).Handle, out var r)) return null;
        var x = (r.Left + r.Right) / 2;
        return Monitors.All().Where(m => x >= m.Work.Left && x < m.Work.Right).MinBy(m => Math.Abs(m.Work.Bottom - r.Top));
    }

    public void Dispose()
    {
        _stopped = true;
        UnhookWinEvent(_hook);
        _timer.Stop();
        foreach (var place in _places.Values) place.Cover.Close();
        _places.Clear();
    }
}
