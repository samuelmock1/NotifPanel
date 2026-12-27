using NotifPanel.Core;

namespace NotifPanel.Tests;

public class FocusTests
{
    private static bool Shown(FocusMode mode, Notice n) =>
        Filters.Decide(n, new AppSettings { Modes = [mode], ActiveModeId = mode.Id }).Shown;

    [Fact]
    public void Study_only_lets_chosen_people_through_in_chats_and_groups()
    {
        var study = FocusMode.Defaults().Find(m => m.Id == "study")!;
        study.AllowedPeople = ["mum", "Alex"];
        Assert.True(Shown(study, Make.Notice(title: "Mum")));
        Assert.True(Shown(study, Make.Notice(title: "Mum", text: "Reminder: dentist")));
        Assert.True(Shown(study, Make.Notice(title: "Family", text: "Mum: photo")));
        Assert.True(Shown(study, Make.Notice(title: "Alex Carter")));
        Assert.False(Shown(study, Make.Notice(title: "Alexander")));
        Assert.False(Shown(study, Make.Notice(title: "Family", text: "Dad: photo of Mum")));
        Assert.False(Shown(study, Make.Notice(app: "Gmail", title: "Parcel")));
    }

    [Fact]
    public void Order_is_blocked_person_allowed_person_blocked_app_allowed_app()
    {
        var m = new FocusMode
        {
            Name = "T", AllowOthers = false, BlockedPeople = ["Jake"], AllowedPeople = ["Jake", "Priya"],
            BlockedApps = ["Instagram"], AllowedApps = ["Instagram", "WhatsApp"]
        };
        Assert.False(Shown(m, Make.Notice("WhatsApp", "Jake")));
        Assert.True(Shown(m, Make.Notice("Instagram", "Trip", "Priya: hi")));
        Assert.False(Shown(m, Make.Notice("instagram", "Tom")));
        Assert.True(Shown(m, Make.Notice("WhatsApp", "Tom")));
        Assert.False(Shown(m, Make.Notice("Discord", "Tom")));
        m.AllowOthers = true;
        Assert.True(Shown(m, Make.Notice("Discord", "Tom")));
    }

    [Fact]
    public void Off_and_missing_modes_show_everything()
    {
        var off = FocusMode.Defaults()[0];
        off.AllowOthers = false; // Even if someone edits the file by hand.
        Assert.True(Shown(off, Make.Notice()));
        Assert.True(Filters.Decide(Make.Notice(), new AppSettings { ActiveModeId = "deleted" }).Shown);
    }

    [Fact]
    public void Leaving_a_mode_brings_back_what_it_hid()
    {
        var s = new AppSettings { ActiveModeId = "study" };
        var c = new NoticeCenter(s);
        c.Add(Make.Notice());
        Assert.Empty(c.Visible);
        s.ActiveModeId = FocusMode.OffId;
        c.Refresh();
        Assert.Single(c.Visible);
    }

    [Theory]
    [InlineData("https://example.com", null)]
    [InlineData("10:30 works", null)]
    [InlineData("Jake: hi", "Jake")]
    [InlineData("hello", null)]
    public void Sender_is_guessed_from_text(string text, string? expected) =>
        Assert.Equal(expected, People.InText(Make.Notice(text: text)));
}
