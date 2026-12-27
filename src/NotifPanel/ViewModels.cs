using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>One part of the PC health widget.</summary>
public sealed class HealthVm(string name) : Observable
{
    private int _percent;
    private string _detail = "", _tip = "";
    private bool _isHigh;
    public string Name { get; } = name;
    public int Percent { get => _percent; private set => Set(ref _percent, value); }
    public string Detail { get => _detail; private set => Set(ref _detail, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }
    public bool IsHigh { get => _isHigh; private set => Set(ref _isHigh, value); }
    public void Show(HealthPart p) => (Percent, Detail, Tip, IsHigh) = (p.Percent, p.Detail, p.Tip, p.IsHigh);
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    /// <summary>Change a list to match another with as few moves as possible, so a half-typed reply isn't disturbed.</summary>
    protected static void Sync<T>(ObservableCollection<T> list, IReadOnlyList<T> target)
    {
        var keep = target.ToHashSet();
        for (var i = list.Count - 1; i >= 0; i--)
            if (!keep.Contains(list[i])) list.RemoveAt(i);
        for (var i = 0; i < target.Count; i++)
        {
            if (i < list.Count && Equals(list[i], target[i])) continue;
            var old = list.IndexOf(target[i]);
            if (old >= 0) list.Move(old, i);
            else list.Insert(i, target[i]);
        }
    }
}

/// <summary>One notification card.</summary>
public sealed class CardVm(Notice notice, CardVm? before = null) : Observable
{
    public Notice Notice { get; } = notice;
    private bool _isReplying = before?.IsReplying ?? false;
    private string _replyText = before?.ReplyText ?? "";
    private string _replyNote = "";

    public string App => Notice.App;
    public System.Windows.Media.ImageSource Icon => AppIcons.For(App);
    /// <summary>The message without line breaks, for the compact layout.</summary>
    public string OneLine => Text.ReplaceLineEndings(" ");
    public string Title => Notice.Title.Length > 0 ? Notice.Title : Notice.App;
    public string Text => Notice.Subtitle.Length > 0 ? $"{Notice.Subtitle}\n{Notice.Text}" : Notice.Text;
    public string Time => Notice.Time.Date == DateTime.Today ? Notice.Time.ToString("t") : Notice.Time.ToString("ddd d MMM") + ", " + Notice.Time.ToString("t");
    /// <summary>For the compact layout: the time today, or the day before that.</summary>
    public string ShortTime => Notice.Time.Date == DateTime.Today ? Notice.Time.ToString("t") : Notice.Time.ToString("d MMM");
    /// <summary>For the timeline: short enough for its narrow column.</summary>
    public string RailTime => Notice.Time.Date == DateTime.Today ? Notice.Time.ToString("t").Replace(" ", "").Replace("\u202f", "").ToLowerInvariant() : Notice.Time.ToString("d MMM");
    /// <summary>Who, where and what, for the one-line pop-ups.</summary>
    public MessageLine Line { get; } = MessageLine.Of(notice);
    public string InWhere => Line.Where.Length > 0 ? $"in {Line.Where}" : "";
    /// <summary>For a person's card: a group's messages say who wrote them.</summary>
    public string DockText => Line.Where.Length > 0 ? $"{Line.Who}: {Line.Said}" : Faces.Of(Notice) == null ? $"{Line.Who}: {Line.Said}" : Text;
    public System.Windows.Media.Brush NameColour => new System.Windows.Media.SolidColorBrush(Themes.ToColour(AppColours.Name(App)));
    public bool IsUrgent { get; init; }
    private bool _isPinned;
    public bool IsPinned { get => _isPinned; set => Set(ref _isPinned, value); }
    private bool _isLeaving;
    /// <summary>About to go: it may fade out.</summary>
    public bool IsLeaving { get => _isLeaving; set => Set(ref _isLeaving, value); }
    public void NewIcon() => Raise(nameof(Icon));
    public string AppOnly => Notice.BackAt == null ? App : $"{App}  ·  snoozed";
    private bool _follows, _isNew = before?.IsNew ?? true;
    /// <summary>The card above is from the same chat.</summary>
    public bool Follows { get => _follows; set => Set(ref _follows, value); }
    /// <summary>Not seen in the panel yet.</summary>
    public bool IsNew { get => _isNew; set => Set(ref _isNew, value); }
    public string AppAndTime => $"{App}  ·  {Time}{(Notice.BackAt == null ? "" : "  ·  snoozed")}";

    /// <summary>The app's own messages, such as the timer, can't be answered.</summary>
    public bool CanReply => Notice.SourceApp != NoticeParser.Own;
    public string ReplyPrompt => Notice.Title.Length > 0 ? $"Reply to {Notice.Title}…" : "Reply…";
    public string ReplyHint => Replies.IsInstagram(App)
        ? "Send puts this in the chat, in a small window. Press Enter there to send it."
        : Texting.IsText(Notice) ? Texting.IsGroup(Notice) ? "Group chats can't be answered from here. Please reply on your iPhone."
            : "Enter sends this straight away, through your iPhone."
        : "Send copies this and opens the chat. Then press Ctrl+V and Enter there.";

    public bool IsReplying { get => _isReplying; set => Set(ref _isReplying, value); }
    public string ReplyText { get => _replyText; set => Set(ref _replyText, value); }
    /// <summary>What happened after pressing Send.</summary>
    public string ReplyNote { get => _replyNote; set => Set(ref _replyNote, value); }
}

/// <summary>All cards from one app, the urgent ones, or every card when they are listed by time.</summary>
public sealed class GroupVm(string app, string? iconName = null) : Observable
{
    private bool _isCollapsed;
    private bool _hasHeading = true;
    public bool HasHeading { get => _hasHeading; set => Set(ref _hasHeading, value); }
    public bool IsCollapsed { get => _isCollapsed; set { Set(ref _isCollapsed, value); Raise(nameof(IsExpanded)); } }
    public bool IsExpanded => !IsCollapsed;
    public string App { get; } = app;
    public System.Windows.Media.ImageSource Icon => AppIcons.For(iconName ?? App);
    public ObservableCollection<CardVm> Cards { get; } = [];
    /// <summary>The first of the cards: only these are drawn, until you scroll further.</summary>
    public ObservableCollection<CardVm> Drawn { get; } = [];
    private bool _isInReach = true;
    /// <summary>False while it is so far down that nothing of it is drawn yet.</summary>
    public bool IsInReach { get => _isInReach; private set => Set(ref _isInReach, value); }
    public void Draw(int count, bool inReach) { Sync(Drawn, Cards.Take(count).ToList()); IsInReach = inReach; }
    public string Heading => $"{App}  ·  {Cards.Count}";
    public void NewIcon() => Raise(nameof(Icon));
    public string Count => Cards.Count.ToString("00");
    public string HeadingCapitals => $"{App.ToUpper()}   {Count}";

    public void Update(IReadOnlyList<CardVm> cards)
    {
        Sync(Cards, cards);
        for (var i = 0; i < cards.Count; i++)
            cards[i].Follows = i > 0 && cards[i].App == cards[i - 1].App && cards[i].Title == cards[i - 1].Title;
        Raise(nameof(Heading));
        Raise(nameof(Count));
        Raise(nameof(HeadingCapitals));
    }
}

/// <summary>One choice in a row of choices.</summary>
public sealed record ChoiceVm(string Name, string Id, bool IsOn);

/// <summary>An index tab: a group, or a time when cards are listed by time.</summary>
public sealed class TabVm(string name, System.Windows.Media.ImageSource? icon, string count, GroupVm group, CardVm? card) : Observable
{
    private bool _isCurrent;
    public string Name { get; } = name;
    public System.Windows.Media.ImageSource? Icon { get; } = icon;
    /// <summary>Instead of a picture, for times.</summary>
    public string Short => Icon == null ? Name : "";
    public string Count { get; } = count;
    public GroupVm Group { get; } = group;
    public CardVm? Card { get; } = card;
    public bool IsCurrent { get => _isCurrent; set => Set(ref _isCurrent, value); }
}

/// <summary>A person or app muted for a while, with the time left.</summary>
public sealed class TimedMuteVm(TimedMute mute) : Observable
{
    private string _label = "";
    public TimedMute Mute { get; } = mute;
    public string Label { get => _label; set => Set(ref _label, value); }
}

/// <summary>A text that was copied.</summary>
public sealed record CopiedVm(string Text)
{
    public string Line => string.Join(" ", Text[..Math.Min(Text.Length, 200)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>One line of the calendar widget.</summary>
public sealed record AgendaVm(string When, string Title);

public sealed record WeatherVm(WeatherNow Now, string Place)
{
    /// <summary>Just the town; the full name is in the tooltip.</summary>
    public string Town => Place.Split(',')[0];
}

/// <summary>Everything the panel shows.</summary>
public sealed class PanelVm : Observable
{
    private readonly Dictionary<string, CardVm> _cards = [];
    private readonly Dictionary<string, GroupVm> _groups = new(StringComparer.OrdinalIgnoreCase);
    private string _problem = "";
    private string _muteText = "";
    private string _modeText = "";
    private string _orderText = "";
    private string _quietText = "";
    private string _timerText = "";
    private WeatherVm? _weather;
    public string TimerText { get => _timerText; set => Set(ref _timerText, value); }
    public WeatherVm? Weather { get => _weather; set { Set(ref _weather, value); Raise(nameof(HasWeather)); } }
    public bool HasWeather => Weather != null;
    private string _agendaNote = "";
    public ObservableCollection<AgendaVm> Agenda { get; } = [];
    public string AgendaNote { get => _agendaNote; set => Set(ref _agendaNote, value); }
    public bool HasAgenda => Agenda.Count > 0 || AgendaNote.Length > 0;
    public void ShowAgenda(IReadOnlyList<AgendaVm> next, string note)
    {
        if (!Agenda.SequenceEqual(next)) { Agenda.Clear(); foreach (var a in next) Agenda.Add(a); }
        AgendaNote = note;
        Raise(nameof(HasAgenda));
    }
    public ObservableCollection<HealthVm> Health { get; } = [];
    public bool HasHealth => Health.Count > 0;
    public void ShowHealth(IReadOnlyList<HealthPart> parts)
    {
        if (!Health.Select(h => h.Name).SequenceEqual(parts.Select(p => p.Name)))
        {
            Health.Clear();
            foreach (var p in parts) Health.Add(new(p.Name));
            Raise(nameof(HasHealth));
        }
        for (var i = 0; i < parts.Count; i++) Health[i].Show(parts[i]);
    }
    public ObservableCollection<CopiedVm> Copied { get; } = [];
    public bool HasCopied => Copied.Count > 0;
    public void ShowCopied(IReadOnlyList<string> texts)
    {
        Sync(Copied, texts.Select(t => new CopiedVm(t)).ToList());
        Raise(nameof(HasCopied));
    }
    public ObservableCollection<MusicVm> Music { get; } = [];
    public void ShowMusic(IReadOnlyList<MusicVm> players) => Sync(Music, players);
    private int? _phoneBattery;
    public int? PhoneBattery
    {
        get => _phoneBattery;
        set { Set(ref _phoneBattery, value); Raise(nameof(PhoneBatteryText)); Raise(nameof(IsPhoneLow)); }
    }
    public string PhoneBatteryText => PhoneBattery is { } b ? $"{b}%" : "";
    public bool IsPhoneLow => PhoneBattery <= 20;
    private bool _isSilent;
    /// <summary>Pop-ups are off right now, so the bell is crossed out.</summary>
    public bool IsSilent { get => _isSilent; set => Set(ref _isSilent, value); }
    public const string UrgentName = "Urgent";
    private readonly GroupVm _urgent = new(UrgentName, "!");
    private readonly GroupVm _pinned = new("Pinned", "pinned");
    private readonly GroupVm _everything = new("Everything else", "…");

    public ObservableCollection<GroupVm> Groups { get; } = [];
    public bool IsEmpty => !IsSearching && Groups.Count == 0;
    public bool IsReplying => _cards.Values.Any(c => c.IsReplying);
    private bool _isSearching;
    /// <summary>The history is shown in place of the cards.</summary>
    public bool IsSearching { get => _isSearching; set { Set(ref _isSearching, value); Raise(nameof(IsListing)); Raise(nameof(IsEmpty)); } }
    public bool IsListing => !IsSearching;
    private string _refreshNote = "";
    private bool _phoneLinkInTheWay;
    public string RefreshNote { get => _refreshNote; set => Set(ref _refreshNote, value); }
    public bool PhoneLinkInTheWay { get => _phoneLinkInTheWay; set => Set(ref _phoneLinkInTheWay, value); }
    public string Problem { get => _problem; set => Set(ref _problem, value); }
    public string MuteText { get => _muteText; set => Set(ref _muteText, value); }
    public string QuietText { get => _quietText; set => Set(ref _quietText, value); }
    public string ModeText { get => _modeText; set { Set(ref _modeText, value); Raise(nameof(ModeOnly)); } }
    /// <summary>The mode's name alone, for themes that have their own label.</summary>
    public string ModeOnly => ModeText.StartsWith("Mode: ") ? ModeText[6..] : ModeText;
    private IReadOnlyList<ChoiceVm> _modeBar = [], _orderBar = [];
    private IReadOnlyList<bool> _muteBar = [];
    private IReadOnlyList<TabVm> _tabs = [];
    /// <summary>The first modes; "+2" stands for the rest.</summary>
    public IReadOnlyList<ChoiceVm> ModeBar { get => _modeBar; private set { if (!_modeBar.SequenceEqual(value)) Set(ref _modeBar, value); } }
    public IReadOnlyList<ChoiceVm> OrderBar { get => _orderBar; private set { if (!_orderBar.SequenceEqual(value)) Set(ref _orderBar, value); } }
    /// <summary>A mute's time as a row of parts, lit while there is time left.</summary>
    public IReadOnlyList<bool> MuteBar { get => _muteBar; set { if (!_muteBar.SequenceEqual(value)) Set(ref _muteBar, value); } }
    public IReadOnlyList<TabVm> Tabs { get => _tabs; private set => Set(ref _tabs, value); }

    public void ShowChoices(AppSettings s)
    {
        const int most = 4;
        var on = s.ActiveMode.Id;
        var modes = s.Modes.Select(m => new ChoiceVm(m.Id == FocusMode.DoNotDisturbId ? "DND" : m.Name, m.Id, m.Id == on)).ToList();
        ModeBar = modes.Count <= most ? modes : [.. modes.Take(most), new($"+{modes.Count - most}", "", modes.Skip(most).Any(m => m.IsOn))];
        OrderBar = [new("Newest", nameof(PanelOrder.ByTime), s.Order == PanelOrder.ByTime), new("By app", nameof(PanelOrder.ByApp), s.Order == PanelOrder.ByApp)];
    }

    /// <summary>After icons were changed in the studio.</summary>
    public void NewIcons()
    {
        foreach (var c in _cards.Values) c.NewIcon();
        foreach (var g in Groups) g.NewIcon();
    }

    /// <summary>A card is made of many parts, so cards far down the list only exist once you scroll towards them.</summary>
    public const int FirstDrawn = 30, MoreDrawn = 10;
    private int _drawn = FirstDrawn;

    /// <returns>Whether there was more to draw.</returns>
    public bool DrawMore()
    {
        if (Groups.Where(g => g.IsExpanded).Sum(g => g.Cards.Count) <= _drawn) return false;
        _drawn += MoreDrawn;
        ShareOut();
        return true;
    }

    /// <summary>Back to the first ones, once the panel is closed.</summary>
    public void DrawFewer()
    {
        if (_drawn == FirstDrawn) return;
        _drawn = FirstDrawn;
        ShareOut();
    }

    /// <summary>Draw at least as far as this card, or this group, and a little further.</summary>
    public void DrawUpTo(GroupVm group, CardVm? card)
    {
        var needed = Groups.TakeWhile(g => g != group).Where(g => g.IsExpanded).Sum(g => g.Cards.Count) + (card == null ? 0 : group.Cards.IndexOf(card)) + FirstDrawn;
        if (needed <= _drawn) return;
        _drawn = needed;
        ShareOut();
    }

    private void ShareOut()
    {
        // A card being answered always stays.
        var open = Groups.Where(g => g.IsExpanded).SelectMany(g => g.Cards).ToList();
        var left = Math.Max(_drawn, open.FindLastIndex(c => c.IsReplying) + 1);
        foreach (var g in Groups)
        {
            var share = g.IsExpanded ? Math.Min(left, g.Cards.Count) : 0;
            g.Draw(share, left > 0);
            left -= share;
        }
    }

    public int Unseen => _cards.Values.Count(c => c.IsNew);
    public CardVm? Find(string key) => _cards.Values.FirstOrDefault(c => c.Notice.Key == key);

    /// <summary>Everything showing now has been seen.</summary>
    public void Seen() { foreach (var c in _cards.Values) c.IsNew = false; }

    private void MakeTabs(PanelOrder order)
    {
        if (order == PanelOrder.ByApp) { Tabs = Groups.Select(g => new TabVm(g.App, g.Icon, g.Cards.Count.ToString(), g, null)).ToList(); return; }
        var tabs = new List<TabVm>();
        var now = DateTimeOffset.Now;
        foreach (var g in Groups)
        {
            if (g != _everything) { tabs.Add(new(g.App, g.Icon, g.Cards.Count.ToString(), g, null)); continue; }
            foreach (var part in g.Cards.GroupBy(c => now - c.Notice.SortTime < TimeSpan.FromMinutes(5) ? "Now" : now - c.Notice.SortTime < TimeSpan.FromHours(1) ? "Last hour"
                : c.Notice.SortTime.LocalDateTime.Date == now.LocalDateTime.Date ? "Today" : "Older"))
                tabs.Add(new(part.Key, null, part.Count().ToString(), g, part.First()));
        }
        Tabs = tabs;
    }

    private string _commandText = "";
    private string _commandNote = "";
    public string CommandText { get => _commandText; set => Set(ref _commandText, value); }
    /// <summary>What the last typed command did.</summary>
    public string CommandNote { get => _commandNote; set => Set(ref _commandNote, value); }
    public ObservableCollection<TimedMuteVm> TimedMutes { get; } = [];

    public void ShowMutes(TimedMutes mutes)
    {
        Sync(TimedMutes, mutes.Active.Select(m => TimedMutes.FirstOrDefault(v => v.Mute == m) ?? new TimedMuteVm(m)).ToList());
        foreach (var v in TimedMutes) v.Label = $"{v.Mute.Name} is muted, {mutes.Label(v.Mute)}";
    }

    private string _snoozeText = "";
    public string SnoozeText { get => _snoozeText; set => Set(ref _snoozeText, value); }
    public string OrderText { get => _orderText; set => Set(ref _orderText, value); }

    public void Show(IReadOnlyList<Notice> notices, PanelOrder order, IReadOnlyCollection<string> collapsed, Func<Notice, bool> isUrgent, Func<Notice, bool>? isPinned = null)
    {
        // Keep the same card object for an unchanged notification.
        var cards = notices.Select(n =>
            _cards.TryGetValue(n.Key, out var old) && old.Notice == n ? old : new CardVm(n, old)).ToList();
        _cards.Clear();
        foreach (var c in cards) _cards[c.Notice.Key] = c;

        bool Folded(string name) => collapsed.Contains(name, StringComparer.OrdinalIgnoreCase);
        foreach (var c in cards) c.IsPinned = isPinned?.Invoke(c.Notice) == true;
        var pinned = cards.Where(c => c.IsPinned).ToList();
        cards = cards.Except(pinned).ToList();
        _pinned.Update(pinned);
        _pinned.IsCollapsed = Folded(_pinned.App);
        var urgent = cards.Where(c => isUrgent(c.Notice)).ToList();
        cards = cards.Except(urgent).ToList();
        _urgent.Update(urgent);
        _urgent.IsCollapsed = Folded(_urgent.App);
        List<GroupVm> first = [.. pinned.Count > 0 ? new[] { _pinned } : [], .. urgent.Count > 0 ? new[] { _urgent } : []];

        if (order == PanelOrder.ByTime)
        {
            _everything.Update(cards.OrderByDescending(c => c.Notice.SortTime).ToList());
            // The same list with or without a heading, so a reply being typed isn't disturbed when an urgent one arrives.
            _everything.HasHeading = first.Count > 0;
            _everything.IsCollapsed = first.Count > 0 && Folded(_everything.App);
            Sync(Groups, cards.Count > 0 ? [.. first, _everything] : first);
            ShareOut();
            MakeTabs(order);
            Raise(nameof(IsEmpty));
            return;
        }

        // Notices are newest first, so groups come out ordered by their newest card.
        var groups = new List<GroupVm>();
        foreach (var g in cards.GroupBy(c => c.App, StringComparer.OrdinalIgnoreCase))
        {
            if (!_groups.TryGetValue(g.Key, out var group)) _groups[g.Key] = group = new GroupVm(g.Key);
            group.Update(g.ToList());
            group.IsCollapsed = Folded(g.Key);
            groups.Add(group);
        }
        foreach (var gone in _groups.Keys.Except(groups.Select(g => g.App), StringComparer.OrdinalIgnoreCase).ToList())
            _groups.Remove(gone);
        // Don't move groups around while a reply is being typed; new apps still appear at the top.
        if (IsReplying) groups = groups.OrderBy(g => Groups.IndexOf(g)).ToList();
        Sync(Groups, [.. first, .. groups]);
        ShareOut();
        MakeTabs(order);
        Raise(nameof(IsEmpty));
    }
}
