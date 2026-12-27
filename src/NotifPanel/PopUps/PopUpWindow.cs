using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>What the pop-ups can say besides messages.</summary>
/// <param name="Muted">Time left, e.g. "14:58 left", or empty.</param>
/// <param name="Share">How much of the mute is left, from 1 down to 0.</param>
/// <param name="Waiting">Messages not seen in the panel yet.</param>
public sealed record PopUpStatus(string Muted, double Share, int Waiting, string Problem);

/// <summary>
/// What every pop-up style shares: showing messages for a while, and answering them. Never takes the keyboard, except
/// while you type a reply. See-through parts let clicks pass.
/// </summary>
public abstract class PopUpWindow : Window
{
    protected AppHost Host { get; }
    public ObservableCollection<CardVm> Cards { get; } = [];
    private ReplyBox? _replyBox;
    private nint _cameFrom;
    private (bool Muted, int Waiting, string Problem)? _told;
    private DateTime _tellUntil;

    protected PopUpWindow(AppHost host)
    {
        Host = host;
        (WindowStyle, AllowsTransparency, Background, ResizeMode) = (WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, Topmost, Focusable, UseLayoutRounding) = (false, false, true, false, true);
        SourceInitialized += (_, _) => Native.MakeToolWindow(this, neverFocus: true);
        Activated += (_, _) => _replyBox?.TakeKeyboard();
        Closed += (_, _) => { IsGone = true; Cards.Clear(); };
    }

    /// <summary>Where the window goes, in real screen pixels.</summary>
    protected abstract Box PlaceOn(MonitorInfo monitor);
    protected virtual int Most => 3;
    protected virtual bool NewestFirst => false;
    /// <summary>Whether a message goes away by itself after a few seconds.</summary>
    protected virtual bool Expires(CardVm card) => true;
    protected virtual TimeSpan FadeTime => TimeSpan.Zero;
    /// <summary>Muting takes the messages away, unless the style shows them in another way.</summary>
    protected virtual bool KeepsMuted => false;
    protected virtual bool HasMoreToShow => false;
    protected virtual void Arrived(CardVm card) { }
    /// <summary>The list of messages, or whether one is being answered, changed.</summary>
    protected virtual void Refresh() { }
    /// <param name="note">Worth saying now, for a few seconds. Otherwise empty.</param>
    protected virtual void ShowStatus(PopUpStatus status, string note) { }

    /// <summary>Another style took over.</summary>
    protected bool IsGone { get; private set; }

    protected bool IsReplying => Cards.Any(c => c.IsReplying);
    /// <summary>The newest one, for opening it with the panel key.</summary>
    public CardVm? Newest => Cards.MaxBy(c => c.Notice.SortTime);

    public void Pop(Notice notice)
    {
        var card = new CardVm(notice) { IsUrgent = Host.Center.IsUrgent(notice) };
        foreach (var c in Cards) c.IsNewestPopUp = false;
        card.IsNewestPopUp = true;
        Cards.Insert(NewestFirst ? 0 : Cards.Count, card);
        while (Cards.Count > Most)
        {
            // The oldest goes, but never the new one or one being answered. Where urgent ones stay up, they go last.
            var old = (NewestFirst ? Cards.Reverse() : Cards).Where(c => c != card && !c.IsReplying).ToList();
            Cards.Remove(old.Find(c => !c.IsUrgent || Expires(c)) ?? old[0]);
        }
        Appear();
        Arrived(card);
        Refresh();
        if (!Expires(card)) return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Seconds) };
        timer.Tick += async (_, _) =>
        {
            if ((IsMouseOver || card.IsReplying) && Cards.Contains(card)) return; // Wait while you're reading or answering it.
            timer.Stop();
            card.IsLeaving = true;
            if (FadeTime > TimeSpan.Zero) await Task.Delay(FadeTime);
            Remove(card);
        };
        timer.Start();
    }

    protected int Seconds => Math.Clamp(Host.Settings.BannerSeconds, 2, 60);

    /// <summary>Put the window in place and show it.</summary>
    protected void Appear()
    {
        var monitor = Monitors.Find(Host.Settings.MonitorId);
        var place = PlaceOn(monitor);
        Native.Place(this, Host.Quiet ? Native.FarAway : place.Left, place.Top, place.Width, place.Height);
        Show();
    }

    /// <summary>Take away pop-ups that shouldn't be there any more, e.g. after muting or opening the panel.</summary>
    /// <param name="keepReplies">Leave one that is being answered. Otherwise its text moves to the panel.</param>
    /// <param name="only">Which ones to take away; all of them if left out.</param>
    public void Clear(bool keepReplies = false, Func<Notice, bool>? only = null)
    {
        foreach (var card in Cards.ToList())
        {
            if ((keepReplies && (card.IsReplying || KeepsMuted)) || only?.Invoke(card.Notice) == false) continue;
            Cards.Remove(card);
            if (card.IsReplying && card.ReplyText.Trim().Length > 0) Host.GiveBack(card, card.ReplyText, "");
        }
        Tidy(goBack: false);
    }

    /// <summary>Forget messages that were cleared somewhere else, e.g. on the phone.</summary>
    public void Sync(IReadOnlyList<Notice> all)
    {
        if (Cards.Count == 0) return;
        var keys = all.Select(n => n.Key).ToHashSet();
        foreach (var card in Cards.Where(c => !keys.Contains(c.Notice.Key) && !c.IsReplying && c.ReplyNote.Length == 0 && !c.Notice.IsDemo).ToList()) Cards.Remove(card);
        Tidy(goBack: false);
    }

    protected void Remove(CardVm card)
    {
        var answering = card.IsReplying;
        Cards.Remove(card);
        Tidy(goBack: answering);
    }

    /// <summary>Once nothing is being answered, let go of the keyboard again; hide when empty.</summary>
    private void Tidy(bool goBack)
    {
        if (IsGone) return;
        if (!IsReplying)
        {
            _replyBox = null;
            if (goBack && IsActive && _cameFrom != 0) Native.SetForegroundWindow(_cameFrom);
            Native.SetNeverFocus(this, true);
        }
        Refresh();
        HideIfDone();
    }

    protected void HideIfDone() { if (Cards.Count == 0 && !HasMoreToShow) Hide(); }

    protected void StartReply(CardVm card)
    {
        if (card.IsReplying || !card.CanReply) return;
        if (!IsReplying) _cameFrom = Native.OtherWindowInFront();
        foreach (var other in Cards) other.IsReplying = false;
        card.ReplyNote = "";
        card.IsReplying = true;
        Native.SetNeverFocus(this, false);
        Refresh();
        if (!Host.Quiet) Native.BringToFront(this);
    }

    protected void ReplyOpened(ReplyBox box) => _replyBox = box;

    protected void SendReply(CardVm card)
    {
        if (!Host.SendReply(card, _cameFrom)) return;
        if (card.ReplyNote.Length == 0) Cards.Remove(card); // Otherwise leave it up so the note can be read.
        Tidy(goBack: card.ReplyNote == AppHost.Sending);
    }

    /// <summary>Show a note on a notification's pop-up, bringing it back if it has gone.</summary>
    public void Tell(Notice notice, string note)
    {
        if (Cards.All(c => c.Notice.Key != notice.Key)) Pop(notice);
        Cards.First(c => c.Notice.Key == notice.Key).ReplyNote = note;
        Refresh();
    }

    protected void CancelReply(CardVm card) => Tidy(goBack: true);

    protected static CardVm CardOf(object sender) => (CardVm)((FrameworkElement)sender).DataContext;
    protected void ReplyClicked(object sender, RoutedEventArgs e) { e.Handled = true; StartReply(CardOf(sender)); }
    protected void CloseClicked(object sender, RoutedEventArgs e) { e.Handled = true; Remove(CardOf(sender)); }
    protected void MessageClicked(object sender, MouseButtonEventArgs e) => StartReply(CardOf(sender));
    protected void OpenInPanel(object sender, MouseButtonEventArgs e) => Host.OpenToReply(CardOf(sender));

    /// <summary>Every second, and after any change.</summary>
    public void UpdateStatus(PopUpStatus status)
    {
        var now = (status.Muted.Length > 0, status.Muted.Length > 0 ? status.Waiting : 0, status.Problem);
        if (_told != null && _told != now && (now.Item1 || now.Problem.Length > 0)) _tellUntil = DateTime.Now.AddSeconds(Seconds + 2);
        _told = now;
        var note = DateTime.Now >= _tellUntil || Host.IsLooking ? ""
            : status.Muted.Length > 0 ? $"Muted, {status.Muted}{(status.Waiting > 0 ? $"  ·  {status.Waiting} waiting" : "")}"
            : status.Problem.Length > 0 ? "▲  " + status.Problem : "";
        ShowStatus(status, note);
    }

    protected static double Number(MonitorInfo monitor, double real) => real / monitor.Scale;
    protected static Box Corner(MonitorInfo m, PopUpSide side, double top, double width, double height)
    {
        var (w, h) = ((int)(width * m.Scale), (int)(height * m.Scale));
        var x = side switch { PopUpSide.Left => m.Work.Left, PopUpSide.Right => m.Work.Right - w, _ => (m.Work.Left + m.Work.Right - w) / 2 };
        var y = m.Work.Top + (int)(top * m.Scale);
        return new(x, y, x + w, Math.Min(m.Work.Bottom, y + h));
    }

    /// <summary>For tests: press Reply on the newest pop-up.</summary>
    internal CardVm TestReply()
    {
        var card = Newest!;
        StartReply(card);
        return card;
    }

    internal void TestSend(CardVm card) => SendReply(card);
    internal bool Has(CardVm card) => Cards.Contains(card);
}
