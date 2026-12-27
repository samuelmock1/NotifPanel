using System.Windows;
using System.Windows.Input;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>One line for each message in a top corner, newest first, like a shooter's kill feed.</summary>
public partial class FeedWindow : PopUpWindow
{
    public static readonly DependencyProperty SideProperty = DependencyProperty.Register(nameof(Side), typeof(HorizontalAlignment), typeof(FeedWindow),
        new PropertyMetadata(HorizontalAlignment.Right));
    public HorizontalAlignment Side { get => (HorizontalAlignment)GetValue(SideProperty); set => SetValue(SideProperty, value); }

    public FeedWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        List.ItemsSource = Cards;
    }

    protected override int Most => 5;
    protected override bool NewestFirst => true;
    protected override bool Expires(CardVm card) => !card.IsUrgent;
    protected override TimeSpan FadeTime => TimeSpan.FromMilliseconds(400);
    protected override bool HasMoreToShow => Note.Text.Length > 0;

    protected override Box PlaceOn(MonitorInfo monitor)
    {
        Side = Host.Settings.FeedSide switch { PopUpSide.Left => HorizontalAlignment.Left, PopUpSide.Centre => HorizontalAlignment.Center, _ => HorizontalAlignment.Right };
        return Corner(monitor, Host.Settings.FeedSide, Host.Settings.PopUpTop, 600, 520);
    }

    /// <summary>The compact layout only says who wrote, until you click it.</summary>
    protected override void Refresh()
    {
        var names = Cards.Select(c => c.Line.Who).Distinct().ToList();
        var compact = Host.Settings.PopUpLook == CardLook.Compact && names.Count > 0 && !IsReplying && Cards.All(c => c.ReplyNote.Length == 0);
        ShortText.Text = names.Count switch { 0 => "", 1 => names[0], 2 => $"{names[0]} and {names[1]}", _ => $"{names[0]} and {names.Count - 1} more" };
        Short.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShortClicked(object sender, MouseButtonEventArgs e) { if (Newest is { } card) StartReply(card); }

    protected override void ShowStatus(PopUpStatus status, string note)
    {
        Note.Text = note.ToUpper();
        NoteLine.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (note.Length > 0 && !IsVisible) Appear(); else HideIfDone();
    }
}
