using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Cards in the bottom corner, on the same monitor and side as the panel. They follow the theme.</summary>
public partial class BannerWindow : PopUpWindow
{
    public BannerWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        List.ItemsSource = Cards;
    }

    // As tall as the screen, so there is always room for all of them.
    protected override Box PlaceOn(MonitorInfo monitor)
    {
        var width = (int)((double)FindResource("PanelWidth") * monitor.Scale);
        var x = Host.Settings.Edge == PanelEdge.Left ? monitor.Work.Left : monitor.Work.Right - width;
        return new(x, monitor.Work.Top, x + width, monitor.Work.Bottom);
    }
}
