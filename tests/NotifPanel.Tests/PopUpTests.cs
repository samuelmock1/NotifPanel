using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PopUpTests
{
    private readonly TestClock _clock = new();
    private readonly AppSettings _settings = new();

    private bool PopsUp(Notice n)
    {
        var count = 0;
        var center = new NoticeCenter(_settings, clock: _clock);
        center.PopUp += _ => count++;
        center.Add(n);
        return count == 1;
    }

    [Fact]
    public void New_ones_pop_up_but_old_ones_do_not()
    {
        Assert.True(PopsUp(Make.Notice()));
        Assert.False(PopsUp(Make.Notice(backlog: true)));
        _settings.Banners = false;
        Assert.False(PopsUp(Make.Notice()));
    }

    [Fact]
    public void Mute_stops_them_until_it_runs_out()
    {
        new MuteTimer(_settings, _clock).MuteFor(15);
        Assert.False(PopsUp(Make.Notice()));
        _clock.Now = _clock.Now.AddMinutes(15);
        Assert.True(PopsUp(Make.Notice()));
    }

    [Fact]
    public void Modes_and_rules_stop_them()
    {
        _settings.ActiveModeId = "gaming";
        Assert.False(PopsUp(Make.Notice()));
        _settings.ActiveModeId = "study";
        Assert.False(PopsUp(Make.Notice()));
        _settings.Modes.Find(m => m.Id == "study")!.AllowedPeople = ["Mum"];
        Assert.True(PopsUp(Make.Notice()));
        _settings.Rules.Add(new() { Value = "Mum" });
        Assert.False(PopsUp(Make.Notice()));
    }
}
