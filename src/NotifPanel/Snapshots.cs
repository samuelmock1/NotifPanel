using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Test helper: saves pictures of this app's own windows (never the rest of the screen), then exits.
/// While someone is using the PC it stays off-screen and skips the tests that press keys or take focus.
/// </summary>
internal static class Snapshots
{
    private static readonly StringWriter Log = new();

    /// <summary>The panel as an ordinary window, in every theme, and beside the real panel.</summary>
    private static async Task WindowAsync(AppHost host, Action<Control, string> picture)
    {
        var was = host.Settings.ThemeId;
        host.PanelVm.Weather = new(new("⛅", "Partly cloudy", 23, 16, 26, 20, "°C"), "London, England, United Kingdom");
        host.ShowPanel();
        host.ShowWindow();
        var window = host.AsWindow!;
        await Task.Delay(300);
        Log.WriteLine($"Window: open {window.IsInView}, panel closed {!host.Panel.IsOpen}, title bar {window.WindowStyle}, can resize {window.ResizeMode}, on top {window.Topmost}");
        foreach (var theme in Themes.Offered)
        {
            host.Settings.ThemeId = theme.Id;
            host.Apply();
            await Task.Delay(250);
            picture(window, $"window-{theme.Id}");
        }
        host.Settings.ThemeId = Theme.Default.Id;
        host.Apply();
        (window.Width, window.Height) = (760, 620);
        await Task.Delay(200);
        picture(window, "window-wide");
        (window.Width, window.Height) = (340, 420);
        await Task.Delay(200);
        picture(window, "window-small");
        (window.Width, window.Height) = (420, 860);
        // Searching in one of them must not disturb the other.
        window.SearchHistory("mum");
        host.ShowPanel();
        await Task.Delay(300);
        var panelLists = !host.Panel.IsSearching;
        host.TogglePanel();
        await Task.Delay(300);
        picture(window, "window-search");
        Log.WriteLine($"Window: panel opens beside it {panelLists}, still searching after the panel closed {window.IsSearching}, still open {window.IsInView}");
        Log.WriteLine($"Window: hidden panel may take the keyboard {host.Panel.MayTakeKeyboard}");
        var asked = 0;
        window.AskTime("Mute everything for how long?", minutes => asked = minutes);
        Log.WriteLine($"Window: asks for a time {window.TestAnswer("20 minutes")}, {asked}");
        window.Close();
        await Task.Delay(100);
        var gone = host.AsWindow == null;
        host.ShowWindow();
        Log.WriteLine($"Window: closed {gone}, opens again {host.AsWindow is { IsInView: true } && host.AsWindow != window}");
        host.AsWindow!.Close();
        host.PanelVm.Weather = null;
        host.Settings.ThemeId = was;
        host.Apply();
    }

    public static async Task RunAsync(AppHost host, string folder, int? instagramPart, bool themes = false, bool popUps = false, bool readme = false, int? memory = null)
    {
        Directory.CreateDirectory(folder);
        void Picture(Control c, string name)
        {
            // Let waiting drawing and movement finish first, or a busy PC gives an empty picture.
            var before = host.Panel.Resting;
            c.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            if (c == host.Panel && !(before && host.Panel.Resting)) Log.WriteLine($"{name}: panel in place before waiting {before}, after {host.Panel.Resting}");
            Save(c, Path.Combine(folder, name + ".png"));
        }
        try
        {
            host.Settings.CloseOnClickAway = false;
            foreach (var m in Monitors.All()) Log.WriteLine($"Monitor: {m.Label} scale {m.Scale}");
            if (host.Settings.Source == SourceKind.Windows)
            {
                // Real notifications are private: count them, take no pictures, print no text.
                await Task.Delay(3000);
                Log.WriteLine($"Real notifications in the panel: {host.Center.Visible.Count}, groups: {host.PanelVm.Groups.Count}, iPhone battery {host.PanelVm.PhoneBatteryText}, problem: '{host.PanelVm.Problem}'");
                Log.WriteLine($"Icons supplied by Windows: {AppIcons.FromWindowsCount} of {host.Center.All.Where(n => !NoticeParser.IsPhoneLink(n.SourceApp)).Select(n => n.App).Distinct().Count()} PC apps");
                Log.WriteLine(await host.TestMusicAsync());
                var town = (await WeatherWidget.FindAsync("London"))[0];
                var weather = await WeatherWidget.ReadAsync(town);
                const string holidays = "https://calendar.google.com/calendar/ical/en.uk%23holiday%40group.v.calendar.google.com/public/basic.ics";
                var (calendarName, days) = await CalendarWidget.ReadAsync(holidays);
                Log.WriteLine($"Public Google calendar '{calendarName}': {string.Join(" / ", Agenda.Next(days, DateTimeOffset.Now, 4))}; added: {await host.Calendar.AddAsync(holidays) ?? "yes"}, link readable on disk: {File.ReadAllText(Path.Combine(host.DataFolder, "calendars.dat")).Contains("google")}");
                Log.WriteLine($"Weather for {town.Name}: {weather.Line}, {weather.Details}");
                Log.WriteLine($"From Phone Link: {host.Center.All.Count(n => NoticeParser.IsPhoneLink(n.SourceApp))}");
                Log.WriteLine("Finished");
                File.WriteAllText(Path.Combine(folder, "log.txt"), Log.ToString());
                Application.Current.Shutdown();
                return;
            }
                using var all = new CancellationTokenSource();
                var front = WatchFrontAsync(all.Token);
            if (memory is { } cards)
            {
                Log.WriteLine(await MemoryCheck.RunAsync(host, cards));
                File.WriteAllText(Path.Combine(folder, "log.txt"), Log.ToString());
                Application.Current.Shutdown();
                return;
            }
            if (themes || popUps || readme)
            {
                await (readme ? ReadmePictures.MakeAsync(host, folder) : themes ? ThemesAsync(host, Picture) : PopUpsAsync(host, Picture));
                all.Cancel();
                Log.WriteLine($"Whole run: {await front}");
                Log.WriteLine("Finished");
                File.WriteAllText(Path.Combine(folder, "log.txt"), Log.ToString());
                Application.Current.Shutdown();
                return;
            }
            if (instagramPart is { } part)
            {
                await InstagramAsync(host, part);
                all.Cancel();
                Log.WriteLine($"Whole run: {await front}, keyboard given back at start: {await App.KeyboardGivenBack!}");
                Log.WriteLine("Finished");
                File.WriteAllText(Path.Combine(folder, "log.txt"), Log.ToString());
                Application.Current.Shutdown();
                return;
            }
            // Only looks where the clocks are; nothing is put over them.
            var bars = ClockButton.Taskbars();
            var clocks = await Task.Run(() => bars.Select(b => (Bar: b, Place: ClockButton.Find(b))).ToList());
            Log.WriteLine($"Clocks: {bars.Count} taskbars, {string.Join(", ", clocks.Select(c => c.Place is { } p && Native.GetWindowRect(c.Bar, out var r) ? $"found {p.Width} x {p.Height}, taskbar on top there {ClockButton.IsOnTop(c.Bar, r.Left + p.Left + p.Width / 2, r.Top + p.Top + p.Height / 2, [])}" : "not found"))}");
            // A stand-in for the Start menu, hidden and shown the same way.
            var fake = new Window { Width = 300, Height = 200, Content = new Button { Content = "Start" } };
            Native.ShowQuietly(fake);
            Native.Cloak(fake, true);
            await Task.Delay(300);
            var fakeWindow = new System.Windows.Interop.WindowInteropHelper(fake).Handle;
            host.Follow(new StartMenu(w => w == fakeWindow ? StartPart.Start : StartPart.None));
            // How long until the panel is drawn: first with nothing ready, then the way it waits normally.
            async Task<long> TimeAsync()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Native.Cloak(fake, false);
                while (!host.Panel.IsOpen && clock.ElapsedMilliseconds < 5000) await Task.Delay(1);
                await host.Panel.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                return clock.ElapsedMilliseconds;
            }
            host.Panel.Hide();
            var cold = await TimeAsync();
            for (var i = 0; i < 2; i++)
            {
                await Task.Delay(600);
                Native.Cloak(fake, true);
                await WaitFor(() => !host.Panel.IsOpen);
                await Task.Delay(600);
                Log.WriteLine($"Panel beside Start drawn after {(i == 0 ? $"{cold} ms unprepared, then " : "")}{await TimeAsync()} ms");
            }
            var size = await Task.Run(() => StartMenu.MeasureAsync(fakeWindow, 1));
            var openedWith = host.Panel.IsOpen && host.Panel.IsWithStart;
            Native.Cloak(fake, true);
            await WaitFor(() => !host.Panel.IsOpen);
            Log.WriteLine($"Start menu: panel opened with it {openedWith}, closed with it {!host.Panel.IsOpen}, measured {size?.Width} x {size?.Height}");
            host.Follow(null);
            fake.Close();
            await Task.Delay(250);
            host.MuteFor(15);
            host.ShowPanel();
            await Task.Delay(400);
            Picture(host.Panel, "panel");
            host.TogglePanel();
            await Task.Delay(300);
            Log.WriteLine($"Panel hidden after toggle: {!host.Panel.IsOpen}");
            // The clock opens it, and closes it again, whether the click away is noticed before or during the click.
            var clicks = new List<bool>();
            foreach (var when in new[] { 0, 0, 0, 1, 0, 2 })
            {
                await Task.Delay(400);
                if (when == 1) host.Panel.ClickedAway();
                host.ClockPressed();
                if (when == 2) host.Panel.ClickedAway();
                await Task.Delay(when == 2 ? 500 : 50);
                host.ClockClicked(null);
                clicks.Add(host.Panel.IsOpen);
            }
            Log.WriteLine($"Clock clicked: opens and closes {clicks.SequenceEqual([true, false, true, false, true, false])}");
            await Task.Delay(300);

            host.Unmute();
            foreach (var look in Enum.GetValues<CardLook>())
            {
                (host.Settings.PanelLook, host.Settings.PopUpLook) = (look, look);
                host.Apply();
                for (var i = 0; i < 3; i++) host.SendDemo();
                await Task.Delay(300);
                Picture(host.Banners, $"look-popup-{look}");
                host.ShowPanel();
                await Task.Delay(300);
                Picture(host.Panel, $"look-panel-{look}");
                host.TogglePanel();
                await Task.Delay(250);
            }
            (host.Settings.PanelLook, host.Settings.PopUpLook, host.Settings.ReplyArrow) = (CardLook.Standard, CardLook.Standard, false);
            host.Apply();
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-boxes");
            host.TogglePanel();
            host.Settings.ReplyArrow = true;
            host.Apply();
            await Task.Delay(250);
            var someone = People.Sender(host.Center.All[0]);
            Log.WriteLine($"Command: {host.RunCommand($"mute {someone} for 15 minutes")}, muted now {host.PanelVm.TimedMutes.Count}");
            Log.WriteLine($"Command: {host.RunCommand("mute Nobody Here for 1 hour")}");
            Log.WriteLine($"Command: {host.RunCommand("tell me a joke")}");
            host.PanelVm.CommandNote = host.RunCommand("mute instagram for 20 min").Note;
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-command");
            host.TogglePanel();
            await Task.Delay(250);
            Log.WriteLine($"Command: {host.RunCommand("unmute")}, muted now {host.PanelVm.TimedMutes.Count}");
            host.PanelVm.CommandNote = "";
            Log.WriteLine($"Game check runs: playing {new GameDetector().IsPlaying()}, games known to Windows {GameDetector.KnownToWindows().Count}");
            host.SetVip(someone, true);
            host.Snooze(host.Center.Visible[0], 15);
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-snooze");
            var before = host.Center.Visible.Count;
            host.Center.WakeAll();
            Log.WriteLine($"Snoozed card back: {host.Center.Visible.Count == before + 1}, history {host.Center.Search("").Count}");
            host.TogglePanel();
            await Task.Delay(250);
            (host.Settings.Weather, host.Settings.WeatherPlace) = (true, new Place { Name = "London, England, United Kingdom" }); // Tests never go online for it.
            host.PanelVm.Weather = new(new("⛅", "Partly cloudy", 23, 16, 26, 20, "°C"), "London, England, United Kingdom");
            host.PanelVm.ShowAgenda([new("Now, until 4:30 PM", "Maths revision 📚"), new("6:00 PM", "Dinner with Mum"), new("Tomorrow 9:30 AM", "Dentist appointment on the high street")], "");
            var song = new MusicVm("This PC", _ => Task.CompletedTask) { Title = "A Made-Up Song With Quite a Long Name", Artist = "The Examples", Playing = true, Cover = AppIcons.For("Music") };
            host.PanelVm.ShowMusic([song, new MusicVm("iPhone", _ => Task.CompletedTask) { Title = "Another One", Artist = "Someone" }]);
            Log.WriteLine($"Timer: {host.RunCommand("timer 10 minutes")}, shows '{host.PanelVm.TimerText}'");
            host.ShowPanel();
            await Task.Delay(300);
            host.PanelVm.PhoneBattery = 78;
            await Task.Delay(100);
            Picture(host.Panel, "panel-widgets");
            host.PanelVm.PhoneBattery = 12;
            await Task.Delay(100);
            Picture(host.Panel, "panel-low");
            host.PanelVm.PhoneBattery = null;
            host.TogglePanel();
            await Task.Delay(250);
            host.SetMode("study");
            host.Settings.TimerEnds = DateTimeOffset.UtcNow;
            await WaitFor(() => host.Banners.IsVisible);
            await Task.Delay(300);
            Picture(host.Banners, "banner-timer");
            Log.WriteLine($"Timer ends: pops up in Study mode {host.Banners.IsVisible}, card shown {host.Center.Visible.Any(n => n.App == "Timer")}, timer gone {host.PanelVm.TimerText == ""}");
            host.Banners.Clear();
            host.Dismiss(host.Center.All.Where(n => n.App == "Timer").ToList());
            host.SetMode(FocusMode.OffId);
            host.Settings.Weather = false;
            host.PanelVm.Weather = null;
            host.PanelVm.ShowMusic([]);
            host.PanelVm.ShowAgenda([], "");
            Log.WriteLine($"Bell plain when nothing is muted: {!host.PanelVm.IsSilent}");
            host.PanelVm.PhoneBattery = 56;
            host.SetMode(FocusMode.DoNotDisturbId);
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-dnd");
            host.TogglePanel();
            await Task.Delay(250);
            host.SendDemo();
            await Task.Delay(100);
            Log.WriteLine($"Do not disturb: no pop-up {!host.Banners.IsVisible}, bell crossed {host.PanelVm.IsSilent}, tray says '{host.StatusLine}'");
            host.SetMode(FocusMode.OffId);
            var urgentGroup = host.PanelVm.Groups[0];
            Log.WriteLine($"Urgent first by app: {urgentGroup.App == PanelVm.UrgentName}, {urgentGroup.Cards.Count} cards from {urgentGroup.Cards.Select(c => c.App).Distinct().Count()} apps, none twice {host.PanelVm.Groups.Sum(g => g.Cards.Count) == host.Center.Visible.Count}");
            var wrong = urgentGroup.Cards[0].Notice;
            host.Center.SetNotUrgent(wrong);
            Log.WriteLine($"Not urgent moves it: {!urgentGroup.Cards.Any(c => c.Notice.Key == wrong.Key) && host.PanelVm.Groups.Skip(1).Any(g => g.Cards.Any(c => c.Notice.Key == wrong.Key))}");
            var historyFile = AppHost.HistoryFile(Path.Combine(folder, "history-test"));
            historyFile.Save(new HistoryData { Notices = [wrong] });
            var onDisk = File.ReadAllBytes(Path.Combine(folder, "history-test", "history.dat"));
            Log.WriteLine($"History file: reads back {historyFile.Load().Notices.Single().Text == wrong.Text}, encrypted {!System.Text.Encoding.UTF8.GetString(onDisk).Contains(wrong.App)}, demo ones not saved {!File.Exists(Path.Combine(host.DataFolder, "history.dat"))}");
            var (oldList, newList) = (Path.Combine(folder, "history-test", "hidden.json"), Path.Combine(folder, "history-test", "hidden.dat"));
            File.Delete(newList);
            new JsonFile<HiddenData>(oldList).Save(new HiddenData { Entries = [new() { Text = "readable words" }] });
            var sameList = AppHost.HiddenFile(Path.Combine(folder, "history-test")).Load().Entries.Single().Text == "readable words";
            Log.WriteLine($"Hidden list: old one moved over {sameList}, encrypted {!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(newList)).Contains("readable")}, readable copy gone {!File.Exists(oldList)}");
            (host.Settings.QuietHours, host.Settings.QuietFrom, host.Settings.QuietTo) = (true, TimeOnly.FromDateTime(DateTime.Now.AddHours(-1)), TimeOnly.FromDateTime(DateTime.Now.AddHours(1)));
            host.Apply();
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-quiet");
            host.TogglePanel();
            host.Settings.QuietHours = false;
            host.Apply();
            await Task.Delay(250);
            Log.WriteLine($"Icons: built in {AppIcons.BuiltIn("Google Maps") != null}, none for unknown {AppIcons.BuiltIn("Some App") == null}");
            for (var i = 0; i < 4; i++) { host.SendDemo(); await Task.Delay(50); }
            await Task.Delay(300);
            Picture(host.Banners, "banners");
            var answering = host.Banners.TestReply();
            answering.ReplyText = "On my way";
            for (var i = 0; i < 4; i++) host.SendDemo();
            await Task.Delay(300);
            Picture(host.Banners, "banner-reply");
            host.MuteFor(15);
            Log.WriteLine($"Pop-up being answered stays when more arrive and after muting: {host.Banners.Has(answering)}, this app took the keyboard: {Native.OtherWindowInFront() == 0 && Native.GetForegroundWindow() != 0}");
            host.ShowPanel();
            var moved = host.PanelVm.Groups.SelectMany(g => g.Cards).First(c => c.Notice.Key == answering.Notice.Key);
            Log.WriteLine($"Opening the panel moves the reply there: {moved.IsReplying && moved.ReplyText == "On my way"}");
            (moved.IsReplying, moved.ReplyText) = (false, "");
            host.TogglePanel();
            await Task.Delay(300);
            Log.WriteLine($"Banners gone after muting: {!host.Banners.IsVisible}");
            // Menus must not show words in the icon font (they'd be squares).
            var cardMenu = Menus.New();
            foreach (var item in Menus.Card(host, host.PanelVm.Groups[0].Cards[0])) cardMenu.Items.Add(item);
            var asked = 0;
            host.ShowPanel();
            host.Panel.AskTime("Mute Instagram for how long?", minutes => asked = minutes);
            await Task.Delay(400);
            Picture(host.Panel, "panel-ask");
            Log.WriteLine($"Custom time: nonsense refused {!host.Panel.TestAnswer("soon")}, accepted {host.Panel.TestAnswer("1h 30m")}, {asked} minutes");
            var words = cardMenu.Items.OfType<MenuItem>().Select(m => (TextBlock)m.Header).ToList();
            Log.WriteLine($"Menu font: {string.Join(" / ", words.Select(w => w.FontFamily.Source).Distinct())}, set by {DependencyPropertyHelper.GetValueSource(cardMenu, Control.FontFamilyProperty).BaseValueSource}");
            if (host.Quiet) Log.WriteLine("SKIPPED, PC in use: hotkey, keyboard focus, placement, tray menu picture");
            else await FullTestsAsync(host, Picture);

            var typing = host.PanelVm.Groups[0].Cards[0];
            (typing.IsReplying, typing.ReplyText) = (true, "See you at 8!");
            host.SendDemo();
            host.ShowPanel();
            await Task.Delay(400);
            Picture(host.Panel, "panel-reply");
            Log.WriteLine($"Reply kept while a new one arrives: {host.PanelVm.Groups.SelectMany(g => g.Cards).Contains(typing)}");
            typing.IsReplying = false;
            host.TogglePanel();
            await Task.Delay(300);
            Replies.Link(typing.Notice, "https://example.com/chat", host.Settings);
            host.Settings.Modes.First(m => m.Id == "study").AllowedPeople = ["Mum", "Karl", "Anish"];
            host.SetMode("study");
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-study");
            host.TogglePanel();

            host.SetMode(FocusMode.OffId);
            host.SetCollapsed(host.PanelVm.Groups[0].App, true);
            host.ShowPanel();
            await Task.Delay(300);
            Picture(host.Panel, "panel-collapsed");
            host.SendDemo();
            Log.WriteLine($"Stays collapsed when a new one arrives: {host.PanelVm.Groups.Count(g => g.IsCollapsed) == 1}");
            host.SetOrder(PanelOrder.ByTime);
            await Task.Delay(300);
            Picture(host.Panel, "panel-by-time");
            var times = host.PanelVm.Groups[^1].Cards.Select(c => c.Notice.Time).ToList();
            Log.WriteLine($"By time: urgent first {host.PanelVm.Groups[0].App == PanelVm.UrgentName}, all shown {host.PanelVm.Groups.Sum(g => g.Cards.Count) == host.Center.Visible.Count}, newest first {times.SequenceEqual(times.OrderDescending())}");
            // Instagram group chats: open, folded, a new message while folded, and switched off.
            host.SetOrder(PanelOrder.ByApp);
            var folded = host.Settings.CollapsedApps.ToList();
            foreach (var f in folded) host.SetCollapsed(f, false);
            Notice InGroup(int i) => new() { Key = $"group-{i}", SourceApp = NoticeParser.IPhone, App = "Instagram", Title = i % 2 == 0 ? "Eli" : "Anish", Subtitle = "Road Trip 🚗", Text = $"made-up message {i}", Time = DateTimeOffset.Now, IsBacklog = true };
            for (var i = 0; i < 3; i++) host.Center.Add(InGroup(i));
            GroupVm Insta() => host.PanelVm.Groups.First(g => g.App == "Instagram");
            ChatVm Trip() => Insta().Rows.OfType<ChatVm>().First(c => c.Name.StartsWith("Road"));
            await Task.Delay(300);
            Picture(host.Panel, "groupchat-open");
            var openRows = Insta().Rows.Count;
            host.SetChatCollapsed(Trip().Name, true);
            host.Center.Add(InGroup(3));
            await Task.Delay(300);
            Picture(host.Panel, "groupchat-folded");
            Log.WriteLine($"Group chat: folding hides 3 rows {openRows - Insta().Rows.Count == 3}, still folded with 4 {Trip() is { IsCollapsed: true, Cards.Count: 4 }}, none lost {Insta().Cards.Count == host.Center.Visible.Count(n => n.App == "Instagram" && !host.Center.IsUrgent(n) && !host.Center.IsPinned(n))}");
            host.SetOrder(PanelOrder.ByTime);
            await Task.Delay(300);
            Picture(host.Panel, "groupchat-by-time");
            host.SetOrder(PanelOrder.ByApp);
            host.SetChatCollapsed(Trip().Name, false);
            var answered = Trip().Cards[^1];
            answered.IsReplying = true;
            var place = Insta().Rows.ToList();
            host.Center.Add(InGroup(4));
            Log.WriteLine($"Group chat: answering isn't disturbed {place.SequenceEqual(Insta().Rows.Where(place.Contains))}");
            answered.IsReplying = false;
            host.Settings.FoldGroupChats = false;
            host.Apply();
            Log.WriteLine($"Group chat: switched off lists every card {Insta().Rows.SequenceEqual(Insta().Cards)}");
            host.Settings.FoldGroupChats = true;
            host.Dismiss(host.Center.Visible.Where(n => n.Key.StartsWith("group-")).ToList());
            foreach (var f in folded) host.SetCollapsed(f, true);
            Log.WriteLine($"Back by app: {host.PanelVm.Groups.Count} groups, still collapsed {host.PanelVm.Groups.Count(g => g.IsCollapsed)}");
            host.TogglePanel();

            var editor = new RuleEditor(host, FilterRule.ForSender(host.Center.All.First(n => n.Title == "Weekend plans with Negative Dogs")));
            Native.ShowQuietly(editor);
            await Task.Delay(200);
            Picture(editor, "rule");
            editor.Close();
            host.Settings.Rules.Add(new FilterRule { Value = "Anish", Chat = "Weekend plans with Negative Dogs" });
            host.Apply();

            var settings = new SettingsWindow(host);
            Native.ShowQuietly(settings);
            for (var i = 0; i < settings.Tabs.Items.Count; i++)
            {
                settings.Tabs.SelectedIndex = i;
                await Task.Delay(200);
                Picture(settings, $"settings{i}");
            }
            settings.Close();
            all.Cancel();
            Log.WriteLine($"Whole run: {await front}, keyboard given back at start: {await App.KeyboardGivenBack!}");
            Log.WriteLine("Finished");
        }
        catch (Exception e) { Log.WriteLine(e); }
        File.WriteAllText(Path.Combine(folder, "log.txt"), Log.ToString());
        Application.Current.Shutdown();
    }

    /// <summary>Tries the reply window on a made-up page. Instagram itself is never contacted.</summary>
    private static async Task InstagramAsync(AppHost host, int part)
    {
        const string page = """
            <body><p id="list" style="position:absolute;left:0;width:100px"></p><p id="chat" style="margin-left:200px"></p>
            <div contenteditable="true" role="textbox" style="margin-left:200px;height:80px;white-space:pre-wrap"></div><script>
            const b = document.querySelector('div');
            list.textContent = /*message*/;
            if (/*where*/) chat.textContent = /*message*/;
            b.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); b.innerText = ''; } });
            /*paste*/
            </script></body>
            """;
        const string takesPaste = "b.addEventListener('paste', e => { e.preventDefault(); b.innerText = e.clipboardData.getData('text/plain'); });";
        const string reply = "It's \"8\" \\ ok? 😀\nSecond line";
        for (var i = 0; i < 20 && !host.Center.All.Any(n => n.App == "Instagram"); i++) { host.SendDemo(); await Task.Delay(50); }
        var card = host.PanelVm.Groups.SelectMany(g => g.Cards).Concat(host.Center.All.Select(n => new CardVm(n))).First(c => c.App == "Instagram");
        // Split over three runs of the app, because the waiting makes them slow.
        foreach (var (name, html, linked) in new[]
        {
            ("paste", page.Replace("/*paste*/", takesPaste), true), ("typing", page, true), ("no link", page, false),
            ("draft", page.Replace("pre-wrap\"></div>", "pre-wrap\">old draft</div>"), true), ("login", "<input type=password>", true),
            ("same name, second one", page.Replace("/*where*/", "location.pathname.includes('456')"), true), ("same name, neither", page.Replace("/*where*/", "false"), true),
        }.Where((_, i) => i % 3 == part))
        {
            ChatWindow.TestPage = html.Replace("/*where*/", "true").Replace("/*message*/", System.Text.Json.JsonSerializer.Serialize(card.Notice.Text));
            host.Settings.LinkedChats.Clear();
            if (linked) Replies.Link(card.Notice, Replies.InstagramChat("123"), host.Settings);
            if (name.StartsWith("same name", StringComparison.Ordinal)) Replies.Link(card.Notice, Replies.InstagramChat("456"), host.Settings);
            card.ReplyText = reply;
            // "draft" would use the real clipboard, so it only runs when nobody is at the PC.
            if (name == "draft" && host.Quiet) continue;
            using var watching = new CancellationTokenSource();
            var seen = WatchFrontAsync(watching.Token);
            host.SendReply(card, 0);
            var chat = host.Chat!;
            await WaitFor(() => chat.StatusText is not ("Opening Instagram…" or "Checking that this is the right chat…") && (name != "same name, second one" || chat.StatusText.StartsWith("Your reply", StringComparison.Ordinal)));
            Log.WriteLine($"Instagram {name}: '{chat.StatusText}', this app took the keyboard: {Native.OtherWindowInFront() == 0 && Native.GetForegroundWindow() != 0} (reply window {Native.GetForegroundWindow() == chat.Handle}, idle {Native.IdleMilliseconds()} ms), note '{card.ReplyNote}', address {chat.Address}");
            if (name is "paste" or "typing")
            {
                await chat.PressEnterAsync();
                await WaitFor(() => !chat.IsVisible);
                Log.WriteLine($"  after Enter: sent {chat.Sent}, hidden {!chat.IsVisible}");
            }
            if (name == "no link")
            {
                await chat.ChooseChatAsync("456");
                await WaitFor(() => chat.StatusText.StartsWith("Your reply", StringComparison.Ordinal));
                Log.WriteLine($"  after choosing a chat: '{chat.StatusText}', remembered {Replies.FindLink(card.Notice, host.Settings)?.Url}");
            }
            chat.Close();
            watching.Cancel();
            Log.WriteLine($"  front window while open: {await seen}");
            Log.WriteLine($"  after closing: reply given back {card.ReplyText == reply}");
            card.ReplyText = "";
            await Task.Delay(300);
        }
        card.IsReplying = false;
        card.ReplyNote = "";
        if (part == 0)
        {
            ChatWindow.TestPage = "";
            for (var i = 0; i < 40; i++)
            {
                host.SendDemo();
                await Task.Delay(50);
                var popUp = host.Banners.TestReply();
                if (popUp.App != "Instagram") { popUp.IsReplying = false; continue; }
                popUp.ReplyText = reply;
                host.Banners.TestSend(popUp);
                Log.WriteLine($"Reply from a pop-up: Instagram window opened {host.Chat != null}, pop-up gone {!host.Banners.Has(popUp)}");
                break;
            }
        }
        Log.WriteLine($"Instagram login removed: {await host.ForgetInstagramAsync()}");
    }

    /// <summary>Notes each time the front window changes: ours, another program's, or none, and how long since a key or the mouse was used.</summary>
    private static async Task<string> WatchFrontAsync(CancellationToken stop)
    {
        var seen = new List<string>();
        nint last = -1;
        while (!stop.IsCancellationRequested)
        {
            var now = Native.GetForegroundWindow();
            if (now != last) seen.Add($"{(now == 0 ? "none" : Native.OtherWindowInFront() == 0 ? $"OURS {Native.Describe(now)} {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms after starting" : "other")} (idle {Native.IdleMilliseconds()} ms)");
            last = now;
            await Task.Delay(15);
        }
        return string.Join(", ", seen);
    }

    private static async Task WaitFor(Func<bool> ready)
    {
        for (var i = 0; i < 120 && !ready(); i++) await Task.Delay(100);
    }

    /// <summary>Every pop-up style, in each state it has to handle.</summary>
    private static async Task PopUpsAsync(AppHost host, Action<Control, string> picture)
    {
        foreach (var style in Enum.GetValues<PopUpStyle>())
        {
            host.Settings.PopUpStyle = style;
            host.Settings.UrgentWords = ["snacks"];
            host.Unmute();
            async Task Take(string name) { await Task.Delay(250); picture(host.Banners, $"{style}-{name}"); }
            void Pop(string app, string title, string text, string group = "") =>
                host.Banners.Pop(new() { Key = Guid.NewGuid().ToString("N"), SourceApp = "Phone Link", App = app, Title = title, Subtitle = group, Text = text, Time = DateTimeOffset.Now, IsDemo = true });
            Pop("Messages", "Dad", "Call me when you get a minute");
            await Take("1-one");
            Pop("Instagram", "Weekend plans with Negative Dogs", "Anish: who's driving on Saturday?");
            Pop("Discord", "Eli (#general, Game Night)", "anyone on tonight? need one more 🎮");
            Pop("Gmail", "Your parcel is on its way", "Estimated delivery: tomorrow before 1pm");
            await Take("2-many");
            Log.WriteLine($"{style}: the newest is kept: {host.Banners.Newest?.App == "Gmail"}");
            host.Settings.PopUpLook = CardLook.Compact;
            host.Apply();
            Pop("Messages", "Mum", "Are you coming for dinner on Sunday?");
            await Take("2b-compact");
            host.Settings.PopUpLook = CardLook.Standard;
            (host.Banners as PillWindow)?.TestPoint(true);
            (host.Banners as DockWindow)?.Open("Weekend plans with Negative Dogs");
            (host.Banners as GlowWindow)?.OpenTab(host.Banners.Cards[1]);
            await Take("3-pointed");
            var card = host.Banners.TestReply();
            card.ReplyText = "On my way!";
            await Take("4-reply");
            card.IsReplying = false;
            host.Banners.Clear();
            (host.Banners as PillWindow)?.TestPoint(false);
            Pop("Instagram", "Weekend plans with Negative Dogs", "Anish: also bring snacks 🍕");
            await Take("5-urgent");
            host.Banners.Clear();
            host.PanelVm.Problem = "iPhone out of range. Reconnecting…";
            host.Apply();
            await Take("6-problem");
            host.PanelVm.Problem = "";
            host.MuteFor(15);
            await Take("7-muted");
            host.Unmute();
            host.Banners.Clear();
            Log.WriteLine($"Pop-up style {style}: shown as {host.Banners.GetType().Name}, gone when empty {!host.Banners.IsVisible}");
        }
        // The kill feed's key: once opens the newest, ready to answer; twice mutes.
        host.Settings.PopUpStyle = PopUpStyle.KillFeed;
        host.Apply();
        host.SendDemo();
        await WaitFor(() => host.Banners.Newest != null);
        var key = host.Banners.Newest!.Notice.Key;
        host.KeyPressed();
        Log.WriteLine($"Kill feed key: opens the newest {host.Panel.IsOpen && host.PanelVm.Find(key)?.IsReplying == true}");
        host.KeyPressed();
        Log.WriteLine($"Kill feed key twice: muted {host.Mute.IsMuted}, panel closed {!host.Panel.IsOpen}");
    }

    /// <summary>A picture theme on a tall, a middling and a low screen.</summary>
    private static async Task HeroAsync(AppHost host, Theme theme, MusicVm song, Action<Control, string> picture)
    {
        var panel = host.Panel;
        var (width, tall) = ((int)panel.ActualWidth, (int)panel.ActualHeight);
        host.PanelVm.Weather = new(new("⛅", "Partly cloudy", 23, 16, 26, 20, "°C"), "London, England, United Kingdom");
        host.PanelVm.ShowMusic([song]);
        foreach (var height in new[] { 1132, 760, 560 })
        {
            Native.Place(panel, Native.FarAway, 0, width, height);
            await Task.Delay(350);
            picture(panel, $"{theme.Id}-high-{height}");
            var buttons = panel.Hero.Buttons;
            var small = buttons.Where(b => b.ActualWidth < 40 || b.ActualHeight < 40).Select(b => System.Windows.Automation.AutomationProperties.GetName(b) + $" {b.ActualWidth:0}x{b.ActualHeight:0}").ToList();
            if (height == 1132)
            {
                // The highlight of the Tab key, and that a click anywhere takes it away.
                var all = panel.Hero.Buttons;
                foreach (var b in all) KeyFocus.SetShown(b, true);
                await Task.Delay(80);
                picture(panel, $"{theme.Id}-keys");
                foreach (var b in all) b.ClearValue(KeyFocus.ShownProperty);
                KeyFocus.Show(all[^1]);
                var on = KeyFocus.GetShown(all[^1]) && KeyFocus.GetWithin(panel);
                panel.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });
                if (!on || KeyFocus.GetShown(all[^1]) || KeyFocus.GetWithin(panel)) Log.WriteLine($"error: {theme.Id}: the highlight stays after a click elsewhere");
                else Log.WriteLine($"Highlight {theme.Id}: gone after a click elsewhere");
            }
            if (height == 1132) await HoverAsync(host, theme, picture);
            Log.WriteLine($"Picture theme {theme.Id}, {height} high: picture {panel.Hero.IsVisible}, order {string.Join(", ", buttons.Select(b => System.Windows.Automation.AutomationProperties.GetName(b)))}; too small: {(small.Count == 0 ? "none" : string.Join(", ", small))}");
        }
        Native.Place(panel, Native.FarAway, 0, width, tall);
        host.PanelVm.Weather = null;
        host.PanelVm.ShowMusic([]);
        await Task.Delay(200);
    }

    /// <summary>As if the mouse were on a card, many messages with long ones among them, none at all, and a narrow panel.</summary>
    private static async Task HoverAsync(AppHost host, Theme theme, Action<Control, string> picture)
    {
        var panel = host.Panel;
        var (width, tall) = ((int)panel.ActualWidth, (int)panel.ActualHeight);
        foreach (var which in new[] { 1, 4 })
        {
            if (!panel.TestPoint(which, true)) Log.WriteLine($"error: {theme.Id} has no card {which} to point at");
            await Task.Delay(200);
            picture(panel, $"{theme.Id}-hover-{which}");
            panel.TestPoint(which, false);
        }
        for (var i = 0; i < 24; i++)
            host.Center.Add(new() { Key = $"many-{theme.Id}-{i}", SourceApp = NoticeParser.IPhone, App = i % 3 == 0 ? "Instagram" : "WhatsApp", Title = i == 0 ? "Somebody With A Really Very Long Name Indeed" : "Eli",
                Text = i == 0 ? string.Join(" ", Enumerable.Repeat("a long made-up message", 14)) : $"made-up message {i}", Time = DateTimeOffset.Now.AddMinutes(1), IsBacklog = true });
        await Task.Delay(400);
        picture(panel, $"{theme.Id}-many");
        panel.Reach = 420;
        await Task.Delay(200);
        picture(panel, $"{theme.Id}-many-scrolled");
        panel.Reach = 0;
        Native.Place(panel, Native.FarAway, 0, 350, 1000);
        await Task.Delay(300);
        picture(panel, $"{theme.Id}-narrow");
        Native.Place(panel, Native.FarAway, 0, 700, 1050);
        await Task.Delay(300);
        picture(panel, $"{theme.Id}-wide");
        var (reached, missed) = (0, 0);
        void Count(DependencyObject inside)
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(inside); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(inside, i);
                if (child is Button { IsVisible: true } b && System.Windows.Automation.AutomationProperties.GetName(b) != "Mute timer") { if (b is { Focusable: true, IsTabStop: true, IsEnabled: true }) reached++; else missed++; }
                Count(child);
            }
        }
        Count(panel);
        Log.WriteLine($"Keyboard {theme.Id}: can reach {reached} buttons, not {missed}");
        Native.Place(panel, Native.FarAway, 0, width, tall);
        host.Dismiss(host.Center.Visible.Where(n => n.Key.StartsWith("many-")).ToList());
        await Task.Delay(200);
    }

    /// <summary>Every theme, with everything on show.</summary>
    private static async Task ThemesAsync(AppHost host, Action<Control, string> picture)
    {
        for (var i = 0; i < 6; i++) host.SendDemo();
        host.PanelVm.PhoneBattery = 78;
        var song = new MusicVm("This PC", _ => Task.CompletedTask) { Title = "A Made-Up Song", Artist = "The Examples", Playing = true, Cover = AppIcons.For("Music") };
        foreach (var theme in Themes.Offered)
        {
            host.Settings.ThemeId = theme.Id;
            (host.Settings.Weather, host.Settings.WeatherPlace) = (true, new Place { Name = "London, England, United Kingdom" });
            host.PanelVm.Weather = new(new("⛅", "Partly cloudy", 23, 16, 26, 20, "°C"), "London, England, United Kingdom");
            host.PanelVm.ShowAgenda([new("6:00 PM", "Dinner with Mum")], "");
            host.PanelVm.ShowMusic([song]);
            host.MuteFor(15);
            host.ShowPanel();
            await Task.Delay(450);
            picture(host.Panel, $"{theme.Id}-1-widgets");
            host.PanelVm.Weather = null;
            host.PanelVm.ShowAgenda([], "");
            host.PanelVm.ShowMusic([]);
            host.Unmute();
            var first = host.PanelVm.Groups[0].Cards[0];
            if (Theme.HasPicture(theme.Shape)) await HeroAsync(host, theme, song, picture);
            (first.IsReplying, first.ReplyText) = (true, "On my way!");
            await Task.Delay(300);
            picture(host.Panel, $"{theme.Id}-2-reply");
            (first.IsReplying, first.ReplyText) = (false, "");
            foreach (var look in new[] { CardLook.BigIcon, CardLook.Compact })
            {
                host.Settings.PanelLook = look;
                host.SetOrder(look == CardLook.Compact ? PanelOrder.ByTime : PanelOrder.ByApp);
                await Task.Delay(300);
                picture(host.Panel, $"{theme.Id}-3-{look}");
            }
            host.Settings.PanelLook = CardLook.Standard;
            host.SetOrder(PanelOrder.ByApp);
            // Group chats: one open and one folded, without the urgent ones above.
            for (var i = 0; i < 6; i++)
                host.Center.Add(new() { Key = $"chat-{theme.Id}-{i}", SourceApp = NoticeParser.IPhone, App = "Instagram", Title = i % 2 == 0 ? "Eli" : "Anish", Subtitle = i < 3 ? "Road Trip 🚗" : "Weekend plans with Negative Dogs", Text = $"made-up message {i}", Time = DateTimeOffset.Now, IsBacklog = true });
            host.Settings.Urgent = false;
            host.SetChatCollapsed("Road Trip 🚗", true);
            await Task.Delay(300);
            picture(host.Panel, $"{theme.Id}-6-chats");
            host.Settings.Urgent = true;
            host.SetChatCollapsed("Road Trip 🚗", false);
            host.Dismiss(host.Center.Visible.Where(n => n.Key.StartsWith("chat-")).ToList());
            host.TogglePanel();
            await Task.Delay(250);
            for (var i = 0; i < 2; i++) host.SendDemo();
            await Task.Delay(300);
            picture(host.Banners, $"{theme.Id}-4-banners");
            host.Banners.Clear();
            var settings = new SettingsWindow(host) { Left = Native.FarAway };
            Native.ShowQuietly(settings);
            await Task.Delay(200);
            picture(settings, $"{theme.Id}-5-settings");
            settings.Close();
        }
        var guide = new WelcomeWindow(host);
        Native.ShowQuietly(guide);
        await Task.Delay(250);
        picture(guide, "guide");
        guide.TestFix();
        await Task.Delay(250);
        picture(guide, "guide-fix");
        guide.Close();
        Log.WriteLine($"Guide: first time {host.IsFirstTime}; credits {GeneralPage.Credits().Length} letters");
        // The studio, while the app itself has the HUD theme: the preview must not depend on that.
        host.Settings.ThemeId = "hud";
        host.Apply();
        var studio = new StudioWindow(host);
        Native.ShowQuietly(studio);
        foreach (var id in new[] { "default", "binder", "islands" })
        {
            studio.TestStart(id);
            await Task.Delay(250);
            picture(studio, $"studio-{id}");
        }
        studio.TestStart("default");
        studio.TestColour("CardBack", "#1E3A5F");
        studio.TestColour("Accent", "#223344");
        var icon = Path.Combine(host.DataFolder, "test-icon.png");
        using (var made = new FileStream(icon, FileMode.Create))
        {
            var pixels = Enumerable.Repeat((byte)200, 40 * 60 * 4).ToArray();
            new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(60, 40, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 240)) } }.Save(made);
        }
        studio.UseIcon("Messages", icon);
        studio.UsePicture(Path.Combine(Path.GetDirectoryName(host.DataFolder)!, "guide.png"));
        await Task.Delay(250);
        picture(studio, "studio-changed");
        Log.WriteLine($"Studio: warns about {studio.TestWarning}");
        studio.Keep(asNew: true);
        studio.Keep(asNew: true);
        studio.Close();
        var page = new ThemePage(host);
        var gallery = new Window { Width = 760, Height = 1500, Content = page };
        gallery.SetResourceReference(FrameworkElement.StyleProperty, "AppWindow");
        Native.ShowQuietly(gallery);
        await Task.Delay(3000);
        picture(gallery, "gallery");
        var themeBefore = host.Settings.ThemeId;
        page.TestTheme("bubbles", use: false);
        var onlyLooked = host.Settings.ThemeId == themeBefore;
        await Task.Delay(100);
        picture(gallery, "gallery-looking");
        page.TestTheme("hud", use: true);
        Log.WriteLine($"Themes page: looking changes nothing {onlyLooked}, the button uses it {host.Settings.ThemeId == "hud" && Themes.Now.Id == "hud"}");
        page.TestTheme(themeBefore, use: true);
        gallery.Width = 480;
        await Task.Delay(100);
        picture(gallery, "gallery-narrow");
        gallery.Close();
        host.PanelVm.ShowCopied(["https://example.com/a-long-link/that-does-not-fit/on-one-line-of-the-panel", "14 Station Road", "Two\nlines"]);
        host.PanelVm.ShowHealth(PcHealth.Describe(new(37, 4200, 96, 88, 11.2e9, 17e9, 212e9, 1000e9)));
        using (var health = new PcHealthWidget())
        {
            var first = await health.ReadAsync();
            var (clock, cpu) = (System.Diagnostics.Stopwatch.StartNew(), System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime);
            PcReading? r = null;
            for (var i = 0; i < 5; i++) r = await health.ReadAsync();
            Log.WriteLine($"PC health: {clock.ElapsedMilliseconds / 5} ms each, {(System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 5:0} ms of processor; first {first}; now {r}");
        }
        host.ShowPanel();
        foreach (var id in new[] { "default", "rail", "islands", "bubbles", "hud", "binder" })
        {
            (host.Settings.ThemeId, var was) = (id, host.Settings.ThemeId);
            host.Apply();
            host.Panel.SearchHistory("mum");
            await Task.Delay(300);
            picture(host.Panel, $"search-{id}");
            host.Panel.SlideOut();
            await Task.Delay(200);
            host.Settings.ThemeId = was;
            host.ShowPanel();
        }
        host.Apply();
        Log.WriteLine($"Search closed with the panel: {!host.Panel.IsSearching}");
        // Pin two, clear the rest the way the button does, and look.
        foreach (var n in host.Center.Visible.Skip(1).Take(2)) host.Center.SetPinned(n, true);
        host.PanelVm.RefreshNote = "Your iPhone didn't send older notifications again. Phone Link is open, which can prevent that.";
        host.PanelVm.PhoneLinkInTheWay = true;
        host.ShowPanel();
        await Task.Delay(500);
        picture(host.Panel, "refresh-own");
        (host.PanelVm.RefreshNote, host.PanelVm.PhoneLinkInTheWay) = ("", false);
        host.PanelVm.ShowCopied([]);
        Log.WriteLine($"Clipboard: private skipped {ClipboardWidget.IsPrivate(new DataObject("ExcludeClipboardContentFromMonitorProcessing", "x"))}, {ClipboardWidget.IsPrivate(new DataObject("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])))}, ordinary {ClipboardWidget.IsPrivate(new DataObject(DataFormats.UnicodeText, "x"))}");
        var made2 = host.Settings.OwnThemes;
        Log.WriteLine($"Studio: saved {string.Join(" / ", made2.Select(t => t.Name))}, in use {Themes.Now.Name}, card {Themes.Now.Colour("CardBack")}, own icon {Themes.Now.Icons.Count}, files {Directory.GetFiles(host.IconFolder).Length}, default untouched {Theme.Default.Colour("CardBack")}");
        foreach (var t in host.Settings.OwnThemes.ToList()) host.DeleteTheme(t.Id);
        Log.WriteLine($"Deleted: own themes {host.Settings.OwnThemes.Count}, in use {Themes.Now.Id}, pictures left {Directory.GetFiles(host.IconFolder).Length}");
        host.Apply();
        host.Settings.ActiveModeId = "study";
        var focus = new SettingsWindow(host);
        focus.GoTo("Focus modes");
        Native.ShowQuietly(focus);
        await Task.Delay(200);
        picture(focus, "focus-study");
        focus.Close();
        host.SetMode("off");
        await WindowAsync(host, picture);
        Log.WriteLine($"Themes: {Themes.Offered.Count} shown, back to {Themes.Now.Id}");
    }

    private static async Task FullTestsAsync(AppHost host, Action<Control, string> picture)
    {
        Log.WriteLine("Hotkey: " + host.Hotkey.Status);
        static void Press(Key key)
        {
            var code = (byte)KeyInterop.VirtualKeyFromKey(key);
            Native.keybd_event(code, 0, 0, 0);
            Native.keybd_event(code, 0, 2, 0);
        }
        var handle = new WindowInteropHelper(host.Panel).Handle;
        int opened = 0, focused = 0, closed = 0;
        const int tries = 5;
        for (var i = 0; i < tries; i++)
        {
            Press(Key.F12);
            await Task.Delay(350);
            if (host.Panel.IsOpen) opened++;
            if (Native.GetForegroundWindow() == handle) focused++;
            Press(Key.F12);
            await Task.Delay(350);
            if (!host.Panel.IsOpen) closed++;
        }
        Log.WriteLine($"F12 x{tries}: opened {opened}, had keyboard {focused}, closed {closed}, taken by another program {host.Hotkey.Taken}");

        foreach (var m in Monitors.All())
            foreach (var edge in new[] { PanelEdge.Left, PanelEdge.Right })
            {
                (host.Settings.MonitorId, host.Settings.Edge) = (m.Id, edge);
                host.ShowPanel();
                await Task.Delay(250);
                Native.GetWindowRect(handle, out var r);
                var ok = r.Top == m.Work.Top && r.Bottom == m.Work.Bottom &&
                         (edge == PanelEdge.Left ? r.Left == m.Work.Left : r.Right == m.Work.Right);
                Log.WriteLine($"Placed on {m.Name} {edge}: {ok}");
                host.TogglePanel();
                await Task.Delay(250);
            }

        var menu = host.Tray.BuildMenu();
        menu.IsOpen = true;
        await Task.Delay(300);
        picture(menu, "traymenu");
        menu.IsOpen = false;
    }

    private static void Save(Control window, string path)
    {
        var content = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var picture = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(content);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(path);
        png.Save(file);
    }
}
