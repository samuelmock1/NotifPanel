using NotifPanel.Core;

namespace NotifPanel.Tests;

public class SameMessageTests
{
    private static readonly DateTimeOffset Noon = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static int _n;
    private static Notice Phone(string title, string text, int seconds = 0, string app = "Discord") =>
        new() { Key = $"ios-{++_n}", SourceApp = NoticeParser.IPhone, App = app, Title = title, Text = text, Time = Noon.AddSeconds(seconds) };
    private static Notice Pc(string title, string text, int seconds = 0, string app = "Discord") =>
        new() { Key = $"win-{++_n}", SourceApp = app, App = app, AppId = "id", WindowsId = 7, Title = title, Text = text, Time = Noon.AddSeconds(seconds) };

    [Theory]
    [InlineData("Maya", "hey", "Maya", "hey", 100, true)]
    [InlineData("Maya (#general, Game Night)", "anyone on tonight?", "Game Night", "Maya: anyone  on tonight?", 100, true)]
    [InlineData("Maya", "this is quite a long message", "Maya", "This is quite a lon…", 5, true)]
    [InlineData("Maya", "ok", "Tom", "ok", 100, false)] // Two people can both say ok.
    [InlineData("Maya", "hey", "Maya", "hello", 1, false)] // Close together isn't enough.
    [InlineData("Maya", "see you tomorrow then", "Maya", "see you tomorrow then", 400, false)]
    [InlineData("Maya", "", "Maya", "", 0, false)]
    public void Knows_one_message_on_both_devices(string pcTitle, string pcText, string phoneTitle, string phoneText, int apart, bool same)
    {
        Assert.Equal(same, SameMessage.Is(Pc(pcTitle, pcText), Phone(phoneTitle, phoneText, apart)));
        Assert.Equal(same, SameMessage.Is(Phone(phoneTitle, phoneText, apart), Pc(pcTitle, pcText)));
    }

    [Fact]
    public void Never_merges_one_device_or_two_apps()
    {
        Assert.False(SameMessage.Is(Phone("Maya", "hey"), Phone("Maya", "hey")));
        Assert.False(SameMessage.Is(Pc("Maya", "hey", app: "Slack"), Phone("Maya", "hey")));
        Assert.True(SameMessage.Is(Pc("Maya", "hey", app: "WhatsApp"), Phone("Maya", "hey", app: "\u200eWhatsApp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shows_and_announces_it_once_whichever_comes_first(bool phoneFirst)
    {
        var center = new NoticeCenter(new AppSettings());
        var popped = 0;
        center.PopUp += _ => popped++;
        var (phone, pc) = (Phone("Maya", "hey", 2), Pc("Maya", "hey"));
        foreach (var n in phoneFirst ? new[] { phone, pc } : [pc, phone]) center.Add(n);
        var card = Assert.Single(center.Visible);
        Assert.Equal((1, "id", 7u), (popped, card.AppId, card.WindowsId)); // Either way it can open the PC's app.
        Assert.Single(center.Search(""));

        // The same words again are a new message, on both.
        center.Add(Pc("Maya", "hey", 20));
        center.Add(Phone("Maya", "hey", 21));
        Assert.Equal(2, center.Visible.Count);
    }

    [Fact]
    public void The_copy_does_not_come_back_after_dismissing()
    {
        var center = new NoticeCenter(new AppSettings());
        var (phone, pc) = (Phone("Maya", "hey", 60), Pc("Maya", "hey"));
        center.Add(pc);
        center.Dismiss([pc]);
        center.Add(phone); // The phone was late.
        Assert.Empty(center.Visible);
        center.Add(phone with { IsBacklog = true }); // And lists it again.
        Assert.Empty(center.Visible);
    }
}
