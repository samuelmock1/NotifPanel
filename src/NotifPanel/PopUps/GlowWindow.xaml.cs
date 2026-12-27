using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// The panel's edge of the screen lights up in the app's colour. Clicks go straight through it. Pushing the mouse
/// against the light slides out the message.
/// </summary>
public partial class GlowWindow : PopUpWindow
{
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly HashSet<CardVm> _dim = [];
    private bool _left, _tabOpen, _more;
    private DateTime _awaySince = DateTime.MaxValue;

    public GlowWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        _look.Tick += (_, _) => FollowMouse();
        IsVisibleChanged += (_, _) => { if (IsVisible && !Host.Quiet) _look.Start(); else _look.Stop(); };
    }

    protected override int Most => 12;
    protected override bool Expires(CardVm card) => false; // A dim line stays until the panel is opened.
    protected override bool HasMoreToShow => _more;

    protected override Box PlaceOn(MonitorInfo m)
    {
        _left = Host.Settings.Edge == PanelEdge.Left;
        Lights.RenderTransform = new ScaleTransform(_left ? -1 : 1, 1);
        Tab.HorizontalAlignment = _left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Tab.CornerRadius = _left ? new(0, 12, 12, 0) : new(12, 0, 0, 12);
        Native.SetClickThrough(this, !_tabOpen);
        return Corner(m, _left ? PopUpSide.Left : PopUpSide.Right, 0, 330, (m.Work.Bottom - m.Work.Top) / m.Scale);
    }

    protected override async void Arrived(CardVm card)
    {
        if (card.IsUrgent && !Host.Quiet)
            UrgentBands.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(260)) { AutoReverse = true, RepeatBehavior = new(2), FillBehavior = FillBehavior.Stop });
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (card.IsUrgent || IsGone) return;
        _dim.Add(card);
        Refresh();
    }

    protected override void Refresh()
    {
        _dim.IntersectWith(Cards);
        Fill(Bands, Cards.Where(c => !c.IsUrgent));
        Fill(UrgentBands, Cards.Where(c => c.IsUrgent));
        if (_tabOpen && (Tab.DataContext is not CardVm shown || !Cards.Contains(shown))) CloseTab();
        // A reply that couldn't be sent has to be seen.
        if (Cards.FirstOrDefault(c => c.IsReplying || c.ReplyNote.Length > 0) is { } told && !(_tabOpen && Tab.DataContext == told)) OpenTab(told);
        // Urgent ones glow near the top, so the rest go lower down.
        Bands.VerticalAlignment = UrgentBands.Children.Count > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Center;
    }

    /// <summary>One stripe for each app waiting.</summary>
    private void Fill(StackPanel bands, IEnumerable<CardVm> cards)
    {
        bands.Children.Clear();
        var apps = cards.GroupBy(c => c.App).ToList();
        var tall = Host.Settings.PopUpLook == CardLook.Compact ? 120 : Math.Max(200, ActualHeight / 3);
        foreach (var app in apps)
        {
            var colour = Themes.ToColour(AppColours.Strong(app.Key));
            var (urgent, bright) = (app.Any(c => c.IsUrgent), app.Any(c => !_dim.Contains(c)));
            var band = new Grid { Height = tall / apps.Count, Tag = app.Last() };
            if (bright)
                band.Children.Add(new Rectangle
                {
                    Fill = new LinearGradientBrush(Color.FromArgb(0, colour.R, colour.G, colour.B), Color.FromArgb(200, colour.R, colour.G, colour.B), 0),
                    // Soft ends, so it looks like light and not like a box.
                    OpacityMask = new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, 0.25), new(Colors.Black, 0.75), new(Colors.Transparent, 1)], 90)
                });
            band.Children.Add(new Rectangle { Width = 4, HorizontalAlignment = HorizontalAlignment.Right, Fill = new SolidColorBrush(urgent ? Colors.White : colour), Opacity = bright ? 1 : 0.4, RadiusX = 2, RadiusY = 2 });
            bands.Children.Add(band);
        }
    }

    /// <summary>The window lets the mouse through, so it can't notice it by itself.</summary>
    private void FollowMouse()
    {
        var mouse = Native.MousePlace();
        if (!Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var r)) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (_tabOpen)
        {
            var top = Tab.Margin.Top * scale + r.Top;
            var inside = mouse.X >= (_left ? r.Left : r.Right - 310 * scale) && mouse.X <= (_left ? r.Left + 310 * scale : r.Right) && mouse.Y >= top - 10 && mouse.Y <= top + (Tab.ActualHeight + 10) * scale;
            if (inside || IsReplying) _awaySince = DateTime.MaxValue;
            else if (_awaySince == DateTime.MaxValue) _awaySince = DateTime.Now;
            else if (DateTime.Now - _awaySince > TimeSpan.FromMilliseconds(500)) CloseTab();
            return;
        }
        var atEdge = mouse.Y >= r.Top && mouse.Y < r.Bottom && (_left ? mouse.X >= r.Left && mouse.X < r.Left + 5 : mouse.X < r.Right && mouse.X >= r.Right - 5);
        if (!atEdge) return;
        var y = (mouse.Y - r.Top) / scale;
        foreach (var band in UrgentBands.Children.Cast<Grid>().Concat(Bands.Children.Cast<Grid>()))
        {
            var start = band.TransformToAncestor(this).Transform(default).Y;
            if (y >= start && y < start + band.ActualHeight) { OpenTab((CardVm)band.Tag); return; }
        }
    }

    internal void OpenTab(CardVm card)
    {
        (_tabOpen, _awaySince) = (true, DateTime.MaxValue);
        Tab.DataContext = card;
        Tab.BorderBrush = new SolidColorBrush(Themes.ToColour(AppColours.Strong(card.App)));
        Tab.BorderThickness = _left ? new(0, 0, 3, 0) : new(3, 0, 0, 0);
        var band = UrgentBands.Children.Cast<Grid>().Concat(Bands.Children.Cast<Grid>()).FirstOrDefault(b => ((CardVm)b.Tag).App == card.App);
        UpdateLayout();
        var y = band?.TransformToAncestor(this).Transform(default).Y ?? ActualHeight / 2;
        Tab.Margin = new(0, Math.Clamp(y, 10, Math.Max(10, ActualHeight - 260)), 0, 0);
        Tab.Visibility = Visibility.Visible;
        Native.SetClickThrough(this, false);
        if (Host.Quiet) return;
        TabMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_left ? -300 : 300, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase() });
    }

    private void CloseTab()
    {
        _tabOpen = false;
        Tab.Visibility = Visibility.Collapsed;
        Native.SetClickThrough(this, true);
    }

    protected override void ShowStatus(PopUpStatus status, string note)
    {
        MuteLine.Visibility = status.Muted.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        MuteLine.Height = ActualHeight * status.Share;
        ProblemLine.Visibility = status.Problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _more = status.Muted.Length > 0 || status.Problem.Length > 0;
        if (_more && !IsVisible && !Host.Panel.IsOpen) Appear(); else HideIfDone();
    }
}
