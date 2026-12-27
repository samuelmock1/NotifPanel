using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Connects everything: settings, the notification source, the panel, the hotkey and the tray icon.</summary>
public sealed class AppHost : IDisposable
{
    private readonly JsonFile<AppSettings> _settingsFile;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private INotificationSource? _source;
    private SettingsWindow? _settingsWindow;
    private (SourceKind, int, bool)? _runningSource;
    private KeyCombo? _runningHotkey;
    private bool? _runningAutostart;
    private readonly DispatcherTimer _second, _soon;
    private readonly GameDetector _games = new();
    private readonly AutoGaming _autoGaming;
    private int _seconds;
    private double _muteLength = 15;
    private IPhoneSource? _phone;
    private readonly MusicWidget _music;
    private readonly WeatherWidget _weather;
    public CalendarWidget Calendar { get; }
    public Countdown Timer { get; }

    public AppSettings Settings { get; }
    public NoticeCenter Center { get; }
    public HiddenLog Hidden { get; }
    public PanelVm PanelVm { get; } = new();
    public PanelWindow Panel { get; }
    /// <summary>The same contents in an ordinary window, while it is open.</summary>
    public PanelWindow? AsWindow { get; private set; }
    /// <summary>The user has the messages in front of them, so pop-ups would only repeat them.</summary>
    public bool IsLooking => Panel.IsOpen || AsWindow is { IsActive: true, IsInView: true };
    /// <summary>The pop-ups, in the chosen style.</summary>
    public PopUpWindow Banners { get; private set; }
    private PopUpStyle _popUpStyle;
    public HotkeyListener Hotkey { get; } = new();
    private StartMenu? _startMenu;
    public MuteTimer Mute { get; }
    public TimedMutes TimedMutes { get; }
    public TrayIcon Tray { get; }
    public bool IsTest { get; }
    /// <summary>For picture tests while someone is using the PC: windows stay off-screen, and no key or focus is touched.</summary>
    public bool Quiet { get; }
    public bool IPhoneConnected => _phone?.IsConnected == true;
    /// <summary>Nothing was saved yet, so this is somebody's first time.</summary>
    public bool IsFirstTime { get; }
    public string DataFolder { get; }
    public string IconFolder => Path.Combine(DataFolder, "icons");

    public AppHost(string folder, bool isTest, bool quiet = false)
    {
        IsTest = isTest;
        Quiet = ReplyBox.Quiet = quiet;
        DataFolder = folder;
        Themes.PictureFolder = IconFolder;
        _settingsFile = new(Path.Combine(folder, "settings.json"));
        IsFirstTime = !File.Exists(Path.Combine(folder, "settings.json"));
        Settings = _settingsFile.Load();
        FocusMode.AddMissing(Settings.Modes);
        Hidden = new HiddenLog(Settings, HiddenFile(folder));
        Center = new NoticeCenter(Settings, new JsonFile<AppState>(Path.Combine(folder, "state.json")), Hidden, historyFile: HistoryFile(folder));
        Mute = new MuteTimer(Settings);
        TimedMutes = new TimedMutes(Settings);
        Timer = new Countdown(Settings);
        Calendar = new CalendarWidget(this);
        (_music, _weather) = (new MusicWidget(this), new WeatherWidget(this));
        _autoGaming = new AutoGaming(Settings);
        Panel = new PanelWindow(this);
        Banners = new BannerWindow(this);
        Center.PopUp += n => { if (!IsLooking) Banners.Pop(n); };
        Tray = new TrayIcon(this);
        _soon = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(400) };
        _soon.Tick += (_, _) => Apply();
        _second = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => EverySecond(), _dispatcher);
        Center.Changed += () => PanelVm.Show(Center.Visible, Settings.Order, Settings.CollapsedApps, Center.IsUrgent, Center.IsPinned,
            Settings.FoldGroupChats ? IsChatCollapsed : null);
        Center.Changed += () => Banners.Sync(Center.All);
        Hotkey.Pressed += KeyPressed;
        Hotkey.NotificationsPressed += TogglePanel;
        if (!Quiet) PcApps.Learn();
    }

    private PopUpWindow MakePopUps(PopUpStyle style) => style switch
    {
        PopUpStyle.KillFeed => new FeedWindow(this),
        PopUpStyle.Ticker => new TickerWindow(this),
        PopUpStyle.Glow => new GlowWindow(this),
        PopUpStyle.Pill => new PillWindow(this),
        PopUpStyle.Dock => new DockWindow(this),
        _ => new BannerWindow(this)
    };

    private long _lastKey;
    private ClockButton? _clock;
    public ClipboardWidget? Clipboard { get; private set; }
    private PcHealthWidget? _health;

    /// <summary>With the kill feed, the key opens the newest message ready to answer, and twice quickly mutes for 15 minutes.</summary>
    internal void KeyPressed()
    {
        if (_popUpStyle == PopUpStyle.KillFeed)
        {
            var now = Environment.TickCount64;
            if (now - _lastKey < 400)
            {
                _lastKey = 0;
                Panel.SlideOut();
                MuteFor(15);
                return;
            }
            _lastKey = Panel.IsOpen ? 0 : now;
            if (!Panel.IsOpen && Banners.Newest is { } newest) { OpenToReply(newest); return; }
        }
        TogglePanel();
    }

    /// <summary>Open the panel at one message, ready to answer it.</summary>
    public void OpenToReply(CardVm card)
    {
        Banners.Clear();
        if (PanelVm.Find(card.Notice.Key) is { } here)
        {
            SetCollapsed(PanelVm.Groups.FirstOrDefault(g => g.Cards.Contains(here))?.App ?? here.App, false);
            ShowChatOf(here);
            if (here.CanReply) (here.ReplyNote, here.IsReplying) = ("", true);
            Panel.SlideIn();
            Panel.Reveal(here);
        }
        else ShowPanel();
    }

    /// <summary>A made-up message, to see what the chosen style looks like. It isn't added to the panel.</summary>
    public void TryPopUps()
    {
        Panel.SlideOut();
        var (app, title, text) = Random.Shared.Next(3) switch { 0 => ("Instagram", "Weekend plans with Negative Dogs", "Anish: who's driving on Saturday?"), 1 => ("Messages", "Mum", "Are you coming for dinner on Sunday?"), _ => ("Discord", "Eli", "anyone on tonight?") };
        Banners.Pop(new() { Key = "try-" + Guid.NewGuid().ToString("N"), SourceApp = NoticeParser.Own, App = app, Title = title, Text = text, Time = DateTimeOffset.Now, IsDemo = true });
    }

    // Encrypted by Windows, so only this Windows account can read them.
    internal static JsonFile<HistoryData> HistoryFile(string folder) => new(Path.Combine(folder, "history.dat"), Lock, Unlock);
    /// <summary>Version 1.0 kept this list readable, in hidden.json.</summary>
    internal static JsonFile<HiddenData> HiddenFile(string folder) => new(Path.Combine(folder, "hidden.dat"), Lock, Unlock, Path.Combine(folder, "hidden.json"));

    private static byte[] Lock(byte[] bytes) => ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
    private static byte[] Unlock(byte[] bytes) => ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);

    private int _ticks;
    private long _tidyAt = Environment.TickCount64 + 30_000, _tidied;

    /// <summary>
    /// Give memory back to Windows once nothing is on screen. Otherwise what a closed window used can stay reserved for hours,
    /// because a quiet app hardly ever tidies up by itself.
    /// </summary>
    public void TidySoon() => _tidyAt = Math.Max(Environment.TickCount64 + 10_000, _tidied + 60_000);

    internal static void Tidy() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    private void EverySecond()
    {
        if (_tidyAt != 0 && Environment.TickCount64 > _tidyAt && !IsTest && !Panel.IsOpen && AsWindow is not { IsInView: true } && _settingsWindow == null && _welcome == null && Banners.Cards.Count == 0)
        {
            (_tidyAt, _tidied) = (0, Environment.TickCount64);
            Tidy();
        }
        Center.SaveHistory();
        Center.WakeDue();
        if (Timer.TakeFinished() is { } finished) TimeIsUp(finished);
        // Also while closed, so everything is in place when the panel opens. Weather and calendar still go online only every so often.
        if (Panel.IsOpen || AsWindow is { IsInView: true } || _ticks++ % 3 == 0) RefreshWidgets();
        // Test runs shouldn't depend on what is open on the PC.
        if (!IsTest && ++_seconds % 3 == 0 && _autoGaming.Update(Settings.AutoGaming && _games.IsPlaying()))
        {
            Banners.Clear(keepReplies: true);
            Apply();
        }
        else UpdateStatus();
    }

    private void RefreshWidgets()
    {
        _ = _music.RefreshAsync();
        _ = _weather.RefreshAsync();
        _ = Calendar.RefreshAsync();
        _ = RefreshHealthAsync();
    }

    private async Task RefreshHealthAsync()
    {
        if (_health is not { } health || await health.ReadAsync() is not { } reading || _health != health) return;
        PanelVm.ShowHealth(PcHealth.Describe(reading));
    }

    internal Task<string> TestMusicAsync() => _music.TestAsync();
    public Task PressOnPhone(MusicButton button) => _phone?.PressAsync(button) ?? Task.CompletedTask;

    /// <summary>The user asked for this one, so it shows and sounds whatever is muted.</summary>
    private void TimeIsUp(Notice finished)
    {
        Center.Add(finished);
        if (!IsLooking) Banners.Pop(finished);
        if (!Quiet) System.Media.SystemSounds.Exclamation.Play();
        Apply();
    }

    public void StopTimer() { Timer.Stop(); Apply(); }

    public void Start() => Apply();

    /// <summary>Like Apply, but waits for a short pause first. For text boxes.</summary>
    public void ApplySoon()
    {
        _soon.Stop();
        _soon.Start();
    }

    /// <summary>Save the settings and make them take effect. Call after any change.</summary>
    public void Apply()
    {
        _soon.Stop();
        _settingsFile.Save(Settings);
        if (!Quiet && _startMenu is { IsOpen: false } && AsideNow != (Settings.CentreWithStart, Settings.Edge)) PlaceClosedStart();
        AsideNow = (Settings.CentreWithStart, Settings.Edge);
        if (!Quiet && Settings.OpenWithStart != (_startMenu != null)) Follow(Settings.OpenWithStart ? new StartMenu() : null);
        var combo = KeyCombo.Parse(Settings.Hotkey);
        if ((_runningHotkey != combo || _clock != null != Settings.ReplaceClock) && !Quiet)
        {
            Hotkey.Start(combo, Settings.ReplaceClock);
            _runningHotkey = combo;
            _clock?.Dispose();
            _clock = Settings.ReplaceClock ? new ClockButton(ClockPressed, ClockClicked) : null;
        }
        // Test runs never touch the Windows start-up list.
        if (!IsTest && _runningAutostart != Settings.StartWithWindows)
        {
            Autostart.Set(Settings.StartWithWindows);
            _runningAutostart = Settings.StartWithWindows;
        }
        (Looks.Now.Panel, Looks.Now.PopUp, Looks.Now.ReplyArrow) = (Settings.PanelLook, Settings.PopUpLook, Settings.ReplyArrow);
        StartSource();
        var style = Settings.ActiveModeId == AutoGaming.ModeId && Settings.GamingPopUpStyle is { } gaming ? gaming : Settings.PopUpStyle;
        if (style != _popUpStyle)
        {
            Banners.Clear();
            Banners.Close();
            (Banners, _popUpStyle) = (MakePopUps(style), style);
        }
        if (_health != null != Settings.PcHealth && !Quiet)
        {
            _health?.Dispose();
            _health = Settings.PcHealth ? new() : null;
            PanelVm.ShowHealth([]);
            _ = RefreshHealthAsync();
        }
        if (Clipboard != null != Settings.Clipboard && !Quiet)
        {
            Clipboard?.Dispose();
            Clipboard = Settings.Clipboard ? new ClipboardWidget(PanelVm) : null;
        }
        var theme = Theme.Find(Settings.ThemeId, Settings.OwnThemes);
        if (theme != Themes.Now) AppIcons.Use(theme.Icons, IconFolder);
        Themes.Apply(theme);
        if (Panel.IsOpen || AsWindow is { IsInView: true }) RefreshWidgets();
        Center.Refresh();
        UpdateStatus();
    }

    private int _startMovedBack;
    private (bool, PanelEdge) AsideNow { get; set; }

    /// <summary>How far Start should be from the middle on this monitor. 0 until its size is known.</summary>
    private int AsideOn(MonitorInfo monitor) =>
        !Settings.CentreWithStart || _startMovedBack >= 3 || Settings.StartPlaces.Find(p => p.Monitor == monitor.Id) is not { } known ? 0
            : StartSpace.Aside(new(monitor.Work.Left, monitor.Work.Top, monitor.Work.Right, monitor.Work.Bottom), known.Box, Panel.WidthOn(monitor), StartMargin(monitor), (int)(8 * monitor.Scale), Settings.Edge);

    private int StartMargin(MonitorInfo monitor) => (int)(((Thickness)Panel.FindResource("PanelMargin")).Left * monitor.Scale);

    /// <summary>While closed, Start and its search box wait where they will open.</summary>
    /// <param name="home">Put both back where Windows had them.</param>
    private void PlaceClosedStart(bool home = false)
    {
        if (Quiet) return;
        if (StartMenu.Find(StartPart.Start) is not (var start and not 0) || Monitors.Of(start) is not { } monitor) return;
        var aside = home ? 0 : AsideOn(monitor);
        StartMenu.Move(start, monitor, aside);
        MoveSearch(monitor, aside);
        _lastAside = aside;
    }

    private void MoveSearch(MonitorInfo monitor, int aside)
    {
        // With the taskbar's icons on the left, Search isn't in the middle, and is left alone.
        if (StartMenu.Find(StartPart.Search) is var search and not 0 && StartMenu.Offset(search, monitor) is { } now && (Math.Abs(now) <= 1 || Math.Abs(now - _lastAside) <= 1))
            StartMenu.Move(search, monitor, aside);
    }

    private int _lastAside;

    /// <summary>Open and close the panel with the Start menu, or stop doing so.</summary>
    internal void Follow(StartMenu? start)
    {
        if (_startMenu != null) PlaceClosedStart(home: true);
        _startMenu?.Dispose();
        _startMenu = start;
        if (start == null) return;
        start.Opened += async window =>
        {
            var monitor = Monitors.Of(window) ?? Monitors.Find(Settings.MonitorId);
            if (Panel.IsOpen) { if (!Quiet) StartMenu.Move(window, monitor, 0); return; }
            // Start may be on another monitor than last time, so make sure.
            var aside = Quiet ? 0 : AsideOn(monitor);
            if (!Quiet)
            {
                StartMenu.Move(window, monitor, aside);
                MoveSearch(monitor, aside);
                _lastAside = aside;
            }
            (Box, PanelEdge) Beside(Box? menu) => StartSpace.Beside(new(monitor.Work.Left, monitor.Work.Top, monitor.Work.Right, monitor.Work.Bottom), menu,
                Panel.WidthOn(monitor), StartMargin(monitor), (int)(8 * monitor.Scale), Settings.Edge);
            void Show(Box? menu)
            {
                Banners.Clear();
                var (place, side) = Beside(menu);
                Panel.OpenWithStart(place, side);
            }

            // Open straight away where Start was last time. Measuring takes a moment, so that comes after.
            var known = Settings.StartPlaces.Find(p => p.Monitor == monitor.Id);
            var tried = known != null;
            if (known != null)
            {
                Show(known.Box.Shift(aside));
                await Task.Delay(300); // Asking Start for its size while it opens would slow it down.
                if (aside != 0 && start.IsOpen && _startMenu == start && Math.Abs((StartMenu.Offset(window, monitor) ?? aside) - aside) > 1)
                {
                    // Windows put it back. If it keeps doing that, leave Start alone.
                    _startMovedBack++;
                    aside = 0;
                    var (place, side) = Beside(known.Box);
                    if (Panel.IsWithStart) Panel.MoveWithStart(place, side);
                }
                else if (aside != 0) _startMovedBack = 0;
            }
            do
            {
                var now = await Task.Run(() => StartMenu.MeasureAsync(window, monitor.Scale));
                if (!start.IsOpen || _startMenu != start) return; // Closed again meanwhile.
                // Remember where it is without this app's move.
                if (now != null && now != known?.Box) now = now.Value.Shift(-aside);
                if (now != null && now != known?.Box)
                {
                    Settings.StartPlaces.RemoveAll(p => p.Monitor == monitor.Id);
                    Settings.StartPlaces.Add(known = new() { Monitor = monitor.Id, Box = now.Value });
                    if (Panel.IsWithStart)
                    {
                        var (place, side) = Beside(now.Value.Shift(aside));
                        Panel.MoveWithStart(place, side);
                    }
                    Apply();
                }
                if (!Panel.IsOpen && !tried) Show(now);
                tried = true;
                await Task.Delay(400);
            } while (Panel.IsWithStart && Panel.IsOpen && start.IsOpen && _startMenu == start);
        };
        start.Closed += Panel.StartClosed;
        start.Gone += Panel.StartGone;
        // On its own, Search belongs in the middle.
        start.SearchAlone += search => { if (!Quiet && _startMenu == start && !Panel.IsWithStart && Monitors.Of(search) is { } m) MoveSearch(m, 0); };
        start.Closed += async () =>
        {
            await Task.Delay(500); // They fade out first.
            if (_startMenu == start && !start.IsOpen) PlaceClosedStart();
        };
        PlaceClosedStart();
        Panel.Park();
    }

    /// <summary>Stop reacting to the hotkey while a new one is being chosen; Apply() starts it again.</summary>
    public void PauseHotkey()
    {
        Hotkey.Stop();
        _runningHotkey = null;
    }

    /// <summary>Delete a theme made in the studio. If it is in use, the default comes back.</summary>
    public void DeleteTheme(string id)
    {
        if (Settings.OwnThemes.RemoveAll(t => t.Id == id) == 0) return;
        if (Settings.ThemeId == id) Settings.ThemeId = Theme.Default.Id;
        Apply();
        PanelVm.NewIcons();
        TidyPictures();
    }

    /// <summary>Delete pictures no theme uses any more. Only ones the studio made: their names are 32 letters and digits.</summary>
    public void TidyPictures()
    {
        if (!Directory.Exists(IconFolder)) return;
        var used = Settings.OwnThemes.SelectMany(t => t.Icons.Values.Append(t.Picture)).ToHashSet();
        foreach (var file in Directory.GetFiles(IconFolder).Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f), "N", out _) && !used.Contains(Path.GetFileName(f))))
            try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // In use; it goes next time.
    }

    private bool _refreshing;

    /// <summary>Connect to the iPhone again and ask for what is still in its notification centre, and look for missing ones in the history.</summary>
    public async Task RefreshAsync(bool closePhoneLink = false)
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            PanelVm.PhoneLinkInTheWay = false;
            PanelVm.RefreshNote = "Refreshing…";
            if (closePhoneLink)
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("PhoneExperienceHost"))
                    try { p.Kill(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            _source?.Dispose();
            await Task.Delay(1500); // Let the old connection go first, or the iPhone wouldn't notice a new one.
            _runningSource = null;
            StartSource(keepCards: true);
            var isPhone = Settings is { Source: SourceKind.Windows, IPhoneDirect: true };
            var phone = _phone;
            for (var i = 0; isPhone && i < 30 && phone is { IsConnected: false }; i++) await Task.Delay(500);
            if (isPhone) await Task.Delay(3000);
            var note = "Up to date.";
            if (isPhone && phone is { IsConnected: false }) note = "Your iPhone isn't connected yet. Bring it close and unlock it; it then connects by itself.";
            else if (isPhone && phone is { ResentCount: 0 } && System.Diagnostics.Process.GetProcessesByName("PhoneExperienceHost").Length > 0)
            {
                note = "Your iPhone didn't send older notifications again. Phone Link is open, which can prevent that.";
                PanelVm.PhoneLinkInTheWay = true;
            }
            PanelVm.RefreshNote = note;
            await Task.Delay(PanelVm.PhoneLinkInTheWay ? 30_000 : 5000);
            if (PanelVm.RefreshNote == note) (PanelVm.RefreshNote, PanelVm.PhoneLinkInTheWay) = ("", false);
        }
        finally { _refreshing = false; }
    }

    /// <summary>After pairing: look for the iPhone again right away.</summary>
    public void ReconnectPhone() { _runningSource = default; StartSource(keepCards: true); }

    private void StartSource(bool keepCards = false)
    {
        var wanted = (Settings.Source, Settings.Source == SourceKind.Demo ? Settings.DemoEverySeconds : 0, Settings.IPhoneDirect);
        if (_runningSource == wanted) return;
        _runningSource = wanted;
        _source?.Dispose();
        if (!keepCards) Center.Reset();
        if (Settings.Source == SourceKind.Windows) Center.Restore(Settings.IPhoneDirect);
        PanelVm.PhoneBattery = null;
        var phone = _phone = new IPhoneSource();
        _music.Phone = null;
        INotificationSource source = Settings.Source == SourceKind.Demo
            ? new DemoSource(TimeSpan.FromSeconds(Math.Clamp(Settings.DemoEverySeconds, 2, 3600)))
            : Settings.IPhoneDirect
                ? new CombinedSource(phone, new WindowsSource(() => Settings.PhoneApps, skipPhoneLink: true))
                : new WindowsSource(() => Settings.PhoneApps);
        _source = source;
        // Ignore anything a replaced source still had in flight.
        source.Arrived += n => _dispatcher.BeginInvoke(() => { if (_source == source) Center.Add(n); });
        phone.BatteryChanged += b => _dispatcher.BeginInvoke(() => { if (_source == source) PanelVm.PhoneBattery = b; });
        phone.MusicChanged += m => _dispatcher.BeginInvoke(() => { if (_source == source) _music.Phone = m; });
        source.ProblemChanged += p => _dispatcher.BeginInvoke(() => { if (_source == source) PanelVm.Problem = p ?? ""; });
        source.Start();
    }

    public void MuteFor(int minutes) { _muteLength = minutes; Mute.MuteFor(minutes); Banners.Clear(keepReplies: true); Apply(); }
    /// <summary>No pop-ups from one person or app for a while. Their cards still reach the panel.</summary>
    public void MuteOne(string person, string app, int minutes)
    {
        TimedMutes.Add(person, app, minutes);
        Banners.Clear(keepReplies: true, only: TimedMutes.IsMuted);
        Apply();
    }

    public void OpenApp(string id)
    {
        if (PcApps.Open(id)) Panel.SlideOut();
        else PanelVm.CommandNote = "Windows couldn't open that app.";
    }

    /// <summary>A card was clicked: open its app if this PC has it, or else get ready to answer.</summary>
    public void OpenCard(CardVm card)
    {
        // A linked chat opens at the right place; otherwise all that is known is the app.
        if (!Replies.IsInstagram(card.App) && Replies.FindLink(card.Notice, Settings) is { } link
            && Replies.UrlProblem(card.App, link.Url) == null && PcApps.OpenLink(link.Url)) Panel.SlideOut();
        else if (PcApps.Find(card.Notice) is { } id) OpenApp(id);
        else if (card.CanReply) Panel.BeginReply(card);
    }

    public void Snooze(Notice n, int minutes) { Center.Snooze(n, minutes); UpdateStatus(); }

    /// <summary>Let a person through every mode and "mute everything", or stop doing so.</summary>
    public void SetVip(string name, bool vip)
    {
        Settings.Vips.RemoveAll(v => v.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (vip) Settings.Vips.Add(name);
        Apply();
    }

    public void EndMute(TimedMute mute) { Settings.TimedMutes.Remove(mute); Apply(); }

    /// <summary>Carry out something typed in the panel's command box.</summary>
    /// <returns>Whether it was understood, and what happened in plain words.</returns>
    public (bool Done, string Note) RunCommand(string text)
    {
        var c = Commands.Parse(text, Center.AppsSeen.Concat(Settings.PhoneApps), Settings.Modes);
        switch (c.Kind)
        {
            case CommandKind.MuteAll:
                MuteFor(c.Minutes);
                return (true, $"All pop-ups are muted{(Settings.Vips.Count > 0 || (Settings.Urgent && Settings.UrgentWords.Count > 0) ? " except from VIPs and urgent words" : "")}, {Mute.Label}.");
            case CommandKind.UnmuteAll:
                Settings.TimedMutes.Clear();
                Unmute();
                return (true, "Nobody is muted now.");
            case CommandKind.Mute:
                MuteOne(c.Person, c.App, c.Minutes);
                var known = c.Person.Length == 0 || Center.All.Any(n => People.IsFrom(n, c.Person));
                return (true, $"Done. Their messages still show up here.{(known ? "" : $" I don't see a message from “{c.Person}” right now, so check the spelling.")}");
            case CommandKind.Unmute:
                var name = c.Person.Length > 0 ? c.Person : c.App;
                var ended = TimedMutes.Remove(name);
                Apply();
                return ended > 0 ? (true, $"{name} is unmuted.") : (false, $"{name} wasn't muted for a set time. Permanent mutes are under Settings, People and rules.");
            case CommandKind.Mode:
                SetMode(c.ModeId);
                return (true, $"Mode: {Settings.ActiveMode.Name}.");
            case CommandKind.Timer:
                Timer.Start(c.Minutes);
                Apply();
                return (true, $"Timer set for {Countdown.Length(c.Minutes)}.");
            case CommandKind.StopTimer:
                var running = Settings.TimerEnds != null;
                StopTimer();
                return (true, running ? "Timer cancelled." : "No timer was running.");
            default:
                return (false, c.Problem);
        }
    }

    public void Unmute() { Mute.Unmute(); Apply(); }
    public void SetOrder(PanelOrder order) { Settings.Order = order; Apply(); }

    /// <summary>Fold an app's cards away under its heading, or bring them back. Remembered after a restart.</summary>
    public void SetCollapsed(string app, bool collapsed)
    {
        Settings.CollapsedApps.RemoveAll(a => a.Equals(app, StringComparison.OrdinalIgnoreCase));
        if (collapsed) Settings.CollapsedApps.Add(app);
        Apply();
    }

    private bool IsChatCollapsed(string name) => Settings.CollapsedChats.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The same for one Instagram group chat.</summary>
    public void SetChatCollapsed(string name, bool collapsed)
    {
        Settings.CollapsedChats.RemoveAll(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (collapsed) Settings.CollapsedChats.Add(name);
        Apply();
    }

    private void ShowChatOf(CardVm card)
    {
        if (GroupChats.Name(card.Notice) is { } name && IsChatCollapsed(name)) SetChatCollapsed(name, false);
    }

    public void SetMode(string id) { (Settings.ActiveModeId, Settings.ModeBeforeGame) = (id, null); Banners.Clear(keepReplies: true); Apply(); }

    public bool DoNotDisturb => Settings.ActiveModeId == FocusMode.DoNotDisturbId;

    /// <summary>Short summary for the panel and the tray icon, e.g. "Muted, 14:32 left".</summary>
    public string StatusLine => string.Join(", ", new[]
    {
        Settings.ActiveModeId == FocusMode.OffId ? "" : DoNotDisturb ? "Do not disturb" : $"{Settings.ActiveMode.Name} mode",
        Mute.IsMuted ? $"Muted, {Mute.Label}" : QuietHours.IsNow(Settings) ? "Quiet hours" : ""
    }.Where(s => s.Length > 0));

    private void UpdateStatus()
    {
        PanelVm.MuteText = Mute.IsMuted ? $"Pop-ups are muted, {Mute.Label}" : "";
        PanelVm.IsSilent = Mute.IsMuted || DoNotDisturb || QuietHours.IsNow(Settings);
        PanelVm.QuietText = !Mute.IsMuted && QuietHours.IsNow(Settings) ? $"Quiet hours until {Settings.QuietTo:t}" : "";
        PanelVm.ShowChoices(Settings);
        // One part for each minute up to 15, otherwise fifteen equal parts.
        PanelVm.MuteBar = Settings.MutedUntil is { } until && until > DateTimeOffset.UtcNow
            ? Enumerable.Range(0, 15).Select(i => (until - DateTimeOffset.UtcNow).TotalMinutes > i * Math.Max(1, _muteLength / 15.0)).ToList() : [];
        (PanelVm.MuteLeft, PanelVm.MuteTime) = (Mute.Part(_muteLength), Mute.Label);
        PanelVm.TimerText = Timer.Label.Length > 0 ? $"Timer, {Timer.Label}" : "";
        PanelVm.ModeText = $"Mode: {Settings.ActiveMode.Name}";
        PanelVm.ShowMutes(TimedMutes);
        var snoozed = Center.Snoozed;
        PanelVm.SnoozeText = snoozed.Count == 0 ? ""
            : $"{snoozed.Count} snoozed, {(snoozed.Count == 1 ? "" : "next ")}{MuteTimer.Describe(snoozed[0] - DateTimeOffset.UtcNow)}";
        PanelVm.OrderText = Menus.OrderName(Settings.Order);
        Tray.Update();
        Banners.UpdateStatus(!Settings.Banners ? new("", 0, 0, "") : new(Mute.IsMuted ? Mute.Label : "",
            Mute.Part(_muteLength), PanelVm.Unseen, PanelVm.Problem));
    }

    public void SendDemo() => (_source as DemoSource)?.SendOne();

    public void Dismiss(params IReadOnlyList<Notice> notices)
    {
        if (Settings.AlsoRemoveFromWindows)
            foreach (var n in notices) _source?.Remove(n);
        Center.Dismiss(notices);
    }

    /// <summary>Opens the rule editor with a rule already filled in.</summary>
    public void SuggestRule(FilterRule rule)
    {
        Panel.SlideOut();
        RuleEditor.Open(this, rule);
    }

    /// <summary>Asks once for a chat's web address, for the Reply button.</summary>
    public void LinkChat(Notice n)
    {
        var inWindow = AsWindow is { IsActive: true };
        Panel.SlideOut();
        var url = InputDialog.Ask("Link this chat",
            Replies.IsDiscord(n.App)
                ? $"In Discord, right-click any message in that chat, choose Copy Message Link, and paste it here. Clicking a message from “{Replies.ChatName(n)}” will then open it."
                : $"Open the chat “{n.Title}” in your web browser, copy its address from the bar at the top, and paste it here. Clicking or answering a “{n.Title}” card from {n.App} will then open it.",
            Replies.IsInstagram(n.App) ? "" : Replies.FindLink(n, Settings)?.Url ?? "", text => Replies.UrlProblem(n.App, text));
        if (url != null)
        {
            Replies.Link(n, url, Settings);
            Apply();
        }
        if (inWindow) ShowWindow(); else ShowPanel();
    }

    /// <summary>The window with a reply waiting in it, if there is one.</summary>
    public ChatWindow? Chat { get; private set; }

    /// <summary>Send a typed reply on its way. Does nothing if it is empty; says why on the card if it can't.</summary>
    /// <param name="backTo">The window that was in use before, e.g. a game.</param>
    /// <returns>Whether the reply has left the card.</returns>
    public bool SendReply(CardVm card, nint backTo)
    {
        if (card.ReplyText.Trim().Length == 0) return false;
        if (Replies.IsInstagram(card.App)) return ReplyOnInstagram(card, backTo);
        if (Settings.IPhoneDirect && Texting.IsText(card.Notice)) return ReplyByText(card);
        (var copied, card.ReplyNote) = ReplySender.Send(card.ReplyText.Trim(), card.Notice, Settings);
        if (copied) (card.IsReplying, card.ReplyText) = (false, "");
        return copied; // If not, keep what was typed.
    }

    public const string Sending = "Sending…";
    private bool _sendingText;

    /// <summary>Sends a text or iMessage reply through the iPhone.</summary>
    private bool ReplyByText(CardVm card)
    {
        if (Texting.IsGroup(card.Notice))
        {
            card.ReplyNote = "Not sent. This is a group chat, so please reply on your iPhone.";
            return false;
        }
        if (_sendingText)
        {
            card.ReplyNote = "Another reply is still being sent. Try again in a moment.";
            return false;
        }
        var text = card.ReplyText.Trim();
        (card.IsReplying, card.ReplyText, card.ReplyNote) = (false, "", Sending);
        _ = SendTextAsync(card, text);
        return true;
    }

    private async Task SendTextAsync(CardVm card, string text)
    {
        _sendingText = true;
        var (sent, note) = IsTest ? (false, "Not sent. This is a test.") : await Task.Run(() => IPhoneTexts.SendAsync(card.Notice, text));
        _sendingText = false;
        card.ReplyNote = note;
        if (sent) return;
        GiveBack(card, text, note);
        if (!IsLooking) Banners.Tell(card.Notice, note + " Your reply is kept in the panel.");
    }

    /// <summary>Put an unsent reply on the panel's card for the same notification, unless one is being typed there.</summary>
    public void GiveBack(CardVm card, string text, string note)
    {
        var now = PanelVm.Groups.SelectMany(g => g.Cards).FirstOrDefault(c => c.Notice.Key == card.Notice.Key) ?? card;
        if (now.ReplyText.Length == 0) now.ReplyText = text;
        now.IsReplying = true;
        now.ReplyNote = note;
        ShowChatOf(card);
        SetCollapsed(card.App, false); // Or the reply would be out of sight.
    }

    /// <summary>Puts a reply into its Instagram chat, in a small window on another monitor. Sending is left to the user.</summary>
    private bool ReplyOnInstagram(CardVm card, nint backTo)
    {
        if (Chat is { Sent: false })
        {
            card.ReplyNote = "Another reply is still waiting in the Instagram window. Send it or close that window first.";
            return false;
        }
        Chat?.Close();
        var text = card.ReplyText.Trim();
        var chat = Chat = new ChatWindow(this, card.Notice, text, backTo);
        chat.Closed += (_, _) =>
        {
            if (Chat == chat) Chat = null;
            if (chat.Sent || chat.Failed) return;
            GiveBack(card, text, "Not sent. The Instagram window was closed.");
        };
        (card.IsReplying, card.ReplyText, card.ReplyNote) = (false, "", "");
        Panel.SlideOut();
        if (backTo != 0 && !Quiet) Native.SetForegroundWindow(backTo);
        _ = StartChatAsync(chat, card, text);
        return true;
    }

    private async Task StartChatAsync(ChatWindow chat, CardVm card, string text)
    {
        try { await chat.StartAsync(); }
        catch (Exception)
        {
            if (Chat != chat) return; // Closed while it was still opening.
            // The built-in browser didn't start, so do it the old way.
            chat.Failed = true;
            chat.Close();
            card.ReplyNote = IsTest ? "The Instagram window failed" : ReplySender.Send(text, card.Notice, Settings).Note;
        }
    }

    /// <summary>Deletes everything the Instagram window saved, including the login.</summary>
    public async Task<bool> ForgetInstagramAsync()
    {
        Chat?.Close();
        for (var i = 0; i < 20; i++)
        {
            try
            {
                if (Directory.Exists(ChatWindow.ProfileFolder(this))) Directory.Delete(ChatWindow.ProfileFolder(this), true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(300); } // Still closing.
        }
        return false;
    }

    /// <summary>Shows exactly what Windows supplied, to learn how Phone Link writes things.</summary>
    public void ShowDetails(Notice n)
    {
        Panel.SlideOut();
        var parts = n.Parts.Select((p, i) => $"Line {i + 1}: {p}");
        MessageBox.Show($"Came from (Windows app): {n.SourceApp}\nShown as app: {n.App}\nBest guess at the person: {People.Sender(n)}\n\n{string.Join("\n", parts)}", "Notification details");
    }

    public void ShowPanel()
    {
        Banners.Clear();
        Panel.SlideIn();
    }

    /// <summary>Open the ordinary window, or bring it to the front.</summary>
    public void ShowWindow()
    {
        Panel.SlideOut();
        if (AsWindow == null)
        {
            AsWindow = new PanelWindow(this, asWindow: true);
            AsWindow.Closed += (_, _) =>
            {
                AsWindow = null;
                if (!Panel.IsOpen) PanelVm.DrawFewer();
                TidySoon();
            };
        }
        AsWindow.ShowAsWindow();
        RefreshWidgets();
    }

    /// <summary>The app was started by hand, or its button in the taskbar was clicked.</summary>
    public void OpenByHand() { if (Settings.OpensAsWindow) ShowWindow(); else ShowPanel(); }

    /// <summary>Open the panel on the monitor whose clock was clicked, or close it.</summary>
    private bool _clockCloses;

    /// <summary>Pressing the clock is also a click away from the panel, which may close it before the click is finished. Don't open it again then.</summary>
    internal void ClockPressed() => _clockCloses = Panel.IsOpen || Panel.JustClosed;

    internal void ClockClicked(MonitorInfo? monitor)
    {
        if (_clockCloses) { _clockCloses = false; Panel.SlideOut(); return; }
        Banners.Clear();
        Panel.SlideIn(monitor);
    }

    public void TogglePanel()
    {
        if (!Panel.IsOpen) Banners.Clear();
        Panel.Toggle();
    }

    private WelcomeWindow? _welcome;
    public void OpenGuide()
    {
        if (_welcome == null)
        {
            _welcome = new WelcomeWindow(this);
            _welcome.Closed += (_, _) => _welcome = null;
        }
        _welcome.Show();
        _welcome.Activate();
    }

    public void OpenSettings(string? page = null)
    {
        Panel.SlideOut();
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                TidySoon();
                Apply(); // Also switches the hotkey back on if the window was closed while choosing one.
            };
        }
        if (page != null) _settingsWindow.GoTo(page);
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void Dispose()
    {
        _source?.Dispose();
        Center.SaveHistory();
        Hotkey.Dispose();
        _clock?.Dispose();
        Clipboard?.Dispose();
        _health?.Dispose();
        if (_startMenu != null) PlaceClosedStart(home: true);
        _startMenu?.Dispose();
        if (_soon.IsEnabled) _settingsFile.Save(Settings);
        _soon.Stop();
        _second.Stop();
        Tray.Dispose();
    }
}
