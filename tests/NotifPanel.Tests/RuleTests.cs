using NotifPanel.Core;

namespace NotifPanel.Tests;

public class RuleTests
{
    private static readonly Notice Group = Make.Notice("Instagram", "Weekend Plans", "Jake: also bring snacks");
    private static readonly Notice Direct = Make.Notice("Messages", "Jake", "hi");

    [Fact]
    public void Mute_a_person_everywhere_or_in_one_app_or_one_chat()
    {
        var everywhere = FilterRule.ForSender(Group);
        Assert.Equal("Jake", everywhere.Value);
        Assert.True(everywhere.Matches(Group));
        Assert.True(everywhere.Matches(Direct));
        Assert.False(everywhere.Matches(Group with { Text = "Priya: ask Jake" }));

        var oneApp = new FilterRule { Value = "jake", App = "Instagram" };
        Assert.True(oneApp.Matches(Group));
        Assert.False(oneApp.Matches(Direct));

        var oneChat = new FilterRule { Value = "Jake", Chat = "Weekend Plans" };
        Assert.True(oneChat.Matches(Group));
        Assert.False(oneChat.Matches(Group with { Title = "Flat 12" }));
    }

    [Fact]
    public void Mute_a_chat_only_covers_that_chat_in_that_app()
    {
        var rule = FilterRule.ForChat(Group);
        Assert.True(rule.Matches(Group with { Text = "Priya: hi" }));
        Assert.False(rule.Matches(Group with { Title = "Weekend Plans 2" }));
        Assert.False(rule.Matches(Group with { App = "WhatsApp" }));
    }

    [Theory]
    [InlineData(RuleMatch.Is, "weekend plans", true)]
    [InlineData(RuleMatch.Is, "Weekend", false)]
    [InlineData(RuleMatch.ContainsWords, "weekend", true)]
    [InlineData(RuleMatch.ContainsWords, "week", false)]
    [InlineData(RuleMatch.Contains, "week", true)]
    [InlineData(RuleMatch.StartsWith, "week", true)]
    [InlineData(RuleMatch.StartsWith, "plans", false)]
    [InlineData(RuleMatch.Pattern, "^week.*s$", true)]
    [InlineData(RuleMatch.Pattern, "(", false)]
    [InlineData(RuleMatch.Contains, "  ", false)]
    [InlineData(RuleMatch.Pattern, "", false)]
    public void Ways_of_matching(RuleMatch match, string value, bool expected) =>
        Assert.Equal(expected, new FilterRule { Field = RuleField.Title, Match = match, Value = value }.Matches(Group));

    [Fact]
    public void Slow_patterns_give_up_instead_of_freezing()
    {
        var rule = new FilterRule { Field = RuleField.Text, Match = RuleMatch.Pattern, Value = "^(a+)+$" };
        Assert.False(rule.Matches(Make.Notice(text: new string('a', 40) + "!")));
    }

    [Fact]
    public void Problems_are_reported()
    {
        Assert.NotNull(new FilterRule().Problem());
        Assert.NotNull(new FilterRule { Match = RuleMatch.Pattern, Value = "(" }.Problem());
        Assert.Null(new FilterRule { Value = "Jake" }.Problem());
    }

    [Fact]
    public void Rules_apply_in_every_mode_and_can_be_switched_off()
    {
        var rule = FilterRule.ForSender(Group);
        var s = new AppSettings { Rules = [rule], ActiveModeId = "study" };
        s.Modes.Find(m => m.Id == "study")!.AllowedPeople = ["Jake"];
        var d = Filters.Decide(Direct, s);
        Assert.False(d.Shown);
        Assert.Equal(rule.Id, d.RuleId);
        rule.Enabled = false;
        Assert.True(Filters.Decide(Direct, s).Shown);
    }

    [Fact]
    public void Hidden_list_says_why_is_capped_and_stays_cleared()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "hidden.json");
        var clock = new TestClock();
        var s = new AppSettings { Rules = [new() { Value = "Jake" }], HiddenLimit = 3 };
        var log = new HiddenLog(s, new(path), clock);
        var c = new NoticeCenter(s, null, log);
        for (var i = 1; i <= 5; i++) c.Add(Direct with { Key = "j" + i, Time = clock.Now.AddMinutes(i) });
        c.Add(Make.Notice(title: "Mum", minute: 9));

        Assert.Equal(["j5", "j4", "j3"], log.Entries.Select(e => e.Key));
        Assert.Contains("Jake", log.Entries[0].Reason);
        Assert.Equal(3, new HiddenLog(s, new(path), clock).Entries.Count);

        clock.Now = clock.Now.AddMinutes(10);
        log.Clear();
        c.Refresh();
        Assert.Empty(log.Entries);
        Assert.DoesNotContain("Jake", File.ReadAllText(path));
        c.Add(Direct with { Key = "later", Time = clock.Now.AddMinutes(1) });
        Assert.Single(log.Entries);
    }

    [Fact]
    public void The_window_remembers_its_place_and_older_settings_open_it_as_a_window()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "settings.json");
        File.WriteAllText(path, "{}");
        var s = new JsonFile<AppSettings>(path).Load();
        Assert.True(s.OpensAsWindow);
        Assert.Null(s.WindowPlace);
        (s.OpensAsWindow, s.WindowPlace) = (false, new Box(-1500, 40, -1080, 900));
        new JsonFile<AppSettings>(path).Save(s);
        s = new JsonFile<AppSettings>(path).Load();
        Assert.False(s.OpensAsWindow);
        Assert.Equal(new Box(-1500, 40, -1080, 900), s.WindowPlace);
    }

    // Stands in for Windows' encryption.
    private static byte[] Flip(byte[] bytes) => bytes.Select(b => (byte)(b ^ 0x5A)).ToArray();

    [Fact]
    public void A_readable_hidden_list_from_version_1_0_is_encrypted_and_the_readable_copies_go()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        string old = Path.Combine(folder, "hidden.json"), now = Path.Combine(folder, "hidden.dat");
        var s = new AppSettings { Rules = [new() { Value = "Jake" }] };
        var clock = new TestClock();
        var before = new HiddenLog(s, new(old), clock);
        before.Clear();
        new NoticeCenter(s, null, before).Add(Direct with { Text = "private words", Time = clock.Now.AddMinutes(1) });
        File.Copy(old, old + ".broken");
        Assert.Contains("private words", File.ReadAllText(old));

        HiddenLog Open() => new(s, new(now, Flip, Flip, old), clock);
        var after = Open();
        Assert.Equal("private words", Assert.Single(after.Entries).Text);
        Assert.Equal([now], Directory.GetFiles(folder));
        Assert.DoesNotContain("private words", File.ReadAllText(now));
        Assert.Equal("private words", Assert.Single(Open().Entries).Text);

        // What was cleared before the change stays cleared.
        new NoticeCenter(s, null, after).Add(Direct with { Key = "older", Time = clock.Now.AddMinutes(-1) });
        Assert.Single(after.Entries);

        // A leftover readable copy never replaces the encrypted list.
        File.WriteAllText(old, "{}");
        Assert.Single(Open().Entries);
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void A_damaged_or_locked_readable_list_does_not_stop_the_app()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        string old = Path.Combine(folder, "hidden.json"), now = Path.Combine(folder, "hidden.dat");
        HiddenData Open() => new JsonFile<HiddenData>(now, Flip, Flip, old).Load();
        File.WriteAllText(old, "{ \"entries\": [ { \"text\": \"private wor");
        using (File.Open(old, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Empty(Open().Entries);
        Assert.True(File.Exists(old)); // Tried again at the next start.
        Assert.Empty(Open().Entries);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void Chat_muting_is_only_offered_when_the_chat_is_known()
    {
        Assert.True(FilterRule.KnowsChat(Group));
        Assert.True(FilterRule.KnowsChat(Direct with { Subtitle = "Weekend Plans" }));
        Assert.False(FilterRule.KnowsChat(Direct)); // Also what an Instagram group without a name looks like.
        var rule = FilterRule.ForSenderInApp(Direct);
        Assert.True(rule.Matches(Direct));
        Assert.False(rule.Matches(Direct with { App = "Instagram" }));
    }
}
