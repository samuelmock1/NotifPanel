using NotifPanel.Core;

namespace NotifPanel.Tests;

public class AppChoiceTests
{
    private static readonly Dictionary<string, string> Apps = new(StringComparer.OrdinalIgnoreCase) { ["Discord"] = "discord-id", ["Photos"] = "photos-id" };
    private static Notice From(string key, string app, string source = "iPhone", string id = "") => new() { Key = key, SourceApp = source, App = app, AppId = id };

    [Fact]
    public void Opens_the_same_app_on_the_PC()
    {
        Assert.Equal("discord-id", AppChoice.Find(From("ios-com.hammerandchisel.discord-1", "Discord"), Apps));
        Assert.Equal("exact", AppChoice.Find(From("win-1", "Discord", "Discord", "exact"), Apps));
        Assert.Null(AppChoice.Find(From("ios-com.burbn.instagram-1", "Instagram"), Apps));
        Assert.Null(AppChoice.Find(From("ios-com.apple.mobileslideshow-1", "Photos"), Apps));
        Assert.Equal("discord-id", AppChoice.Find(From("win-1", "Discord", "Phone Link", "phone-link-id"), Apps));
    }

    [Fact]
    public void A_Discord_link_is_for_the_channel_and_opens_in_Discord()
    {
        static Notice In(string title) => new() { Key = "k", SourceApp = "iPhone", App = "Discord", Title = title };
        var s = new AppSettings();
        Replies.Link(In("Maya (#general, Game Night)"), "https://discord.com/channels/12/34", s);
        Assert.NotNull(Replies.FindLink(In("Tom (#general, Game Night)"), s));
        Assert.Null(Replies.FindLink(In("Tom (#memes, Game Night)"), s));
        Assert.Null(Replies.FindLink(In("Maya"), s));
        Replies.Link(In("Tom (#general, Game Night)"), "https://discord.com/channels/12/56", s);
        Assert.Single(s.LinkedChats); // Replaced, not doubled.

        Assert.Equal("discord://-/channels/12/34", Replies.DiscordAddress("https://discord.com/channels/12/34"));
        Assert.Equal("discord://-/channels/@me/34", Replies.DiscordAddress("https://discord.com/channels/@me/34/56"));
        Assert.Null(Replies.DiscordAddress("https://discord.com/invite/abc"));
        Assert.Null(Replies.DiscordAddress("https://example.com/channels/12/34"));
    }

    [Theory]
    [InlineData("45", 45)]
    [InlineData(" 2 hours ", 120)]
    [InlineData("1h 30m", 90)]
    [InlineData("an hour and a half", 90)]
    [InlineData("1 day", 1440)]
    [InlineData("7 days", 10080)]
    [InlineData("8 days", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    [InlineData("soon", null)]
    [InlineData("99999999999", null)]
    [InlineData("Mum 5 minutes", null)]
    public void Reads_a_typed_length(string text, int? minutes) => Assert.Equal(minutes, Commands.ReadTime(text));
}
