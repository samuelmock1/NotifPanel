using System.Text;
using NotifPanel.Core;

namespace NotifPanel.Tests;

public class AncsTests
{
    private static byte[] Value(byte id, string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        return [id, (byte)b.Length, (byte)(b.Length >> 8), .. b];
    }

    private static byte[] Answer(uint uid) => [.. Ancs.DetailsHeader(uid), .. Value(0, "com.burbn.instagram"),
        .. Value(1, "Jake"), .. Value(2, "Weekend Plans"), .. Value(3, "snacks 🍕"), .. Value(5, "20261226T024500")];

    [Fact]
    public void Events_are_read()
    {
        Assert.Equal(new AncsEvent(AncsEventKind.Added, true, 0x04030201), Ancs.ParseEvent([0, 4, 6, 1, 1, 2, 3, 4]));
        Assert.Null(Ancs.ParseEvent([0, 0, 0]));
        Assert.Equal([0, 1, 2, 3, 4], Ancs.DetailsHeader(0x04030201));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(20)]
    [InlineData(500)]
    public void Answers_are_joined_whatever_the_piece_size(int size)
    {
        // The first piece always holds at least the header; Bluetooth sends 20 bytes or more.
        var whole = Answer(9);
        var a = new AncsAnswer(Ancs.DetailsHeader(9), Ancs.Wanted);
        var result = a.Add(whole[..Math.Min(5 + size, whole.Length)]);
        for (var i = 5 + size; i < whole.Length; i += size) result = a.Add(whole[i..Math.Min(i + size, whole.Length)]);
        Assert.Equal("snacks 🍕", result![Ancs.Message]);
    }

    [Fact]
    public void Answers_to_phone_link_are_skipped()
    {
        var a = new AncsAnswer(Ancs.DetailsHeader(9), Ancs.Wanted);
        Assert.Null(a.Add(Answer(8)));
        Assert.Equal("Jake", a.Add(Answer(9))![Ancs.Title]);
    }

    [Fact]
    public void Becomes_a_notice_that_rules_understand()
    {
        var d = new AncsAnswer(Ancs.DetailsHeader(9), Ancs.Wanted).Add(Answer(9))!;
        var n = Ancs.ToNotice(d, "Instagram", false, DateTimeOffset.Now);
        Assert.Equal(new DateTime(2026, 12, 26, 2, 45, 0), n.Time.LocalDateTime);
        Assert.DoesNotContain("Jake", n.Key);
        Assert.Equal(n.Key, Ancs.ToNotice(d, "Instagram", true, DateTimeOffset.Now).Key);
        Assert.True(new FilterRule { Value = "Jake", Chat = "Weekend Plans" }.Matches(n));
        Assert.True(FilterRule.ForChat(n).Matches(n));
        Assert.Equal(Replies.PhoneLink, Replies.WhatToOpen(n with { App = "Messages" }, new AppSettings()));
    }
}
