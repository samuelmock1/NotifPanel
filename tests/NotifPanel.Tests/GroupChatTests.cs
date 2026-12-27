using NotifPanel.Core;

namespace NotifPanel.Tests;

public class GroupChatTests
{
    private static Notice Phone(string title, string group, string text, string app = "Instagram") =>
        new() { Key = title + text, SourceApp = NoticeParser.IPhone, App = app, Title = title, Subtitle = group, Text = text };

    private static string Shape(List<(string? Chat, List<Notice> Items)> rows) =>
        string.Join(" | ", rows.Select(r => $"{r.Chat ?? "-"}:{string.Join(",", r.Items.Select(i => i.Text))}"));

    [Fact]
    public void Only_named_instagram_groups_count()
    {
        Assert.Equal("Weekend", GroupChats.Name(Phone("Jake", "Weekend", "hi")));
        Assert.Null(GroupChats.Name(Phone("Jake", "", "hi")));
        Assert.Null(GroupChats.Name(Phone("Jake", "", "note: bring snacks"))); // A direct message with a colon.
        Assert.Null(GroupChats.Name(Phone("Jake", "Weekend", "hi", app: "Messages")));
        Assert.Equal("Weekend", GroupChats.Name(new() { Key = "1", SourceApp = "Demo", App = "Instagram", Title = "Weekend", Text = "Jake: hi" }));
    }

    [Fact]
    public void Messages_come_together_at_the_newest_one()
    {
        Notice[] all = [Phone("A", "", "1"), Phone("B", "Trip", "2"), Phone("C", "Flat", "3"), Phone("D", "", "4"), Phone("E", "trip", "5")];
        Assert.Equal("-:1 | Trip:2,5 | -:3 | -:4", Shape(GroupChats.Gather(all, n => n, _ => false)));
    }

    [Fact]
    public void A_folded_chat_stays_folded_with_one_message() =>
        Assert.Equal("Flat:3", Shape(GroupChats.Gather([Phone("C", "Flat", "3")], n => n, name => name == "Flat")));

    [Fact]
    public void On_unless_switched_off() => Assert.True(new AppSettings().FoldGroupChats);
}
