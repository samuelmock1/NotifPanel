using NotifPanel.Core;

namespace NotifPanel.Tests;

public class CommandTests
{
    private static Command Parse(string text) => Commands.Parse(text, ["Instagram", "Messages"], FocusMode.Defaults());

    [Theory]
    [InlineData("mute Samuel for 15 minutes", "Samuel", "", 15)]
    [InlineData("Mute samuel 20 min", "samuel", "", 20)]
    [InlineData("please mute Alex Carter for an hour.", "Alex Carter", "", 60)]
    [InlineData("mute Sam for 1 hour 30 minutes", "Sam", "", 90)]
    [InlineData("mute Sam for 1 hour and 30 minutes", "Sam", "", 90)]
    [InlineData("mute Sam for an hour and a half", "Sam", "", 90)]
    [InlineData("mute Sam for half an hour", "Sam", "", 30)]
    [InlineData("mute Sam for fifteen minutes", "Sam", "", 15)]
    [InlineData("mute Flat 12 for 2h", "Flat 12", "", 120)]
    [InlineData("mute instagram for 10m", "", "Instagram", 10)]
    [InlineData("mute messages for 10m", "", "Messages", 10)]
    [InlineData("mute Samuel's messages for 10 mins", "Samuel", "", 10)]
    [InlineData("silence Samuel on Instagram for 1 day", "Samuel", "Instagram", 1440)]
    [InlineData("mute Amanda for 5 minutes", "Amanda", "", 5)]
    public void Mutes_a_person_or_app(string text, string person, string app, int minutes) =>
        Assert.Equal(new Command(CommandKind.Mute, person, app, minutes), Parse(text));

    [Theory]
    [InlineData("mute for 15 minutes", 15)]
    [InlineData("mute everything for 1 hour", 60)]
    [InlineData("mute 20 minutes", 20)]
    public void Mutes_everything(string text, int minutes) => Assert.Equal(new Command(CommandKind.MuteAll, Minutes: minutes), Parse(text));

    [Fact]
    public void Unmutes()
    {
        Assert.Equal(new Command(CommandKind.UnmuteAll), Parse("unmute"));
        Assert.Equal(new Command(CommandKind.UnmuteAll), Parse("unmute everyone"));
        Assert.Equal(new Command(CommandKind.Unmute, "Samuel"), Parse("unmute Samuel"));
        Assert.Equal(new Command(CommandKind.Unmute, App: "Instagram"), Parse("unmute instagram"));
    }

    [Theory]
    [InlineData("study mode", "study")]
    [InlineData("turn on study mode", "study")]
    [InlineData("switch to gaming", "gaming")]
    [InlineData("focus mode off", "off")]
    [InlineData("turn off study mode", "off")]
    [InlineData("stop focus mode", "off")]
    public void Changes_mode(string text, string id) => Assert.Equal(new Command(CommandKind.Mode, ModeId: id), Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("hello there")]
    [InlineData("mute Samuel")]
    [InlineData("mute this person for 15 minutes")]
    [InlineData("mute Samuel for 0 minutes")]
    public void Says_what_is_missing(string text)
    {
        var command = Parse(text);
        Assert.Equal(CommandKind.Unknown, command.Kind);
        Assert.NotEmpty(command.Problem);
    }

    [Fact]
    public void A_timed_mute_stops_only_that_persons_pop_ups_until_it_ends()
    {
        var clock = new TestClock();
        var settings = new AppSettings();
        var popped = new List<string>();
        var center = new NoticeCenter(settings, clock: clock);
        center.PopUp += n => popped.Add(n.Title);
        var mutes = new TimedMutes(settings, clock);
        mutes.Add("Mum", "", 15);
        mutes.Add("mum", "", 15); // Again: replaced, not doubled.
        Assert.Single(mutes.Active);

        center.Add(Make.Notice(title: "Mum"));
        center.Add(Make.Notice(title: "Dad"));
        Assert.Equal(["Dad"], popped);
        Assert.Equal(2, center.Visible.Count); // Still in the panel.

        clock.Now = clock.Now.AddMinutes(15);
        center.Add(Make.Notice(title: "Mum"));
        Assert.Equal(["Dad", "Mum"], popped);
    }

    [Fact]
    public void A_person_can_be_muted_in_one_app_only()
    {
        var mutes = new TimedMutes(new AppSettings());
        mutes.Add("Mum", "Instagram", 15);
        Assert.True(mutes.IsMuted(Make.Notice("Instagram", "Mum")));
        Assert.False(mutes.IsMuted(Make.Notice("Messages", "Mum")));
        Assert.Equal(1, mutes.Remove("Mum"));
        Assert.Empty(mutes.Active);
    }
}
