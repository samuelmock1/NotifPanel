using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>The same panel as an ordinary window, with a title bar and a place in the taskbar. It stays until you close it.</summary>
public partial class PanelWindow
{
    private readonly bool _isWindow;

    /// <summary>On screen, so its contents should be kept up to date.</summary>
    public bool IsInView => _isWindow ? IsVisible && WindowState != WindowState.Minimized : _open;

    /// <summary>Whether a box in here may take the keyboard. Not while waiting unseen, or while the other one is being used.</summary>
    internal bool MayTakeKeyboard => _isWindow ? IsActive : _open && _host.AsWindow is not { IsActive: true };

    private void BecomeWindow()
    {
        AllowsTransparency = false; // Before the next one, or Windows refuses.
        WindowStyle = WindowStyle.SingleBorderWindow;
        (ResizeMode, ShowInTaskbar, Topmost) = (ResizeMode.CanResize, true, false);
        (Width, Height, MinWidth, MinHeight) = (420, 860, 340, 420);
        SetResourceReference(BackgroundProperty, "WindowBack");
        // The window has its own edge, corners and shadow.
        (Root.Background, Root.BorderThickness, Root.CornerRadius, PanelPicture.CornerRadius) = (Brushes.Transparent, default, default, default);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (_host.Settings.WindowPlace is { } place && IsOnScreen(place))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height) = (place.Left, place.Top, place.Width, place.Height);
        }
        else Height = Math.Min(Height, SystemParameters.WorkArea.Height - 40);

        void Match()
        {
            // Islands have no space of their own around them.
            Root.Margin = Themes.Now.Shape == Shape.Islands ? new(12, 8, 4, 10) : default;
            Native.MatchTitleBar(this, ((SolidColorBrush)FindResource("WindowBack")).Color);
        }
        SourceInitialized += (_, _) => Match();
        Themes.Changed += Match;
        KeyDown += (_, e) => { if (e.Key == Key.Escape && IsSearching) EndSearch(); };
        Activated += (_, _) => _host.Banners.Clear(keepReplies: true); // They are all in here.
        Deactivated += (_, _) => _host.PanelVm.Seen();
        Closing += (_, _) =>
        {
            var r = RestoreBounds; // Its normal size, also while maximised or minimised.
            if (r.IsEmpty || _host.Quiet) return;
            _host.Settings.WindowPlace = new((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom);
            _host.ApplySoon();
        };
        Closed += (_, _) => Themes.Changed -= Match;
    }

    /// <summary>Enough of its title bar can be reached. The monitor it was on may be gone.</summary>
    private static bool IsOnScreen(Box place)
    {
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var seen = Rect.Intersect(screens, new Rect(place.Left, place.Top, Math.Max(1, place.Width), 40));
        return !seen.IsEmpty && seen is { Width: >= 120, Height: >= 20 } && place is { Width: >= 200, Height: >= 200 };
    }

    /// <summary>Show it, or bring it back from the taskbar or from behind other windows.</summary>
    public void ShowAsWindow()
    {
        if (_host.Quiet) { Native.ShowQuietly(this); return; }
        Show();
        if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
        Native.BringToFront(this);
        if (!_host.PanelVm.IsReplying) FocusCommandBox();
    }
}
