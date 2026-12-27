using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Whether and how new messages pop up.</summary>
public partial class PopUpsPage : StackPanel
{
    private readonly AppHost _host;
    private readonly bool _ready;

    public PopUpsPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        var s = host.Settings;
        Banners.IsChecked = s.Banners;
        Style1.ItemsSource = StyleNames;
        Style1.SelectedValue = s.PopUpStyle;
        // "Same" can't be an empty choice in this kind of list, so it is -1.
        Style2.ItemsSource = StyleNames.Select(p => KeyValuePair.Create((int)p.Key, p.Value)).Prepend(new(-1, "The same as usual")).ToList();
        Style2.SelectedValue = (int?)s.GamingPopUpStyle ?? -1;
        FeedSide.ItemsSource = PillSide.ItemsSource = new Dictionary<PopUpSide, string> { [PopUpSide.Left] = "Left", [PopUpSide.Centre] = "Middle", [PopUpSide.Right] = "Right" };
        (FeedSide.SelectedValue, PillSide.SelectedValue, TopSpace.Value, PillHides.IsChecked) = (s.FeedSide, s.PillSide, s.PopUpTop, s.PillHides);
        ShowStyle();
        _ready = true;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var s = _host.Settings;
        s.Banners = Banners.IsChecked == true;
        s.PopUpStyle = (PopUpStyle)Style1.SelectedValue;
        PopUpStyle? gaming = (int)Style2.SelectedValue < 0 ? null : (PopUpStyle)(int)Style2.SelectedValue;
        if (gaming != null && gaming != s.GamingPopUpStyle && s.Modes.Find(m => m.Id == AutoGaming.ModeId) is { } mode) mode.PopUps = true;
        s.GamingPopUpStyle = gaming;
        (s.FeedSide, s.PillSide, s.PillHides) = ((PopUpSide)FeedSide.SelectedValue, (PopUpSide)PillSide.SelectedValue, PillHides.IsChecked == true);
        ShowStyle();
        _host.Apply();
    }

    private static readonly Dictionary<PopUpStyle, string> StyleNames = new()
    {
        [PopUpStyle.Banners] = "Banners: cards in the corner", [PopUpStyle.KillFeed] = "Kill feed: one line at the top", [PopUpStyle.Ticker] = "Taskbar ticker: scrolling news",
        [PopUpStyle.Glow] = "Edge glow: a light, no words", [PopUpStyle.Pill] = "Drop pill: like Dynamic Island", [PopUpStyle.Dock] = "People dock: a face for each person"
    };

    private void ShowStyle()
    {
        var s = _host.Settings;
        StyleHelp.Text = s.PopUpStyle switch
        {
            PopUpStyle.KillFeed => "The panel key opens the newest message, ready to answer. Press it twice quickly to mute everything for 15 minutes.",
            PopUpStyle.Ticker => "Each message goes past once, just above the taskbar. Point at it to stop it. Click a message to open it.",
            PopUpStyle.Glow => "The panel's edge of the screen lights up in the app's colour. Push the mouse against the light to see the message.",
            PopUpStyle.Pill => "Point at the pill to read and answer. Click it while muted to unmute.",
            PopUpStyle.Dock => "Point at a face for everything from that person. Drag it up to mute them for 15 minutes. Click a muted face to unmute.",
            _ => "Click a card to reply. These follow the theme; the other styles have their own colours."
        };
        bool Uses(PopUpStyle p) => s.PopUpStyle == p || s.GamingPopUpStyle == p;
        FeedPlace.Visibility = Uses(PopUpStyle.KillFeed) ? Visibility.Visible : Visibility.Collapsed;
        PillPlace.Visibility = PillHides.Visibility = Uses(PopUpStyle.Pill) ? Visibility.Visible : Visibility.Collapsed;
        Places.Visibility = Uses(PopUpStyle.KillFeed) || Uses(PopUpStyle.Pill) ? Visibility.Visible : Visibility.Collapsed;
        TopRow.Header = $"Space above: {s.PopUpTop}";
    }

    private void TopChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        _host.Settings.PopUpTop = (int)TopSpace.Value;
        ShowStyle();
        _host.ApplySoon();
    }

    private void TryPopUp(object sender, RoutedEventArgs e) => _host.TryPopUps();
}
