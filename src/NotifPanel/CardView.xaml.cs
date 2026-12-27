using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>One notification, in the panel or as a pop-up, in one of three layouts.</summary>
public partial class CardView : UserControl
{
    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(CardLook), typeof(CardView),
        new PropertyMetadata(CardLook.Standard, (d, _) => ((CardView)d).ShowLook()));

    public static readonly DependencyProperty ReplyArrowProperty = DependencyProperty.Register(nameof(ReplyArrow), typeof(bool), typeof(CardView),
        new PropertyMetadata(false, (d, _) => ((CardView)d).ShowLook()));

    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register("Shape", typeof(Shape), typeof(CardView),
        new PropertyMetadata(Shape.Default, (d, _) => ((CardView)d).ShowLook()));

    /// <summary>The message itself was clicked.</summary>
    public event Action<CardVm>? Open;
    public event Action<CardVm>? Close;
    public event Action<CardVm, UIElement>? More;
    public event Action<CardVm>? Pin;
    public event Action<CardVm>? Reply;
    public event Action<CardVm>? Send;
    public event Action<CardVm>? Cancelled;
    public event Action<ReplyBox>? ReplyOpened;

    public CardLook Look { get => (CardLook)GetValue(LookProperty); set => SetValue(LookProperty, value); }
    /// <summary>The reply box only appears after pressing the arrow. Always so in the compact layout.</summary>
    public bool ReplyArrow { get => (bool)GetValue(ReplyArrowProperty); set => SetValue(ReplyArrowProperty, value); }
    public double TextHeight { get; set; } = 160;
    /// <summary>Pop-ups have no "More" menu, and their buttons must not take the keyboard.</summary>
    public bool IsPopUp { get; set; }
    /// <summary>Only to read, in the history: no buttons.</summary>
    public bool IsRecord { get; set; }

    public CardView()
    {
        InitializeComponent();
        SetBinding(ShapeProperty, new Binding(nameof(Looks.Shape)) { Source = Looks.Now });
        SetBinding(ReplyArrowProperty, new Binding(nameof(Looks.ReplyArrow)) { Source = Looks.Now });
        ShowLook();
        DataContextChanged += (_, e) =>
        {
            // Weakly, or a card scrolled out of the drawn part would stay in memory as long as its notification.
            if (e.OldValue is CardVm old) System.ComponentModel.PropertyChangedEventManager.RemoveHandler(old, CardChanged, "");
            if (e.NewValue is CardVm card) System.ComponentModel.PropertyChangedEventManager.AddHandler(card, CardChanged, "");
            ShowLook();
        };
        Loaded += (_, _) =>
        {
            ShowLook();
            if (Open != null) Background = System.Windows.Media.Brushes.Transparent; // So the gaps can be clicked too.
            if (!IsPopUp) return;
            MoreButton.Visibility = PinButton.Visibility = Visibility.Collapsed;
            foreach (var button in new[] { CloseButton, SmallReply }) button.Focusable = false;
        };
    }

    private CardVm Card => (CardVm)DataContext;

    private bool _pressed;
    private bool OnMessage(object source)
    {
        if (Open == null) return false;
        for (var at = source as DependencyObject; at != null && at != this; at = at is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is System.Windows.Controls.Primitives.ButtonBase or ReplyBox) return false;
        return true;
    }

    protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (Open != null && DataContext is CardVm card) Cursor = PcApps.Find(card.Notice) != null || card.CanReply ? System.Windows.Input.Cursors.Hand : null;
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { base.OnMouseLeave(e); _pressed = false; }
    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); _pressed = OnMessage(e.OriginalSource); }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_pressed && OnMessage(e.OriginalSource)) Open?.Invoke(Card);
        _pressed = false;
    }

    internal void ShowLook()
    {
        static Visibility If(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        var shape = GetValue(Themes.LocalShapeProperty) as Shape? ?? (Shape)GetValue(ShapeProperty);
        var (rail, bubbles, big) = (shape == Shape.Rail && !IsPopUp, shape == Shape.Bubbles, Look == CardLook.BigIcon);
        RailGutter.Visibility = If(rail);
        SideIcon.Visibility = If(bubbles);
        BigIcon.Visibility = If(big && !rail && !bubbles);
        SmallIcon.Visibility = If(!big && !rail && !bubbles);
        (RailIcon.Width, RailIcon.Height, RailIcon.CornerRadius, RailIcon.Margin) = big ? (32d, 32d, new CornerRadius(16), new Thickness(0, 9, 0, 0)) : (20d, 20d, new CornerRadius(10), new Thickness(0, 9, 6, 0));
        (SideIcon.Width, SideIcon.Height, SideIcon.CornerRadius) = big ? (46d, 46d, new CornerRadius(23)) : (32d, 32d, new CornerRadius(16));
        // Messages in a row from one chat share one icon and name.
        var follows = bubbles && !IsPopUp && Look != CardLook.Compact && (DataContext as CardVm)?.Follows == true;
        SideIcon.Opacity = follows ? 0 : 1;
        Sender.Visibility = If(bubbles && !follows);
        FullTitle.Visibility = If(!bubbles);
        var picture = Theme.HasPicture(shape);
        var side = picture && shape != Shape.Lotus && Look == CardLook.Standard && !IsPopUp;
        ShowSide(shape, picture && !IsPopUp, side);
        // The picture themes' shapes have no room for a box on every card.
        var arrow = picture && !IsPopUp || ReplyArrow || Look == CardLook.Compact;
        OneLine.Visibility = CompactTime.Visibility = If(Look == CardLook.Compact);
        if (side) CompactTime.Visibility = Visibility.Visible;
        var pinned = (DataContext as CardVm)?.IsPinned == true;
        PinButton.Content = pinned ? "\uE77A" : "\uE718";
        PinButton.ToolTip = pinned ? "Unpin" : "Pin for later";
        System.Windows.Automation.AutomationProperties.SetName(PinButton, pinned ? "Unpin" : "Pin for later");
        if (IsRecord) Actions.Visibility = Visibility.Collapsed;
        var canReply = !IsRecord && (DataContext as CardVm)?.CanReply != false;
        SmallReply.Visibility = If(arrow && canReply);
        if (!canReply) Box.Visibility = Visibility.Collapsed;
        else if (arrow) Box.SetBinding(VisibilityProperty, new Binding(nameof(CardVm.IsReplying)) { Converter = new BooleanToVisibilityConverter() });
        else Box.Visibility = Visibility.Visible;
        HeaderText.Visibility = Full.Visibility = If(Look != CardLook.Compact);
        if (rail) CompactTime.Visibility = Visibility.Collapsed;
        // On a pop-up the line runs across, from the app to the time.
        BannerLine.Visibility = If(shape == Shape.Rail && IsPopUp);
        if (shape == Shape.Rail && IsPopUp) CompactTime.Visibility = Visibility.Visible;
        AppAndTime.Visibility = If(!follows && !side);
    }

    private (Shape Shape, bool Picture, bool Side) _sideNow;

    /// <summary>For the picture themes: buttons that come when they are needed, and in most of them the icon beside the message.</summary>
    private void ShowSide(Shape shape, bool picture, bool side)
    {
        if (side)
        {
            (SideIcon.Visibility, SmallIcon.Visibility, Sender.Visibility, FullTitle.Visibility) = (Visibility.Visible, Visibility.Collapsed, Visibility.Visible, Visibility.Collapsed);
            (SideIcon.Width, SideIcon.Height, SideIcon.CornerRadius, SideIcon.Margin) = shape == Shape.Wisteria ? (44d, 44d, new CornerRadius(22, 22, 22, 4), new Thickness(0, 0, 10, 0))
                : (26d, 26d, new CornerRadius(shape == Shape.Sakura ? 13 : 4), new Thickness(0, 7, 10, 0));
        }
        if (_sideNow == (shape, picture, side)) return;
        _sideNow = (shape, picture, side);
        if (!side) SideIcon.ClearValue(MarginProperty);
        (Sender.MaxWidth, Sender.FontSize, Sender.Margin) = side ? (1000d, 14d, new Thickness(0, 0, 8, 0)) : (150d, 13d, new Thickness(4, 0, 8, 0));
        CompactTime.SetBinding(TextBlock.TextProperty, new Binding(side ? nameof(CardVm.SideTime) : nameof(CardVm.ShortTime)));
        CompactTime.SetResourceReference(StyleProperty, picture ? "CardTime" : "SmallText");
        Actions.SetResourceReference(StyleProperty, IsPopUp && Theme.HasPicture(shape) ? "PlainActions" : "CardActions");
        var below = picture && shape == Shape.Wisteria && !IsRecord;
        if (below != (Actions.Parent == Below))
        {
            ((Panel)Actions.Parent).Children.Remove(Actions);
            if (below) Below.Children.Add(Actions); else TopRow.Children.Insert(0, Actions);
        }
        Below.Visibility = below ? Visibility.Visible : Visibility.Collapsed;
        if (below) Canvas.SetLeft(Actions, (DataContext as CardVm)?.CanReply == false ? -51 : -68);
    }

    private void CardChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(CardVm.Follows) or nameof(CardVm.IsPinned)) ShowLook(); }

    private void CloseClicked(object sender, RoutedEventArgs e) => Close?.Invoke(Card);
    private void PinClicked(object sender, RoutedEventArgs e) => Pin?.Invoke(Card);
    private void MoreClicked(object sender, RoutedEventArgs e) => More?.Invoke(Card, MoreButton);
    private void ReplyClicked(object sender, RoutedEventArgs e) => Reply?.Invoke(Card);
    private void ReplySent(CardVm card) => Send?.Invoke(card);
    private void ReplyCancelled(CardVm card) => Cancelled?.Invoke(card);
    private void ReplyBoxClicked(CardVm card) => Reply?.Invoke(card);
    private void ReplyBoxOpened(ReplyBox box) => ReplyOpened?.Invoke(box);
}

/// <summary>The layouts in use now, so open windows change as soon as the setting does.</summary>
public sealed class Looks : Observable
{
    public static Looks Now { get; } = new();
    private CardLook _panel, _popUp;
    private Shape _shape;
    public Shape Shape { get => _shape; set => Set(ref _shape, value); }
    private bool _replyArrow;
    public bool ReplyArrow { get => _replyArrow; set => Set(ref _replyArrow, value); }
    public CardLook Panel { get => _panel; set => Set(ref _panel, value); }
    public CardLook PopUp { get => _popUp; set => Set(ref _popUp, value); }
}
