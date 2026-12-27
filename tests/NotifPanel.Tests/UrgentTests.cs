using System.Text;
using NotifPanel.Core;

namespace NotifPanel.Tests;

public sealed class UrgentTests : IDisposable
{
    private sealed class LocalClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 23, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private readonly LocalClock _clock = new();
    private readonly AppSettings _settings = new();
    private readonly List<Notice> _popped = [];
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "NotifPanelTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    // Stands in for Windows' encryption.
    private static byte[] Flip(byte[] bytes) => bytes.Select(b => (byte)(b ^ 0x5A)).ToArray();
    private string HistoryPath => Path.Combine(_folder, "history.dat");

    private NoticeCenter Center()
    {
        var center = new NoticeCenter(_settings, new JsonFile<AppState>(Path.Combine(_folder, "state.json")), clock: _clock,
            historyFile: new JsonFile<HistoryData>(HistoryPath, Flip, Flip));
        center.PopUp += _popped.Add;
        return center;
    }

    [Theory]
    [InlineData("are you free at 7?", true)]
    [InlineData("Are you coming for dinner on Sunday?", true)]
    [InlineData("Jake: who's driving on Saturday?", true)]
    [InlineData("let's meet tomorrow", true)]
    [InlineData("Running 10 min late, sorry!", true)]
    [InlineData("where are you", true)]
    [InlineData("I’m outside", true)]
    [InlineData("the exam is on Monday", true)]
    [InlineData("this is URGENT", true)]
    [InlineData("reply asap pls", true)]
    [InlineData("haha yes exactly", false)]
    [InlineData("sent you a reel", false)]
    [InlineData("that was so funny today", false)]
    [InlineData("I can take 3 people", false)]
    [InlineData("Call me when you get a minute", false)]
    [InlineData("not urgent but look at this", false)]
    [InlineData("can you call me tomorrow? no rush", false)]
    [InlineData("50% off today, are you ready?", false)]
    [InlineData("did you see that?", false)]
    [InlineData("", false)]
    public void Guesses_what_is_urgent(string text, bool urgent) =>
        Assert.Equal(urgent, Urgency.IsUrgent(Make.Notice(text: text), _settings));

    [Fact]
    public void Titles_count_for_email_and_times_for_calendar()
    {
        Assert.True(Urgency.IsUrgent(Make.Notice("Gmail", "Urgent: your account", "hello"), _settings));
        Assert.False(Urgency.IsUrgent(Make.Notice("Instagram", "Urgent Memes", "hello"), _settings));
        Assert.True(Urgency.IsUrgent(Make.Notice("Calendar", "Dentist", "Tomorrow at 09:30"), _settings));
    }

    [Fact]
    public void Can_be_switched_off()
    {
        _settings.Urgent = false;
        _settings.ActiveModeId = "study";
        var center = Center();
        center.Add(Make.Notice(text: "urgent, call me"));
        Assert.False(center.IsUrgent(center.All[0]));
        Assert.Empty(_popped);
    }

    [Fact]
    public void Only_your_words_get_through_mutes_and_modes()
    {
        _settings.ActiveModeId = "study";
        new MuteTimer(_settings, _clock).MuteFor(60);
        var center = Center();
        center.Add(Make.Notice(text: "are you free at 7?"));
        Assert.Empty(_popped);
        Assert.Single(center.Visible);
        center.Add(Make.Notice(title: "Dad", text: "urgent, call me"));
        Assert.Equal("Dad", Assert.Single(_popped).Title);
        new TimedMutes(_settings, _clock).Add("Dad", "", 5);
        center.Add(Make.Notice(title: "Dad", text: "urgent!"));
        Assert.Single(_popped);
        _settings.Rules.Add(new() { Value = "Dad" });
        center.Refresh();
        Assert.DoesNotContain(center.Visible, n => n.Title == "Dad");
    }

    [Fact]
    public void Do_not_disturb_stops_every_pop_up_but_no_cards()
    {
        _settings.ActiveModeId = FocusMode.DoNotDisturbId;
        _settings.Vips = ["Mum"];
        var center = Center();
        center.Add(Make.Notice(title: "Mum", text: "urgent"));
        Assert.Empty(_popped);
        Assert.Single(center.Visible);
        Assert.False(new AutoGaming(_settings).Update(true)); // A game must not weaken it.
        Assert.Equal(FocusMode.DoNotDisturbId, _settings.ActiveModeId);
    }

    [Fact]
    public void Do_not_disturb_is_added_to_older_settings_once()
    {
        _settings.Modes.RemoveAll(m => m.Id == FocusMode.DoNotDisturbId);
        FocusMode.AddMissing(_settings.Modes);
        FocusMode.AddMissing(_settings.Modes);
        Assert.Equal(["off", "dnd", "study", "gaming"], _settings.Modes.Select(m => m.Id));
    }

    [Theory]
    [InlineData("do not disturb", "dnd")]
    [InlineData("turn on dnd", "dnd")]
    [InlineData("turn off do not disturb", "off")]
    public void Do_not_disturb_can_be_typed(string text, string mode) =>
        Assert.Equal(mode, Commands.Parse(text, [], _settings.Modes).ModeId);

    [Fact]
    public void Not_urgent_is_remembered()
    {
        var center = Center();
        var notice = Make.Notice(text: "where are you");
        center.Add(notice);
        Assert.True(center.IsUrgent(notice));
        center.SetNotUrgent(notice);
        Assert.False(center.IsUrgent(notice));
        Assert.False(Center().IsUrgent(notice));
    }

    [Theory]
    [InlineData(22, 7, 23, true)]
    [InlineData(22, 7, 6, true)]
    [InlineData(22, 7, 7, false)]
    [InlineData(22, 7, 12, false)]
    [InlineData(9, 17, 9, true)]
    [InlineData(9, 17, 20, false)]
    [InlineData(9, 9, 9, false)]
    public void Quiet_hours_cover_the_right_times(int from, int to, int now, bool quiet)
    {
        (_settings.QuietHours, _settings.QuietFrom, _settings.QuietTo) = (true, new(from, 0), new(to, 0));
        _clock.Now = new(2026, 1, 1, now, 0, 0, TimeSpan.Zero);
        Assert.Equal(quiet, QuietHours.IsNow(_settings, _clock));
        _settings.QuietHours = false;
        Assert.False(QuietHours.IsNow(_settings, _clock));
    }

    [Fact]
    public void Quiet_hours_stop_pop_ups_but_not_cards_vips_or_urgent_words()
    {
        _settings.QuietHours = true;
        _settings.Vips = ["Mum"];
        var center = Center();
        center.Add(Make.Notice(title: "Dad", text: "hello"));
        Assert.Empty(_popped);
        Assert.Single(center.Visible);
        center.Add(Make.Notice(title: "Mum", text: "hello"));
        center.Add(Make.Notice(title: "Dad", text: "emergency"));
        Assert.Equal(["Mum", "Dad"], _popped.Select(n => n.Title));
        _clock.Now = _clock.Now.AddHours(9);
        center.Add(Make.Notice(title: "Dad", text: "morning"));
        Assert.Equal(3, _popped.Count);
    }

    [Fact]
    public void Quiet_hours_are_saved()
    {
        var file = new JsonFile<AppSettings>(Path.Combine(_folder, "settings.json"));
        file.Save(new AppSettings { QuietHours = true, QuietFrom = new(21, 30) });
        Assert.Equal(new TimeOnly(21, 30), file.Load().QuietFrom);
    }

    [Fact]
    public void History_survives_a_restart_encrypted_and_without_demo_ones()
    {
        var center = Center();
        center.Add(Make.Notice(title: "Samuel", text: "library", key: "a"));
        center.Add(Make.Notice(title: "Fake", demo: true));
        center.Dismiss(center.All);
        center.SaveHistory();
        Assert.DoesNotContain("library", Encoding.UTF8.GetString(File.ReadAllBytes(HistoryPath)));

        var next = Center();
        next.Reset(); // As the app does while starting.
        Assert.Equal("library", Assert.Single(next.Search("")).Text);
        Assert.Empty(next.Visible);
        next.Add(Make.Notice(title: "Samuel", text: "library", key: "a", backlog: true));
        Assert.Single(next.Search(""));
    }

    [Fact]
    public void Cleared_history_stays_cleared()
    {
        var center = Center();
        center.Add(Make.Notice(key: "a"));
        center.SaveHistory();
        center.ClearHistory();
        var next = Center();
        next.Add(Make.Notice(key: "a", backlog: true));
        Assert.Empty(next.Search(""));
    }

    [Fact]
    public void Switching_saving_off_deletes_the_file()
    {
        var center = Center();
        center.Add(Make.Notice());
        center.SaveHistory();
        Assert.True(File.Exists(HistoryPath));
        center.KeepHistory(false);
        center.Add(Make.Notice());
        center.SaveHistory();
        Assert.False(File.Exists(HistoryPath));
        Assert.Equal(2, center.Search("").Count);
        Assert.Empty(Center().Search(""));
        center.KeepHistory(true);
        Assert.Equal(2, Center().Search("").Count);
    }

    [Fact]
    public void An_unreadable_history_file_does_not_stop_the_app()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(HistoryPath, "rubbish");
        Assert.Empty(Center().Search(""));
    }

    [Fact]
    public void History_has_a_limit()
    {
        var center = Center();
        for (var i = 0; i < NoticeCenter.MaxHistory + 5; i++) center.Add(Make.Notice(title: i.ToString()) with { Time = _clock.Now.AddMinutes(i) });
        Assert.Equal(NoticeCenter.MaxHistory, center.Search("").Count);
        Assert.Equal("5", center.Search("")[^1].Title);
    }
}
