using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>One face in the dock: a person, a group chat, or everything that isn't from anybody.</summary>
public sealed class FaceVm(string name, string initials, bool isPerson, List<CardVm> cards, TimedMute? mute, double share)
{
    public string Name { get; } = name;
    public string Initials { get; } = initials;
    public bool IsPerson { get; } = isPerson;
    /// <summary>Newest first.</summary>
    public List<CardVm> Cards { get; } = cards;
    public CardVm Newest => Cards[0];
    /// <summary>A reply goes to the newest message, unless one is already being written.</summary>
    public CardVm ToAnswer => Cards.Find(c => c.IsReplying) ?? Newest;
    public int Count => Cards.Count;
    public TimedMute? Mute { get; } = mute;
    public bool IsMuted => Mute != null;
    public bool IsUrgent => Cards.Any(c => c.IsUrgent);
    public Brush Ring { get; } = new SolidColorBrush(mute != null ? Color.FromRgb(0x55, 0x58, 0x60) : Themes.ToColour(AppColours.Strong(cards[0].App)));
    /// <summary>How much of the ring is left. Counted in line widths of 3.</summary>
    public DoubleCollection MuteDash { get; } = [share * Math.PI * 47 / 3, 100];
    public string Tip => IsMuted ? $"{Name} is muted. Click to unmute." : IsPerson ? $"{Name}. Drag up to mute." : Name;
}

/// <summary>A row of faces above the clock. Point at one for everything from that person; drag it up to mute them.</summary>
public partial class DockWindow : PopUpWindow
{
    private const string Others = "Other apps";
    private const int MostFaces = 6;
    private readonly Dictionary<string, string> _initials = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<TimedMute, double> _lengths = [];
    private readonly DispatcherTimer _bubble = new(), _leave = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private string? _open;
    private string _note = "";
    private Point? _pressed;
    private bool _dragging;

    public DockWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        _bubble.Tick += (_, _) => { _bubble.Stop(); Bubble.Visibility = Visibility.Collapsed; };
        _leave.Tick += (_, _) => { _leave.Stop(); if (!IsMouseOver && !IsReplying) Open(null); };
        MouseEnter += (_, _) => _leave.Stop();
        MouseLeave += (_, _) => _leave.Start();
    }

    protected override int Most => 60;
    protected override bool NewestFirst => true;
    protected override bool Expires(CardVm card) => false; // A face stays until its messages are read or cleared.
    protected override bool KeepsMuted => true;
    protected override bool HasMoreToShow => _note.Length > 0;
    protected override Box PlaceOn(MonitorInfo m)
    {
        var (w, h) = ((int)(420 * m.Scale), (int)(600 * m.Scale));
        return new(m.Work.Right - w, Math.Max(m.Work.Top, m.Work.Bottom - h), m.Work.Right, m.Work.Bottom);
    }

    protected override void Arrived(CardVm card)
    {
        if (_open != null) return;
        Bubble.DataContext = card;
        Bubble.Visibility = Visibility.Visible;
        _bubble.Stop();
        _bubble.Interval = TimeSpan.FromSeconds(Seconds);
        _bubble.Start();
        if (!Host.Quiet) Bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }

    private string Letters(string name)
    {
        if (_initials.TryGetValue(name, out var known)) return known;
        return _initials[name] = Faces.Initials(name, _initials.Values);
    }

    protected override void Refresh()
    {
        if (_pressed != null) return;
        var people = Cards.GroupBy(c => Faces.Of(c.Notice) ?? "", StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var gone in _initials.Keys.Where(k => people.All(p => !p.Key.Equals(k, StringComparison.CurrentCultureIgnoreCase))).ToList()) _initials.Remove(gone);
        FaceVm Face(string name, string letters, bool person, List<CardVm> cards)
        {
            var mute = person ? Host.TimedMutes.Active.Find(m => cards.Any(c => m.Matches(c.Notice))) : null;
            var left = mute == null ? 0 : (mute.Until - DateTimeOffset.UtcNow).TotalMinutes;
            if (mute != null && !_lengths.ContainsKey(mute)) _lengths[mute] = Math.Max(1, left);
            return new(name, letters, person, cards, mute, mute == null ? 0 : left / _lengths[mute]);
        }
        var named = people.Where(p => p.Key.Length > 0).ToList();
        var faces = named.Take(named.Count > MostFaces || people.Count > named.Count ? MostFaces - 1 : MostFaces).Select(p => Face(p.Key, Letters(p.Key), true, [.. p])).ToList();
        var shown = faces.SelectMany(f => f.Cards).ToHashSet();
        var others = Cards.Where(c => !shown.Contains(c)).ToList();
        if (others.Count > 0) faces.Add(Face(Others, "···", false, others));
        faces.Reverse(); // The newest is nearest the corner.
        Row.ItemsSource = faces;

        // One being answered, or a reply that couldn't be sent, has to be seen.
        var open = faces.Find(f => f.Cards.Any(c => c.IsReplying)) ?? faces.Find(f => f.Name == _open) ?? faces.Find(f => f.Cards.Any(c => c.ReplyNote.Length > 0));
        _open = open?.Name;
        Card.DataContext = open;
        Card.Visibility = open != null ? Visibility.Visible : Visibility.Collapsed;
        if (open != null || (Bubble.DataContext is CardVm card && !Cards.Contains(card))) Bubble.Visibility = Visibility.Collapsed;
        Note.Text = _note;
        Note.Visibility = _note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void Open(string? name)
    {
        if (_open == name) return;
        _open = name;
        Refresh();
    }

    private static FaceVm FaceOf(object sender) => (FaceVm)((FrameworkElement)sender).DataContext;

    private void FaceEntered(object sender, MouseEventArgs e) { if (!_dragging && !IsReplying) Open(FaceOf(sender).Name); }

    private void FaceDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = e.GetPosition(this);
        ((UIElement)sender).CaptureMouse();
    }

    private void FaceMoved(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from || !FaceOf(sender).IsPerson) return;
        var by = e.GetPosition(this) - from;
        if (!_dragging && by.Length < 8) return;
        if (!_dragging)
        {
            _dragging = true;
            Card.Visibility = Bubble.Visibility = Visibility.Collapsed;
            MuteTargetText.Text = $"Mute {FaceOf(sender).Name} for 15 minutes";
            Targets.Visibility = Visibility.Visible;
        }
        var move = (TranslateTransform)((UIElement)sender).RenderTransform;
        (move.X, move.Y) = (by.X, by.Y);
        foreach (var target in new[] { MuteTarget, HideTarget })
            target.Background = (Brush)FindResource(IsOver(target, e) ? "ReplyBack" : "CardBack");
    }

    private static bool IsOver(FrameworkElement target, MouseEventArgs e)
    {
        var at = e.GetPosition(target);
        return at.X >= -20 && at.Y >= -4 && at.X <= target.ActualWidth + 20 && at.Y <= target.ActualHeight + 4;
    }

    private void FaceUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressed == null) return;
        var (face, wasDragging) = (FaceOf(sender), _dragging);
        var (mute, hide) = (wasDragging && IsOver(MuteTarget, e), wasDragging && IsOver(HideTarget, e));
        (_pressed, _dragging, _open) = (null, false, null);
        ((UIElement)sender).ReleaseMouseCapture();
        Targets.Visibility = Visibility.Collapsed;
        if (mute) Host.MuteOne(face.Name, "", 15);
        // For a group, the rule is about the chat and not whoever wrote last.
        else if (hide) Host.SuggestRule(face.Newest.Line.Where.Length > 0 && FilterRule.KnowsChat(face.Newest.Notice) ? FilterRule.ForChat(face.Newest.Notice) : FilterRule.ForSender(face.Newest.Notice));
        else if (face.Mute is { } muted) Host.EndMute(muted); // Clicked, or dragged out.
        else if (!wasDragging) _open = face.Name;
        Refresh();
    }

    private void ClearPerson(object sender, RoutedEventArgs e)
    {
        var cards = ((FaceVm)Card.DataContext).Cards;
        Host.Dismiss(cards.Select(c => c.Notice).ToList());
        foreach (var card in cards) Remove(card);
    }

    protected override void ShowStatus(PopUpStatus status, string note)
    {
        var changed = note != _note;
        _note = note;
        if (note.Length > 0 && !IsVisible) Appear();
        if (changed || Host.TimedMutes.Active.Count != _lengths.Count) Refresh();
        foreach (var over in _lengths.Keys.Where(m => !Host.TimedMutes.Active.Contains(m)).ToList()) _lengths.Remove(over);
        HideIfDone();
    }
}
