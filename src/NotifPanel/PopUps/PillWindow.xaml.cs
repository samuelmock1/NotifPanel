using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>A black pill at the top of the screen that grows to show a message, and into a card when you point at it.</summary>
public partial class PillWindow : PopUpWindow
{
    private readonly Queue<CardVm> _arrivals = new();
    private readonly DispatcherTimer _next = new(), _leave = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private CardVm? _now;
    private bool _pointing;
    private PopUpStatus _status = new("", 0, 0, "");
    private string _note = "";
    private FrameworkElement? _showing;

    public PillWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        _next.Tick += (_, _) => NextArrival();
        _leave.Tick += (_, _) => { _leave.Stop(); _pointing = false; Refresh(); };
    }

    protected override int Most => 20;
    protected override bool Expires(CardVm card) => false;
    protected override bool KeepsMuted => true;
    protected override bool HasMoreToShow => _status.Muted.Length > 0 || _note.Length > 0;
    protected override Box PlaceOn(MonitorInfo m) => Corner(m, Host.Settings.PillSide, Host.Settings.PopUpTop, 440, 420);

    protected override void Arrived(CardVm card)
    {
        if (card.IsUrgent && !Host.Quiet)
            Shake.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimationUsingKeyFrames
            {
                KeyFrames = [new LinearDoubleKeyFrame(-6, KeyTime.FromPercent(0.15)), new LinearDoubleKeyFrame(6, KeyTime.FromPercent(0.4)), new LinearDoubleKeyFrame(-4, KeyTime.FromPercent(0.7)), new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1))],
                Duration = TimeSpan.FromMilliseconds(420)
            });
        _arrivals.Enqueue(card);
        if (_now == null) NextArrival();
    }

    private void NextArrival()
    {
        _next.Stop();
        _now = _arrivals.TryDequeue(out var card) ? card : null;
        if (_now != null)
        {
            // Hurry a little when more are waiting.
            _next.Interval = TimeSpan.FromSeconds(_arrivals.Count > 0 ? 2.5 : 5);
            _next.Start();
        }
        Refresh();
    }

    private CardVm? Shown => Cards.FirstOrDefault(c => c.IsReplying) ?? Cards.FirstOrDefault(c => c.ReplyNote.Length > 0) ?? Cards.FirstOrDefault(c => c.IsUrgent) ?? (_pointing && _now != null && Cards.Contains(_now) ? _now : Newest);

    protected override void Refresh()
    {
        if (_now != null && !Cards.Contains(_now)) { NextArrival(); return; }
        var shown = Shown;
        var open = shown != null && (_pointing || IsReplying || shown.IsUrgent || shown.ReplyNote.Length > 0);
        Pill.BorderBrush = (Brush)FindResource("Warning");
        Pill.BorderThickness = new(shown?.IsUrgent == true ? 2 : 0);
        if (open)
        {
            Open.DataContext = shown;
            Which.Text = Cards.Count > 1 ? $"1 of {Cards.Count}" : "";
            Become(OpenPart, 400, Open.ActualHeight > 0 ? Open.ActualHeight + 32 : 150, 28);
        }
        else if (_now != null) { Arriving.DataContext = _now; Become(Arriving, 380, 48, 24); }
        else if (_note.Length > 0 && _status.Muted.Length == 0) { Note.Text = _note; Become(Note, 400, 34, 17); }
        else if (_status.Muted.Length > 0)
        {
            MuteText.Text = _status.Muted + (_status.Waiting > 0 ? $"  ·  {_status.Waiting}" : "");
            Ring.StrokeDashArray = [_status.Share * Math.PI * 16 / 2, 100]; // Counted in line widths of 2.
            Become(Muted, _status.Waiting > 0 ? 180 : 150, 34, 17);
        }
        else if (Cards.Count > 0 && !Host.Settings.PillHides)
        {
            var apps = Cards.Select(c => c.App).Distinct().Take(5).Select(a => (Brush)new SolidColorBrush(Themes.ToColour(AppColours.Strong(a)))).ToList();
            Dots.ItemsSource = apps;
            Count.Text = Cards.Count.ToString();
            Become(Resting, 38 + apps.Count * 15 + Count.Text.Length * 8, 34, 17);
        }
        else Become(null, 0, 0, 0);
    }

    /// <summary>Change size smoothly, and swap what's inside.</summary>
    private void Become(FrameworkElement? part, double width, double height, double corner)
    {
        Pill.Visibility = part == null ? Visibility.Collapsed : Visibility.Visible;
        if (part == null) { _showing = null; return; }
        Pill.CornerRadius = new(corner);
        foreach (var other in new FrameworkElement[] { Resting, Arriving, OpenPart, Muted, Note }) other.Visibility = other == part ? Visibility.Visible : Visibility.Collapsed;
        if (Host.Quiet || _showing == null)
        {
            Pill.BeginAnimation(WidthProperty, null);
            Pill.BeginAnimation(HeightProperty, null);
            (Pill.Width, Pill.Height) = (width, height);
        }
        else
        {
            var ease = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(260);
            Pill.BeginAnimation(WidthProperty, new DoubleAnimation(width, time) { EasingFunction = ease });
            Pill.BeginAnimation(HeightProperty, new DoubleAnimation(height, time) { EasingFunction = ease });
        }
        if (_showing != part && !Host.Quiet) part.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        _showing = part;
    }

    private void OpenGrew(object sender, SizeChangedEventArgs e) { if (_showing == OpenPart) Become(OpenPart, 400, Open.ActualHeight + 32, 28); }

    private void Entered(object sender, MouseEventArgs e)
    {
        _leave.Stop();
        if (_pointing || Cards.Count == 0) return;
        _pointing = true;
        Refresh();
    }

    private void Exited(object sender, MouseEventArgs e) => _leave.Start();
    private void UnmuteNow(object sender, MouseButtonEventArgs e) => Host.Unmute();

    protected override void ShowStatus(PopUpStatus status, string note)
    {
        var changed = status.Muted != _status.Muted || status.Waiting != _status.Waiting || note != _note;
        (_status, _note) = (status, note);
        if (HasMoreToShow && !IsVisible && !Host.Panel.IsOpen) Appear();
        if (changed) Refresh();
        HideIfDone();
    }

    /// <summary>For tests: as if the mouse were on it.</summary>
    internal void TestPoint(bool pointing) { _pointing = pointing; Refresh(); }
}
