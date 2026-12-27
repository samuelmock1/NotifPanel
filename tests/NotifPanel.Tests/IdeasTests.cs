using NotifPanel.Core;

namespace NotifPanel.Tests;

public class IdeasTests
{
    private readonly TestClock _clock = new();
    private readonly AppSettings _settings = new();
    private readonly List<Notice> _popped = [];

    private NoticeCenter Center()
    {
        var center = new NoticeCenter(_settings, clock: _clock);
        center.PopUp += _popped.Add;
        return center;
    }

    [Fact]
    public void Gaming_mode_comes_on_with_a_game_and_goes_back_after()
    {
        var auto = new AutoGaming(_settings);
        _settings.ActiveModeId = "study";
        Assert.False(auto.Update(false));
        Assert.True(auto.Update(true));
        Assert.Equal("gaming", _settings.ActiveModeId);
        Assert.False(auto.Update(true));
        Assert.True(auto.Update(false));
        Assert.Equal("study", _settings.ActiveModeId);
        Assert.Null(_settings.ModeBeforeGame);
    }

    [Fact]
    public void Choosing_a_mode_during_a_game_is_respected()
    {
        var auto = new AutoGaming(_settings);
        auto.Update(true);
        (_settings.ActiveModeId, _settings.ModeBeforeGame) = ("off", null); // What the app does when you pick a mode.
        Assert.False(auto.Update(true));
        Assert.False(auto.Update(false));
        Assert.Equal("off", _settings.ActiveModeId);
    }

    [Fact]
    public void Closing_the_app_during_a_game_does_not_leave_gaming_mode_on()
    {
        new AutoGaming(_settings).Update(true);
        Assert.True(new AutoGaming(_settings).Update(false));
        Assert.Equal("off", _settings.ActiveModeId);
    }

    [Fact]
    public void Can_be_switched_off_or_have_no_gaming_mode()
    {
        _settings.AutoGaming = false;
        Assert.False(new AutoGaming(_settings).Update(true));
        _settings.AutoGaming = true;
        _settings.Modes.RemoveAll(m => m.Id == "gaming");
        Assert.False(new AutoGaming(_settings).Update(true));
    }

    [Theory]
    [InlineData(@"C:\Riot Games\League of Legends\Game\League of Legends.exe", true)]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Portal 2\portal2.exe", true)]
    [InlineData(@"D:\Stuff\MyGame.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", false)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", false)]
    [InlineData(@"C:\Program Files\Editor\editor.exe", false)]
    public void Recognises_games(string path, bool game) =>
        Assert.Equal(game, Games.IsGame(path, [@"d:\stuff\mygame.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"]));

    [Fact]
    public void A_vip_gets_through_modes_and_mute_but_not_their_own_mute_or_rule()
    {
        _settings.Vips = ["Mum"];
        _settings.ActiveModeId = "study";
        new MuteTimer(_settings, _clock).MuteFor(60);
        var center = Center();
        center.Add(Make.Notice(title: "Mum"));
        center.Add(Make.Notice(title: "Dad"));
        Assert.Equal("Mum", Assert.Single(_popped).Title);
        Assert.Contains(center.Visible, n => n.Title == "Dad"); // Quietly.

        _settings.ActiveModeId = "gaming";
        center.Add(Make.Notice(title: "Mum"));
        Assert.Equal(2, _popped.Count);
        new TimedMutes(_settings, _clock).Add("Mum", "", 5);
        center.Add(Make.Notice(title: "Mum"));
        Assert.Equal(2, _popped.Count);
        _settings.Rules.Add(new() { Value = "Mum" });
        center.Refresh();
        Assert.DoesNotContain(center.Visible, n => n.Title == "Mum");
    }

    [Fact]
    public void A_snoozed_card_goes_away_then_comes_back_first_and_pops_up()
    {
        var center = Center();
        center.Add(Make.Notice(title: "Old", minute: 1, key: "a"));
        center.Add(Make.Notice(title: "New", minute: 5, key: "b"));
        _popped.Clear();
        center.Snooze(center.All.First(n => n.Key == "a"), 15);
        Assert.Equal("New", Assert.Single(center.Visible).Title);
        Assert.Single(center.Snoozed);
        center.WakeDue();
        Assert.Empty(_popped);

        _clock.Now = _clock.Now.AddMinutes(15);
        center.WakeDue();
        Assert.Equal("Old", Assert.Single(_popped).Title);
        Assert.Equal(["Old", "New"], center.Visible.Select(n => n.Title));
        Assert.Empty(center.Snoozed);
    }

    [Fact]
    public void Snoozed_cards_can_be_brought_back_early_without_popping_up()
    {
        var center = Center();
        center.Add(Make.Notice(key: "a"));
        _popped.Clear();
        center.Snooze(center.All[0], 15);
        center.WakeAll();
        Assert.Single(center.Visible);
        Assert.Empty(_popped);
    }

    [Fact]
    public void History_keeps_dismissed_ones_and_can_be_searched()
    {
        var center = Center();
        center.Add(Make.Notice("Instagram", "Samuel", "see you at the library", 1));
        center.Add(Make.Notice("Messages", "Mum", "dinner?", 2));
        center.Dismiss(center.All);
        Assert.Empty(center.Visible);
        Assert.Equal(["Mum", "Samuel"], center.Search("").Select(n => n.Title));
        Assert.Equal("Samuel", Assert.Single(center.Search("LIBRARY samuel")).Title);
        Assert.Equal("Samuel", Assert.Single(center.Search("instagram")).Title);
        Assert.Empty(center.Search("library mum"));
        center.ClearHistory();
        Assert.Empty(center.Search(""));
    }
}
