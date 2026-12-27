namespace NotifPanel.Core;

/// <summary>Saved between runs. Holds only keys (numbers and times), never message text.</summary>
public sealed class AppState
{
    public List<string> Dismissed { get; set; } = [];
    /// <summary>Snoozed cards and when they come back.</summary>
    public Dictionary<string, DateTimeOffset> Snoozed { get; set; } = [];
    /// <summary>Cards kept for later.</summary>
    public List<string> Pinned { get; set; } = [];
    /// <summary>Cards the user said aren't urgent.</summary>
    public List<string> NotUrgent { get; set; } = [];
}

/// <summary>The contents of history.dat, which is encrypted because it holds message text.</summary>
public sealed class HistoryData
{
    /// <summary>Anything older was cleared by the user and mustn't come back.</summary>
    public DateTimeOffset ClearedAt { get; set; }
    public List<Notice> Notices { get; set; } = [];
}

/// <summary>Holds the current notifications in memory and decides what the panel shows. Use from one thread.</summary>
public sealed class NoticeCenter(AppSettings settings, JsonFile<AppState>? stateFile = null, HiddenLog? hiddenLog = null, TimeProvider? clock = null, JsonFile<HistoryData>? historyFile = null)
{
    public const int MaxItems = 300;
    private const int MaxDismissed = 2000;
    public const int MaxHistory = 1000;
    private readonly HistoryData _history = (settings.KeepHistory ? historyFile?.Load() : null) ?? new HistoryData();
    private bool _historyChanged;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly List<Notice> _items = [];
    private readonly AppState _state = stateFile?.Load() ?? new AppState();

    public event Action? Changed;

    /// <summary>A new notification that should pop up: it is shown, and pop-ups are allowed right now.</summary>
    public event Action<Notice>? PopUp;

    /// <summary>Names of the apps heard from so far, hidden ones included, to help when filling in lists.</summary>
    public IReadOnlyList<string> AppsSeen => _items.Select(n => n.App).Distinct().Order().ToList();

    /// <summary>Everything in memory, hidden ones included, newest first. For previewing a rule.</summary>
    public IReadOnlyList<Notice> All => _items.OrderByDescending(n => n.Time).ToList();

    /// <summary>What the panel shows, newest first.</summary>
    public IReadOnlyList<Notice> Visible { get; private set; } = [];

    public void Add(Notice notice)
    {
        if (IsCopy(notice)) return;
        Remember(notice);
        // After a restart Windows still lists notifications already dismissed here; keep them away.
        if (notice.IsBacklog && _state.Dismissed.Contains(notice.Key)) return;
        _items.RemoveAll(n => n.Key == notice.Key);
        _items.Add(notice);
        if (_items.Count > MaxItems) _items.Remove(_items.OrderBy(IsPinned).ThenBy(n => n.Time).First());
        Refresh();
        if (ShouldPopUp(notice)) PopUp?.Invoke(notice);
    }

    /// <summary>The message on one device, and the key of its copy from the other.</summary>
    private readonly Dictionary<string, string> _copies = [];

    /// <summary>An app on both this PC and the iPhone sends everything twice. The first to arrive is kept.</summary>
    private bool IsCopy(Notice notice)
    {
        if (_copies.ContainsValue(notice.Key)) return true;
        if (_history.Notices.Exists(n => n.Key == notice.Key)) return false; // An update of one that is kept.
        // Dismissed ones too: the second copy can come later. Each message has one copy at most, so "ok" twice stays twice.
        var first = _history.Notices.Where(n => !_copies.ContainsKey(n.Key) && SameMessage.Is(n, notice)).MinBy(n => (n.Time - notice.Time).Duration());
        if (first == null) return false;
        _copies[first.Key] = notice.Key;
        if (_state.Dismissed.Contains(first.Key)) { _state.Dismissed.Add(notice.Key); stateFile?.Save(_state); }
        if (notice.AppId.Length == 0) return true;
        // The PC's copy knows which program to open.
        Notice Both(Notice n) => n with { AppId = notice.AppId, WindowsId = notice.WindowsId };
        var i = _items.FindIndex(n => n.Key == first.Key);
        if (i >= 0) _items[i] = Both(_items[i]);
        i = _history.Notices.FindIndex(n => n.Key == first.Key);
        _history.Notices[i] = Both(_history.Notices[i]);
        _historyChanged = true;
        Refresh();
        return true;
    }

    private void Remember(Notice notice)
    {
        // After a restart the phone still lists older ones; don't bring back what was cleared.
        if (notice.IsBacklog && notice.Time <= _history.ClearedAt) return;
        var old = _history.Notices.FindIndex(n => n.Key == notice.Key);
        if (old >= 0) _history.Notices.RemoveAt(old);
        _history.Notices.Add(notice);
        if (_history.Notices.Count > MaxHistory) _history.Notices.Remove(_history.Notices.OrderBy(IsPinned).ThenBy(n => n.Time).First());
        _historyChanged |= !notice.IsDemo;
    }

    /// <summary>Save history if it changed. Call every second or so, and before closing.</summary>
    public void SaveHistory()
    {
        if (!_historyChanged) return;
        _historyChanged = false;
        if (settings.KeepHistory)
            // Parts only repeats the other texts.
            historyFile?.Save(new HistoryData { ClearedAt = _history.ClearedAt, Notices = _history.Notices.Where(n => !n.IsDemo).Select(n => n with { Parts = [] }).ToList() });
    }

    /// <summary>Start or stop saving history. Stopping deletes the saved copy at once.</summary>
    public void KeepHistory(bool keep)
    {
        settings.KeepHistory = keep;
        if (!keep) historyFile?.Delete();
        _historyChanged = true;
        SaveHistory();
    }

    public bool IsPinned(Notice n) => _state.Pinned.Contains(n.Key);

    /// <summary>Keep a card at the top until it is unpinned, even after a restart. Only its key is saved here; its text is in the history.</summary>
    public void SetPinned(Notice n, bool pinned)
    {
        _state.Pinned.Remove(n.Key);
        if (pinned) _state.Pinned.Add(n.Key);
        stateFile?.Save(_state);
        Refresh();
    }

    public bool IsUrgent(Notice n) => Urgency.IsUrgent(n, settings) && !_state.NotUrgent.Contains(n.Key);

    /// <summary>The guess was wrong: list this card with the others.</summary>
    public void SetNotUrgent(Notice n)
    {
        _state.NotUrgent.Add(n.Key);
        if (_state.NotUrgent.Count > MaxItems) _state.NotUrgent.RemoveAt(0);
        stateFile?.Save(_state);
        Refresh();
    }

    /// <summary>
    /// Only new, visible notifications pop up. VIPs and urgent words do so even while everything is muted, in quiet hours
    /// or in a mode without pop-ups, but not while that person is muted themselves.
    /// Do not disturb stops everything.
    /// </summary>
    private bool ShouldPopUp(Notice n) =>
        settings.Banners && !n.IsBacklog && settings.ActiveModeId != FocusMode.DoNotDisturbId && !_state.Snoozed.ContainsKey(n.Key) &&
        (Filters.IsVip(n, settings) || Urgency.HasWord(n, settings) ||
         (settings.ActiveMode.LetsPopUp(n) && !new MuteTimer(settings, clock).IsMuted && !QuietHours.IsNow(settings, clock))) &&
        !new TimedMutes(settings, clock).IsMuted(n) &&
        Filters.Decide(n, settings).Shown;

    /// <summary>When each snoozed card that is still held comes back.</summary>
    public IReadOnlyList<DateTimeOffset> Snoozed => _items.Where(n => _state.Snoozed.ContainsKey(n.Key)).Select(n => _state.Snoozed[n.Key]).Order().ToList();

    /// <summary>Put a card away for a while. Only its key is saved, never its text.</summary>
    public void Snooze(Notice notice, int minutes)
    {
        _state.Snoozed[notice.Key] = _clock.GetUtcNow().AddMinutes(Math.Clamp(minutes, 1, MuteTimer.MaxMinutes));
        stateFile?.Save(_state);
        Refresh();
    }

    /// <summary>Bring back cards whose snooze has ended. Call every second or so.</summary>
    public void WakeDue() => Wake(_state.Snoozed.Where(s => s.Value <= _clock.GetUtcNow()).Select(s => s.Key).ToList(), popUp: true);

    public void WakeAll() => Wake(_state.Snoozed.Keys.ToList(), popUp: false);

    private void Wake(List<string> keys, bool popUp)
    {
        if (keys.Count == 0) return;
        var back = new List<Notice>();
        foreach (var key in keys)
        {
            _state.Snoozed.Remove(key);
            var i = _items.FindIndex(n => n.Key == key);
            if (i < 0) continue;
            _items[i] = _items[i] with { BackAt = _clock.GetUtcNow(), IsBacklog = false };
            back.Add(_items[i]);
        }
        stateFile?.Save(_state);
        Refresh();
        if (popUp) foreach (var n in back.Where(ShouldPopUp)) PopUp?.Invoke(n);
    }

    /// <summary>Past notifications, dismissed ones included, that contain every word typed. Newest first.</summary>
    public IReadOnlyList<Notice> Search(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _history.Notices.Where(n => words.All(w => $"{n.App}\n{n.Title}\n{n.Subtitle}\n{n.Text}".Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(n => n.Time).ToList();
    }

    public void ClearHistory()
    {
        _history.Notices.Clear();
        _history.ClearedAt = _clock.GetUtcNow();
        historyFile?.Delete();
        _historyChanged = true;
        SaveHistory();
    }

    public void Dismiss(IEnumerable<Notice> notices)
    {
        foreach (var n in notices.ToList())
        {
            _items.RemoveAll(i => i.Key == n.Key);
            _state.Pinned.Remove(n.Key);
            if (!n.IsDemo && !_state.Dismissed.Contains(n.Key)) _state.Dismissed.Add(n.Key);
            if (_copies.TryGetValue(n.Key, out var copy) && !_state.Dismissed.Contains(copy)) _state.Dismissed.Add(copy);
        }
        if (_state.Dismissed.Count > MaxDismissed)
            _state.Dismissed.RemoveRange(0, _state.Dismissed.Count - MaxDismissed);
        stateFile?.Save(_state);
        Refresh();
    }

    /// <summary>Forget the current cards, e.g. when switching source. History stays, apart from made-up ones.</summary>
    public void Reset()
    {
        _items.Clear();
        _history.Notices.RemoveAll(n => n.IsDemo);
        Refresh();
    }

    /// <summary>
    /// Put back pinned cards, and the iPhone's notifications of the last day that weren't dismissed here. The iPhone doesn't always send them again,
    /// for example after this app restarts. Nothing pops up.
    /// </summary>
    /// <returns>How many came back.</returns>
    public int Restore(bool fromIPhone = true)
    {
        var since = _clock.GetUtcNow().AddDays(-1);
        var back = _history.Notices.Where(n => !n.IsDemo && (IsPinned(n) || fromIPhone && n.SourceApp == NoticeParser.IPhone && n.Time > since) && !_state.Dismissed.Contains(n.Key) && _items.All(i => i.Key != n.Key))
            .OrderByDescending(IsPinned).ThenByDescending(n => n.Time).Take(Math.Max(0, MaxItems - _items.Count)).ToList();
        _items.AddRange(back.Select(n => n with { IsBacklog = true }));
        if (back.Count > 0) Refresh();
        return back.Count;
    }

    /// <summary>Work out again what should be visible. Call after settings change.</summary>
    public void Refresh()
    {
        var decided = _items.Select(n => (Notice: n, Decision: Filters.Decide(n, settings))).ToList();
        Visible = decided.Where(d => d.Decision.Shown && !_state.Snoozed.ContainsKey(d.Notice.Key)).Select(d => d.Notice).OrderByDescending(n => n.SortTime).ToList();
        hiddenLog?.Record(decided.Where(d => !d.Decision.Shown));
        Changed?.Invoke();
    }
}
