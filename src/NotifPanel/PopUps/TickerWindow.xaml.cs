using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>A news ticker just above the taskbar. Each message goes past once; urgent ones stop and wait.</summary>
public partial class TickerWindow : PopUpWindow
{
    private const double Speed = 90; // Per second.
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _next = new();
    private bool _moving;
    private string _note = "";

    public TickerWindow(AppHost host) : base(host)
    {
        InitializeComponent();
        List.ItemsSource = Cards;
        _next.Tick += (_, _) =>
        {
            if (IsMouseOver || IsReplying || Shown is not { IsUrgent: false } card) return;
            Remove(card);
        };
        IsVisibleChanged += (_, _) => { if (!IsVisible) Stop(); };
    }

    protected override int Most => 30;
    protected override bool Expires(CardVm card) => false; // They leave once they have gone past.
    protected override bool HasMoreToShow => _note.Length > 0;

    protected override Box PlaceOn(MonitorInfo m) =>
        new(m.Work.Left, Math.Max(m.Work.Top, m.Work.Bottom - (int)(330 * m.Scale)), m.Work.Right, m.Work.Bottom);

    /// <summary>One at a time without moving: easier to read in a game.</summary>
    private bool IsStill => Host.Settings.PopUpLook == CardLook.Compact || Host.Settings.ActiveModeId == AutoGaming.ModeId || Cards.Any(c => c.IsUrgent || c.ReplyNote.Length > 0) || IsReplying;

    /// <summary>The one the buttons are for.</summary>
    private CardVm? Shown => Cards.FirstOrDefault(c => c.IsReplying) ?? Cards.FirstOrDefault(c => c.IsUrgent) ?? Cards.FirstOrDefault();

    protected override void Refresh()
    {
        var (note, still, shown) = (_note.Length > 0 && !IsReplying, IsStill, Shown);
        Live.Text = $"LIVE · {Cards.Count}";
        Note.Text = _note;
        Note.Visibility = If(note);
        Live.Visibility = If(!note);
        Unmute.Visibility = If(note && Host.Mute.IsMuted);
        Reply.Visibility = If(!note && shown?.CanReply == true && !IsReplying);
        CloseIt.Visibility = If(!note && shown != null);
        Still.Visibility = If(!note && still);
        Which.Visibility = If(!note && still && Cards.Count > 1);
        View.Visibility = If(!note && !still);
        Which.Text = shown == null ? "" : $"{Cards.IndexOf(shown) + 1} of {Cards.Count}";
        if (Still.Content != shown || !_next.IsEnabled)
        {
            Still.Content = Answer.DataContext = shown;
            _next.Interval = TimeSpan.FromSeconds(Seconds);
            _next.Stop();
            if (still && shown != null) _next.Start();
        }
        if (!still) _next.Stop();
        Answer.Visibility = If(shown != null && (shown.IsReplying || shown.ReplyNote.Length > 0));
        if (!note && !still && Cards.Count > 0) Go(); else Stop();
    }

    private static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void Go()
    {
        if (_moving) return;
        _moving = true;
        UpdateLayout();
        // Pictures are taken once it has come in.
        Move.X = Host.Quiet ? 0 : View.ActualWidth;
        _clock.Restart();
        CompositionTarget.Rendering += Step;
    }

    private void Stop()
    {
        if (!_moving) return;
        _moving = false;
        CompositionTarget.Rendering -= Step;
    }

    private void Step(object? sender, EventArgs e)
    {
        var passed = Math.Min(0.1, _clock.Elapsed.TotalSeconds);
        _clock.Restart();
        if (IsMouseOver || Host.Quiet) return;
        Move.X -= Speed * passed;
        if (List.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement { ActualWidth: > 0 } first) return;
        var width = first.ActualWidth + first.Margin.Right;
        if (Move.X > -width) return;
        Move.X += width; // The rest keeps its place when the first one goes.
        Remove(Cards[0]);
    }

    /// <summary>While moving, the buttons are for the message nearest the left.</summary>
    private void ReplyNow(object sender, RoutedEventArgs e) { if (Shown is { } card) StartReply(card); }
    private void CloseNow(object sender, RoutedEventArgs e) { if (Shown is { } card) Remove(card); }
    private void UnmuteNow(object sender, RoutedEventArgs e) => Host.Unmute();

    protected override void ShowStatus(PopUpStatus status, string note)
    {
        var changed = note != _note;
        _note = note;
        if (note.Length > 0 && !IsVisible) Appear();
        if (changed) Refresh();
        HideIfDone();
    }
}
