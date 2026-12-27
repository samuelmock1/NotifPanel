using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace NotifPanel;

/// <summary>The icon near the clock. Left-click opens the panel, right-click shows the menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly AppHost _host;
    private readonly Icon _normal = Draw(muted: false), _muted = Draw(muted: true);
    private readonly Forms.NotifyIcon _icon;

    public TrayIcon(AppHost host)
    {
        _host = host;
        _icon = new Forms.NotifyIcon { Icon = _normal, Text = "NotifPanel", Visible = true };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) host.TogglePanel();
            else if (e.Button == Forms.MouseButtons.Right) OpenMenu();
        };
    }

    public void Update()
    {
        _icon.Icon = _host.Mute.IsMuted ? _muted : _normal;
        var text = "NotifPanel" + (_host.StatusLine.Length > 0 ? "\n" + _host.StatusLine : "");
        _icon.Text = text.Length > 120 ? text[..120] : text; // Windows allows at most 127 characters.
    }

    public ContextMenu BuildMenu()
    {
        var menu = Menus.New();
        menu.Placement = PlacementMode.MousePoint;
        menu.Items.Add(Menus.Item("Open panel", _host.ShowPanel));
        menu.Items.Add(Menus.Item("Open as a window", _host.ShowWindow));
        menu.Items.Add(Menus.Item("Windows' calendar and notifications", ClockButton.OpenWindowsOwn));
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Focus mode", IsEnabled = false });
        foreach (var item in Menus.Modes(_host)) menu.Items.Add(item);
        menu.Items.Add(new Separator());
        foreach (var item in Menus.Mute(_host)) menu.Items.Add(item);
        menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item("Settings", () => _host.OpenSettings()));
        menu.Items.Add(Menus.Item("Exit", System.Windows.Application.Current.Shutdown));
        return menu;
    }

    private void OpenMenu()
    {
        var menu = BuildMenu();
        menu.IsOpen = true;
        // The menu must be in front, or it wouldn't close when you click elsewhere.
        if (System.Windows.PresentationSource.FromVisual(menu) is HwndSource source) Native.SetForegroundWindow(source.Handle);
    }

    /// <summary>Draws a small bell, so no picture file is needed.</summary>
    private static Icon Draw(bool muted)
    {
        using var picture = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(picture))
        using (var brush = new SolidBrush(muted ? Color.FromArgb(150, 150, 150) : Color.FromArgb(96, 205, 255)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPie(brush, 6, 4, 20, 22, 180, 180);
            g.FillRectangle(brush, 6, 14, 20, 8);
            g.FillRectangle(brush, 3, 21, 26, 3);
            g.FillEllipse(brush, 12, 24, 8, 6);
            if (muted)
            {
                using var line = new Pen(Color.FromArgb(255, 90, 90), 4);
                g.DrawLine(line, 4, 28, 28, 4);
            }
        }
        return Icon.FromHandle(picture.GetHicon()); // Made twice per run; Windows frees them when the app exits.
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
