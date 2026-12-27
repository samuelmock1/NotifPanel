using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotifPanel.Core;

namespace NotifPanel;

public partial class PanelWindow : Window
{
    private static readonly Duration SlideTime = TimeSpan.FromMilliseconds(180), RiseTime = TimeSpan.FromMilliseconds(180), AppearTime = TimeSpan.FromMilliseconds(80), SinkTime = TimeSpan.FromMilliseconds(170);
    /// <summary>How far it rises when it opens with the Start menu.</summary>
    private const double Rise = 60;
    private bool _rises;
    private readonly AppHost _host;
    private bool _open;
    private PanelEdge _edge;
    private long _closedByClickAway;

    /// <param name="asWindow">An ordinary window instead of a panel at the side of the screen.</param>
    public PanelWindow(AppHost host, bool asWindow = false)
    {
        (_host, _isWindow) = (host, asWindow);
        InitializeComponent();
        Inside.SizeChanged += (_, _) => FitHero();
        // Once at once, and once when all of the new theme is there.
        Hero.ShapeChanged += () => { FitHero(); Dispatcher.BeginInvoke(FitHero, System.Windows.Threading.DispatcherPriority.Loaded); };
        ShowActivated = !host.Quiet;
        DataContext = host.PanelVm;
        if (asWindow) { PreviewTextInput += TypedAnywhere; BecomeWindow(); return; }
        SourceInitialized += (_, _) => Native.MakeToolWindow(this, neverFocus: false);
        PreviewTextInput += TypedAnywhere;
        KeyDown += (_, e) => { if (e.Key != Key.Escape) return; if (IsSearching) EndSearch(); else SlideOut(); };
        Closing += (_, e) => { e.Cancel = true; SlideOut(); }; // Alt+F4 only hides it.
        Deactivated += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (!_open || IsActive || !_host.Settings.CloseOnClickAway) return;
            ClickedAway();
        });
    }

    /// <summary>In a picture theme the title and buttons are on the picture, so the ordinary ones go.</summary>
    private void FitHero()
    {
        var room = Hero.Fit(Inside.ActualWidth, Inside.ActualHeight);
        Themes.SetNarrow(Root, Inside.ActualWidth is > 0 and < 344);
        var padding = Parts.TryFindResource("PanelPadding") is Thickness p ? p : default;
        HeroRoom.Height = room is { } r ? Math.Max(0, r - padding.Top) : 0;
        foreach (var part in new FrameworkElement[] { Header, ModeAndOrder })
            if (room != null) part.Visibility = Visibility.Collapsed; else part.ClearValue(VisibilityProperty);
        ClearBeside.Visibility = room != null && !Hero.HasClearAll ? Visibility.Visible : Visibility.Collapsed;
        // Messages about muting and so on come straight under the picture.
        if (Parts.Children.IndexOf(Status) < Parts.Children.IndexOf(Widgets) != (room != null))
        {
            Parts.Children.Remove(Status);
            Parts.Children.Insert(Parts.Children.IndexOf(Widgets) + (room != null ? 0 : 1), Status);
        }
        Stem.Visibility = Hero.Shape == Shape.Lotus ? Visibility.Visible : Visibility.Collapsed;
        StretchStem();
        // The picture follows the panel's round corners. A window has its own.
        var corner = _isWindow || Parts.TryFindResource("PanelCorner") is not CornerRadius c ? 0 : Math.Max(0, c.TopLeft - 1);
        Hero.Clip = room != null && Hero.IsWide ? new RectangleGeometry(new(-5000, 0, 10000, 5000)) : room == null || corner == 0 ? null : new RectangleGeometry(new(0, 0, Inside.ActualWidth, 5000), corner, corner);
    }

    /// <summary>Lotus: the stem goes on beside the messages, to the last one or the end of what is showing.</summary>
    private void StretchStem()
    {
        if (Stem.Visibility != Visibility.Visible || !Scroller.IsDescendantOf(Inside)) return;
        double From(FrameworkElement part, double down) => part.TranslatePoint(new(0, down), Inside).Y;
        var from = Hero.IsVisible || Header.Visibility != Visibility.Visible ? Hero.StemFoot : From(Header, Header.ActualHeight) + 2;
        var to = IsSearching ? From(ListArea, ListArea.ActualHeight) : From(Scroller, Math.Min(Scroller.ViewportHeight, Scroller.ExtentHeight - Scroller.VerticalOffset - 24));
        Stem.Stretch(from, Math.Max(from + 24, to));
    }

    /// <summary>The wheel moves the paper slips sideways, as long as there are more, and otherwise the whole list.</summary>
    private void SlipsWheel(object sender, MouseWheelEventArgs e)
    {
        var slips = (ScrollViewer)sender;
        e.Handled = true;
        if (e.Delta < 0 ? slips.HorizontalOffset < slips.ScrollableWidth : slips.HorizontalOffset > 0) slips.ScrollToHorizontalOffset(slips.HorizontalOffset - e.Delta);
        else GroupList.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    /// <summary>For tests: as if the mouse were on a card.</summary>
    internal bool TestPoint(int which, bool on)
    {
        static IEnumerable<ThemeBox> All(DependencyObject inside)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
            {
                var child = VisualTreeHelper.GetChild(inside, i);
                if (child is ThemeBox box && ThemeBox.GetLitAfter(box) >= 0 && box.IsVisible) yield return box;
                foreach (var more in All(child)) yield return more;
            }
        }
        if (All(GroupList).ElementAtOrDefault(which) is not { } card) return false;
        ThemeBox.SetLit(card, on);
        return true;
    }

    public bool IsOpen => _open;
    /// <summary>By the click that is being made now.</summary>
    public bool JustClosed => Environment.TickCount64 - _closedByClickAway < 300;

    internal void ClickedAway()
    {
        _closedByClickAway = Environment.TickCount64;
        SlideOut();
    }

    /// <summary>For tests: fully arrived.</summary>
    internal bool Resting => Slide.X == 0 && Slide.Y == 0 && Root.Opacity == 1;

    /// <summary>It opened by itself beside the Start menu, and hasn't been clicked yet.</summary>
    public bool IsWithStart { get; private set; }

    /// <summary>Call when the Start menu closes. If you clicked the panel, it stays, like any other time.</summary>
    public void StartClosed()
    {
        if (IsWithStart && !IsActive) SlideOut();
        IsWithStart = false;
    }

    /// <summary>Open beside the Start menu, leaving the keyboard with it so you can still type to search.</summary>
    public void OpenWithStart(Box place, PanelEdge edge)
    {
        if (_open) return;
        IsWithStart = true;
        Open(place, edge, keyboard: false);
    }

    /// <summary>Start changed size, e.g. because Phone Link's part was hidden.</summary>
    public void MoveWithStart(Box place, PanelEdge edge)
    {
        if (!_open || !IsWithStart || _host.Quiet) return;
        _edge = edge;
        Native.Place(this, place.Left, place.Top, place.Width, place.Height);
    }

    /// <summary>The window that was in use when the panel opened, e.g. a game.</summary>
    public nint CameFrom { get; private set; }

    public void Toggle()
    {
        if (_open) SlideOut();
        // Clicking the tray icon first closes the panel (a click away); don't open it straight back up.
        else if (!JustClosed) SlideIn();
    }

    /// <param name="on">Which monitor, if not the chosen one.</param>
    public void SlideIn(MonitorInfo? on = null)
    {
        IsWithStart = false;
        var (monitor, edge) = (on ?? Monitors.Find(_host.Settings.MonitorId), _host.Settings.Edge);
        var width = WidthOn(monitor);
        var x = edge == PanelEdge.Left ? monitor.Work.Left : monitor.Work.Right - width;
        Open(new(x, monitor.Work.Top, x + width, monitor.Work.Bottom), edge, keyboard: true);
    }

    public int WidthOn(MonitorInfo monitor) => (int)((double)FindResource("PanelWidth") * monitor.Scale);

    private void Open(Box place, PanelEdge edge, bool keyboard)
    {
        _edge = edge;
        ShowActivated = keyboard && !_host.Quiet;
        if (!_open) Reset(rises: !keyboard);
        Native.Place(this, _host.Quiet ? Native.FarAway : place.Left, place.Top, place.Width, place.Height);
        if (!_open)
        {
            CameFrom = keyboard ? Native.OtherWindowInFront() : 0; // The Start menu isn't worth going back to.
            _host.PanelVm.CommandNote = "";
            // Only the contents slide, inside a see-through window, so nothing shows on the monitor next door.
            _open = true;
            _leaving = false;
            Show();
            if (_rises)
            {
                Slide.BeginAnimation(TranslateTransform.YProperty, Ease(0, RiseTime, EasingMode.EaseOut));
                Root.BeginAnimation(OpacityProperty, Ease(1, AppearTime, EasingMode.EaseOut));
            }
            else Slide.BeginAnimation(TranslateTransform.XProperty, Ease(0, SlideTime, EasingMode.EaseOut));
        }
        if (_host.Quiet || !keyboard) return;
        Native.BringToFront(this);
        // So you can type a command straight away, unless a half-typed reply is waiting.
        if (_host.PanelVm.Groups.SelectMany(g => g.Drawn).OfType<CardVm>().FirstOrDefault(c => c.IsReplying) is { } waiting)
            Dispatcher.BeginInvoke(() => FindReply(GroupList, waiting)?.TakeKeyboard(), System.Windows.Threading.DispatcherPriority.Loaded);
        else FocusCommandBox();
    }

    /// <summary>
    /// While closed, wait beyond the edge of the screens, already drawn. Drawing every card takes a moment, and
    /// doing that only once the Start menu opened made the panel arrive noticeably after it.
    /// </summary>
    public void Park()
    {
        if (_open) return;
        ShowActivated = false;
        var monitor = Monitors.Find(_host.Settings.MonitorId);
        Native.Place(this, Native.FarAway, monitor.Work.Top, WidthOn(monitor), monitor.Work.Bottom - monitor.Work.Top);
        Reset(rises: true);
        Show();
    }

    /// <summary>Ready to come in. Nearly see-through rather than fully, or Windows would skip drawing it.</summary>
    private void Reset(bool rises)
    {
        _rises = rises;
        Slide.BeginAnimation(TranslateTransform.XProperty, null);
        Slide.BeginAnimation(TranslateTransform.YProperty, null);
        Root.BeginAnimation(OpacityProperty, null);
        (Slide.X, Slide.Y, Root.Opacity) = rises ? (0d, Rise, 0.01) : (OffScreen, 0d, 1d);
    }


    /// <summary>Start has gone completely, so be gone at the same moment, however far the fading got.</summary>
    public void StartGone()
    {
        if (IsWithStart && _open && !IsActive && Native.OtherWindowInFront() != 0) SlideOut();
        if (!_open && _rises && _leaving) Leave();
    }

    private bool _leaving;

    private void Leave()
    {
        if (!_leaving || _open) return;
        _leaving = false;
        Hide(); // So Windows gives the keyboard back to the program you were using.
        if (_host.AsWindow == null) _host.PanelVm.DrawFewer(); // Or the window would jump back to the top.
        _host.TidySoon();
        Dispatcher.BeginInvoke(Park, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public void SlideOut()
    {
        if (!_open) return;
        _open = false;
        _leaving = true;
        CloseSearch();
        CloseAsk();
        _host.PanelVm.Seen();
        var last = _rises ? Ease(0, SinkTime, EasingMode.EaseIn) : Ease(OffScreen, SlideTime, EasingMode.EaseIn);
        last.Completed += (_, _) => Leave();
        if (_rises)
        {
            Slide.BeginAnimation(TranslateTransform.YProperty, Ease(Rise, SinkTime, EasingMode.EaseIn));
            Root.BeginAnimation(OpacityProperty, last);
        }
        else Slide.BeginAnimation(TranslateTransform.XProperty, last);
    }

    private double OffScreen =>
        (double)FindResource("PanelWidth") * (_edge == PanelEdge.Left ? -1 : 1);

    /// <summary>Test pictures don't wait for movement, so a busy PC can't catch the panel halfway.</summary>
    private DoubleAnimation Ease(double to, Duration time, EasingMode easing) =>
        new(to, _host.Quiet ? TimeSpan.FromMilliseconds(1) : time) { EasingFunction = new CubicEase { EasingMode = easing } };

    private static T Vm<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    private void CopyAgain(object sender, RoutedEventArgs e) => ClipboardWidget.Copy(Vm<CopiedVm>(sender).Text);
    private void ClearCopied(object sender, RoutedEventArgs e) => _host.Clipboard?.Clear();
    private void PinCard(CardVm card) => _host.Center.SetPinned(card.Notice, !card.IsPinned);
    private void DismissCard(CardVm card) => _host.Dismiss(card.Notice);

    private void StartReply(CardVm card)
    {
        card.ReplyNote = "";
        card.IsReplying = !card.IsReplying;
    }

    private void FocusCommandBox() => Dispatcher.BeginInvoke(() => CommandBox.Focus());

    private void ReplyCancelled(CardVm card)
    {
        // Only after Esc. If you clicked something else, leave the keyboard there.
        if (Keyboard.FocusedElement is TextBox box && box.DataContext == card) FocusCommandBox();
    }

    /// <summary>Typing while no box has the keyboard, e.g. after clicking a button, goes into the command box.</summary>
    private void TypedAnywhere(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox || e.Text.Length == 0 || char.IsControl(e.Text[0])) return;
        CommandBox.Focus();
        CommandBox.AppendText(e.Text);
        CommandBox.CaretIndex = CommandBox.Text.Length;
        e.Handled = true;
    }

    private Action<int>? _asked;

    /// <summary>Ask for a length of time at the top of the panel.</summary>
    public void AskTime(string question, Action<int> choose)
    {
        _asked = choose;
        AskText.Text = question;
        System.Windows.Automation.AutomationProperties.SetName(AskBox, question);
        (AskBox.Text, AskNote.Text) = ("", "Such as 45 minutes, 2 hours or 1 day");
        AskRow.Visibility = Visibility.Visible;
        // Once the menu has closed and given the keyboard back.
        if (!_host.Quiet) Dispatcher.BeginInvoke(() => { Activate(); AskBox.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>For tests: type an answer and press OK.</summary>
    internal bool TestAnswer(string text) { AskBox.Text = text; AskAnswered(this, new()); return AskRow.Visibility != Visibility.Visible; }

    private void AskAnswered(object sender, RoutedEventArgs e)
    {
        if (Commands.ReadTime(AskBox.Text) is not { } minutes) { AskNote.Text = Menus.TimeHelp; return; }
        var choose = _asked;
        CloseAsk();
        choose?.Invoke(minutes);
        if (IsInView && !_host.Quiet) FocusCommandBox();
    }

    private void AskCancelled(object sender, RoutedEventArgs e) { CloseAsk(); if (!_host.Quiet) FocusCommandBox(); }

    private void AskKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AskAnswered(sender, e);
        else if (e.Key == Key.Escape) AskCancelled(sender, e);
        else return;
        e.Handled = true;
    }

    private void CloseAsk() { AskRow.Visibility = Visibility.Collapsed; _asked = null; }

    private void OpenCard(CardVm card) => _host.OpenCard(card);
    internal void BeginReply(CardVm card) => StartReply(card);

    private void EndMute(object sender, RoutedEventArgs e) => _host.EndMute(Vm<TimedMuteVm>(sender).Mute);

    private void CommandKey(object sender, KeyEventArgs e)
    {
        var vm = _host.PanelVm;
        if (e.Key == Key.Escape && (vm.CommandText.Length > 0 || vm.CommandNote.Length > 0)) (vm.CommandText, vm.CommandNote) = ("", "");
        else if (e.Key == Key.Enter && vm.CommandText.Trim().Length > 0)
        {
            (var done, vm.CommandNote) = _host.RunCommand(vm.CommandText);
            if (done) vm.CommandText = "";
        }
        else return;
        e.Handled = true;
    }

    private void SendReply(CardVm card)
    {
        if (_host.SendReply(card, CameFrom) && IsInView && !_host.Quiet) FocusCommandBox();
    }

    private void ClearGroup(object sender, RoutedEventArgs e) => _host.Dismiss(Vm<GroupVm>(sender).Cards.Select(c => c.Notice).ToList());
    private void ClearChat(object sender, RoutedEventArgs e) => _host.Dismiss(Vm<ChatVm>(sender).Cards.Select(c => c.Notice).ToList());
    private void ToggleChat(object sender, RoutedEventArgs e) => _host.SetChatCollapsed(Vm<ChatVm>(sender).Name, !Vm<ChatVm>(sender).IsCollapsed);
    private void ClearAll(object sender, RoutedEventArgs e) => _host.Dismiss(_host.Center.Visible.Where(n => !_host.Center.IsPinned(n)).ToList());
    private void OpenSettings(object sender, RoutedEventArgs e) => _host.OpenSettings();
    private void Refresh(object sender, RoutedEventArgs e) => _ = _host.RefreshAsync();
    private void OpenGuide(object sender, RoutedEventArgs e) => _host.OpenGuide();
    private void RefreshWithoutPhoneLink(object sender, RoutedEventArgs e) => _ = _host.RefreshAsync(closePhoneLink: true);
    /// <summary>The history is shown in place of the cards.</summary>
    internal bool IsSearching { get; private set; }

    private void ShowSearch(bool on)
    {
        IsSearching = on;
        (Listing.Visibility, Finding.Visibility) = on ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
    }

    private void OpenHistory(object sender, RoutedEventArgs e)
    {
        if (IsSearching) { EndSearch(); return; }
        ShowSearch(true);
        ShowFound();
        if (!_host.Quiet) Dispatcher.BeginInvoke(() => SearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    internal void SearchHistory(string text) { OpenHistory(this, new()); SearchBox.Text = text; }

    private const int MostFound = 50;

    internal void ShowFound()
    {
        var found = _host.Center.Search(SearchBox.Text);
        FoundList.ItemsSource = found.Take(MostFound).Select(n => new CardVm(n) { IsNew = false }).ToList();
        FoundCount.Text = found.Count == 0 ? SearchBox.Text.Trim().Length > 0 ? "Nothing found." : "Nothing yet."
            : found.Count > MostFound ? $"{found.Count} found, showing the newest {MostFound}." : $"{found.Count} found.";
        FoundScroller.ScrollToTop();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) { if (IsSearching) ShowFound(); }
    private void EndSearch(object sender, RoutedEventArgs e) => EndSearch();
    private void EndSearch() { CloseSearch(); FocusCommandBox(); }

    private void CloseSearch()
    {
        if (!IsSearching) return;
        ShowSearch(false);
        SearchBox.Clear();
        FoundList.ItemsSource = null;
    }
    private void StopTimer(object sender, RoutedEventArgs e) => _host.StopTimer();
    private void PressMusic(object sender, RoutedEventArgs e) => _ = Vm<MusicVm>(sender).Press((MusicButton)((Button)sender).Tag);
    private void OpenWeatherSite(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Weather.Site) { UseShellExecute = true });
    private void OpenAlerts(object sender, RoutedEventArgs e) => _host.OpenSettings("Alerts");
    private void WakeAll(object sender, RoutedEventArgs e) => _host.Center.WakeAll();
    private void Unmute(object sender, RoutedEventArgs e) => _host.Unmute();
    private void OpenMuteMenu(object sender, RoutedEventArgs e) => OpenMenu(sender, Menus.Mute(_host));

    private void OpenModeMenu(object sender, RoutedEventArgs e) => OpenMenu(sender, Menus.Modes(_host));

    private void PickMode(object sender, RoutedEventArgs e)
    {
        if (Vm<ChoiceVm>(sender).Id is { Length: > 0 } id) _host.SetMode(id); else OpenModeMenu(sender, e);
    }

    private void PickOrder(object sender, RoutedEventArgs e) => _host.SetOrder(Enum.Parse<PanelOrder>(Vm<ChoiceVm>(sender).Id));

    private void GoToTab(object sender, RoutedEventArgs e)
    {
        if (IsSearching) { CloseSearch(); UpdateLayout(); }
        var tab = Vm<TabVm>(sender);
        if (tab.Group.IsCollapsed) _host.SetCollapsed(tab.Group.App, false);
        _host.PanelVm.DrawUpTo(tab.Group, tab.Card);
        UpdateLayout();
        if (PlaceOf(tab) is { } top) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + top);
    }

    /// <summary>How far a tab's first card is from the top of what is showing.</summary>
    private double? PlaceOf(TabVm tab)
    {
        if (GroupList.ItemContainerGenerator.ContainerFromItem(tab.Group) is not FrameworkElement group) return null;
        if (!tab.Group.IsInReach || tab.Card != null && tab.Group.IsExpanded && !tab.Group.Drawn.Contains(tab.Group.RowOf(tab.Card))) return null; // Further down than what is drawn.
        var target = tab.Card == null ? group : Find(group, tab.Group.RowOf(tab.Card)) ?? group;
        return target.IsDescendantOf(Scroller) ? target.TransformToAncestor(Scroller).Transform(default).Y : null;
    }

    /// <summary>Scroll to a card.</summary>
    public void Reveal(CardVm card)
    {
        if (_host.PanelVm.Groups.FirstOrDefault(g => g.Cards.Contains(card)) is { } group) _host.PanelVm.DrawUpTo(group, card);
        Dispatcher.BeginInvoke(() => Find(GroupList, card)?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>For tests.</summary>
    internal double Reach { get => Scroller.ScrollableHeight; set => Scroller.ScrollToVerticalOffset(value); }

    /// <summary>Where a card is being answered: on the card, or below a row of paper slips.</summary>
    private static ReplyBox? FindReply(DependencyObject inside, CardVm card)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
        {
            var child = VisualTreeHelper.GetChild(inside, i);
            if (child is ReplyBox { IsVisible: true } box && box.DataContext == card) return box;
            if (FindReply(child, card) is { } found) return found;
        }
        return null;
    }

    private static FrameworkElement? Find(DependencyObject inside, object context)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
        {
            var child = VisualTreeHelper.GetChild(inside, i);
            if (child is CardView or SlipView && child is FrameworkElement view && view.DataContext == context) return view;
            if (context is ChatVm && child is ContentPresenter heading && heading.Content == context) return heading;
            if (Find(child, context) is { } found) return found;
        }
        return null;
    }

    /// <summary>Draws more cards when the end comes near, and marks the tab of the part in view.</summary>
    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource != Scroller) return; // The boxes to type in report their own scrolling too.
        StretchStem();
        if ((IsInView || Scroller.VerticalOffset == 0) && Scroller.ScrollableHeight - Scroller.VerticalOffset < Scroller.ViewportHeight && _host.PanelVm.DrawMore()) return;
        if (Themes.Now.Shape != Shape.Binder) return;
        var tabs = _host.PanelVm.Tabs;
        var atEnd = Scroller.ScrollableHeight > 0 && Scroller.VerticalOffset >= Scroller.ScrollableHeight - 1;
        var current = atEnd ? tabs.LastOrDefault() : tabs.LastOrDefault(t => PlaceOf(t) <= 20) ?? tabs.FirstOrDefault();
        foreach (var t in tabs) t.IsCurrent = t == current;
    }

    private void OpenOrderMenu(object sender, RoutedEventArgs e) => OpenMenu(sender, Menus.Orders(_host));

    private void ToggleGroup(object sender, RoutedEventArgs e) => _host.SetCollapsed(Vm<GroupVm>(sender).App, !Vm<GroupVm>(sender).IsCollapsed);

    private void OpenCardMenu(CardVm card, UIElement button) => OpenMenu(button, Menus.Card(_host, card));

    private static void OpenMenu(object button, IEnumerable<Control> items)
    {
        var menu = Menus.New();
        (menu.PlacementTarget, menu.Placement) = ((UIElement)button, PlacementMode.Bottom);
        foreach (var item in items) menu.Items.Add(item);
        menu.IsOpen = true;
    }
}

/// <summary>Hides an element when its text is empty.</summary>
public sealed class TextToVisibility : IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
