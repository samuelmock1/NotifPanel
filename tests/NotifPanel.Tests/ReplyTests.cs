using NotifPanel.Core;

namespace NotifPanel.Tests;

public class ReplyTests
{
    private static readonly Notice Insta = Make.Notice("Instagram", "Weekend Plans", "Jake: hi");
    private const string Url = "https://www.instagram.com/direct/t/123/";

    [Fact]
    public void Opens_the_right_place()
    {
        var s = new AppSettings();
        Assert.Equal(Replies.InstagramInbox, Replies.WhatToOpen(Insta, s));
        Assert.Equal(Replies.PhoneLink, Replies.WhatToOpen(Make.Notice("Messages"), s));
        Assert.Null(Replies.WhatToOpen(Make.Notice("Outlook") with { SourceApp = "Outlook" }, s));

        Replies.Link(Insta, Url, s);
        Assert.Equal(Url, Replies.WhatToOpen(Insta with { Title = "weekend plans ", Text = "Priya: ok" }, s));
        Assert.Equal(Replies.InstagramInbox, Replies.WhatToOpen(Insta with { Title = "Flat 12" }, s));
        Replies.Link(Insta, "https://www.instagram.com/direct/t/1234/", s);
        Replies.Link(Insta, Url, s);
        Assert.Equal(["1234", "123"], Replies.InstagramChats(Insta, s).OrderDescending()); // Same name, two people.
        Assert.Empty(Replies.InstagramChats(Insta with { Title = "Flat 12" }, s));

        var discord = Make.Notice("Discord", "Tom");
        Replies.Link(discord, "https://discord.com/channels/1/2", s);
        Replies.Link(discord, "https://discord.com/channels/1/3", s);
        Assert.Equal("https://discord.com/channels/1/3", Assert.Single(s.LinkedChats, l => l.App == "Discord").Url);
    }

    [Theory]
    [InlineData("Instagram", Url, true)]
    [InlineData("Instagram", "https://instagram.com.evil.example/direct", false)]
    [InlineData("Instagram", "https://evilinstagram.com/", false)]
    [InlineData("Instagram", "http://www.instagram.com/direct/t/1", false)]
    [InlineData("Instagram", "www.instagram.com/direct/t/1", false)]
    [InlineData("Discord", "https://discord.com/channels/1/2", true)]
    [InlineData("Discord", "file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("Discord", "", false)]
    public void Only_safe_addresses_are_accepted(string app, string url, bool ok) =>
        Assert.Equal(ok, Replies.UrlProblem(app, url) == null);

    [Theory]
    [InlineData(Url, "123")]
    [InlineData("https://www.instagram.com/direct/t/123", "123")]
    [InlineData("https://www.instagram.com/direct/inbox/", null)]
    [InlineData("https://www.instagram.com/accounts/login/?next=/direct/t/123/", null)]
    [InlineData("https://evil.example/direct/t/123/", null)]
    [InlineData(null, null)]
    public void Knows_which_chat_an_address_is(string? url, string? id) => Assert.Equal(id, Replies.InstagramChatId(url));

    [Fact]
    public void Message_is_compared_with_and_without_a_name_in_front()
    {
        Assert.Equal(["Jake:hithere", "hithere"], Replies.MessageForms(Insta with { Text = "Jake: hi\n there…" }));
        Assert.Empty(Replies.MessageForms(Insta with { Text = "" }));
    }

    [Fact]
    public void A_group_never_uses_the_senders_private_chat()
    {
        var s = new AppSettings();
        Replies.Link(Insta, Url, s);
        var group = Insta with { Subtitle = "Flat 12" };
        Assert.Null(Replies.FindLink(group, s));
        Replies.Link(group, Url + "9", s);
        Assert.Equal(Url, Replies.FindLink(Insta, s)?.Url);
    }

    [Fact]
    public void A_bad_address_in_the_file_is_never_opened()
    {
        var s = new AppSettings { LinkedChats = [new() { App = "Instagram", Title = "Weekend Plans", Url = "calc.exe" }] };
        Assert.Equal(Replies.InstagramInbox, Replies.WhatToOpen(Insta, s));
    }
}
