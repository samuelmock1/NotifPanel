using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PopUpStyleTests
{
    private static Notice N(string app, string title, string text, string subtitle = "") =>
        new() { Key = title + text, SourceApp = "Phone Link", App = app, Title = title, Text = text, Subtitle = subtitle };

    [Theory]
    [InlineData("Instagram", "Weekend Plans", "Jake: who's driving?", "", "Jake", "Weekend Plans", "who's driving?")]
    [InlineData("Messages", "Jake", "who's driving?", "Weekend Plans", "Jake", "Weekend Plans", "who's driving?")]
    [InlineData("Messages", "Mum", "Reminder: dentist at 3", "", "Mum", "", "Reminder: dentist at 3")]
    [InlineData("Gmail", "Shop", "Order: on its way", "", "Shop", "", "Order: on its way")]
    [InlineData("Discord", "Tom", "one\ntwo", "", "Tom", "", "one two")]
    [InlineData("Clock", "", "Time is up", "", "Clock", "", "Time is up")]
    public void SplitsAMessageIntoWhoWhereAndWhat(string app, string title, string text, string subtitle, string who, string where, string said) =>
        Assert.Equal(new MessageLine(who, where, said), MessageLine.Of(N(app, title, text, subtitle)));

    [Fact]
    public void GroupsHaveOneFaceAndCalendarsNone()
    {
        Assert.Equal("Weekend Plans", Faces.Of(N("Instagram", "Weekend Plans", "Jake: hi")));
        Assert.Equal("Weekend Plans", Faces.Of(N("Instagram", "Weekend Plans", "Priya: yes")));
        Assert.Equal("Maya", Faces.Of(N("Discord", "Maya (#general, Game Night)", "anyone on?")));
        Assert.Null(Faces.Of(N("Calendar", "Dentist", "09:30")));
    }

    [Theory]
    [InlineData("Alex Carter", "", "AC")]
    [InlineData("Alex Carter", "AC", "Al")]
    [InlineData("mum", "", "M")]
    [InlineData("jake.w", "", "JW")]
    [InlineData("+44 7700 900123", "", "23")]
    [InlineData("🍕", "", "?")]
    public void InitialsStayDifferent(string name, string taken, string expected) =>
        Assert.Equal(expected, Faces.Initials(name, taken.Split(',')));

    [Fact]
    public void AppColoursCanBeRead()
    {
        foreach (var app in new[] { "Messages", "Discord", "Instagram", "WhatsApp", "Something else" })
        {
            Assert.NotNull(Contrast.Read(AppColours.Strong(app)));
            Assert.NotNull(Contrast.Read(AppColours.Name(app)));
        }
    }
}
