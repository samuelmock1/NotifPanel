using NotifPanel.Core;

namespace NotifPanel.Tests;

public static class Make
{
    private static int _n;
    public static Notice Notice(string app = "Messages", string title = "Mum", string text = "hi", int minute = 0,
        bool demo = false, bool backlog = false, string? key = null) => new()
    {
        Key = key ?? $"k{++_n}", SourceApp = "Phone Link", App = app, Title = title, Text = text,
        Time = new DateTimeOffset(2026, 1, 1, 12, minute, 0, TimeSpan.Zero), IsDemo = demo, IsBacklog = backlog
    };
}

public class CenterTests
{
    [Fact]
    public void Newest_is_first_and_dismiss_removes()
    {
        var c = new NoticeCenter(new AppSettings());
        Notice a = Make.Notice(minute: 1), b = Make.Notice(minute: 2);
        c.Add(b); c.Add(a);
        Assert.Equal([b, a], c.Visible);
        c.Dismiss([b]);
        Assert.Equal([a], c.Visible);
    }

    [Fact]
    public void Dismissed_stay_away_after_a_restart_unless_they_change()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "state.json");
        var first = new NoticeCenter(new AppSettings(), new(path));
        var n = Make.Notice(text: "SECRET");
        first.Add(n);
        first.Dismiss(first.Visible);
        Assert.DoesNotContain("SECRET", File.ReadAllText(path));

        var second = new NoticeCenter(new AppSettings(), new(path));
        second.Add(n with { IsBacklog = true });
        Assert.Empty(second.Visible);
        second.Add(n with { Text = "new text" });
        Assert.Single(second.Visible);
    }

    [Fact]
    public void Updates_replace_and_the_list_is_capped()
    {
        var c = new NoticeCenter(new AppSettings());
        c.Add(Make.Notice(key: "x", text: "1"));
        c.Add(Make.Notice(key: "x", text: "2"));
        Assert.Equal("2", Assert.Single(c.Visible).Text);
        for (var i = 0; i < NoticeCenter.MaxItems + 5; i++) c.Add(Make.Notice(minute: 5));
        Assert.Equal(NoticeCenter.MaxItems, c.Visible.Count);
        Assert.DoesNotContain(c.Visible, n => n.Key == "x");
    }
}
