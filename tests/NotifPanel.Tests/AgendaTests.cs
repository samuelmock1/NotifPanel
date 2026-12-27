using System.Globalization;
using NotifPanel.Core;

namespace NotifPanel.Tests;

public class AgendaTests
{
    private static readonly TimeZoneInfo Sydney = TimeZoneInfo.FindSystemTimeZoneById("Australia/Sydney");
    // Saturday 26 December 2026, 3 PM in Sydney (UTC+11).
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 15, 0, 0, TimeSpan.FromHours(11));

    private static List<AgendaItem> Read(string events) => Agenda.Read(
        $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:x\r\nX-WR-CALNAME:Mine\r\n{events.ReplaceLineEndings("\r\n")}\r\nEND:VCALENDAR\r\n", Now, Sydney).Items;

    private static string Event(string start, string end, string title, string more = "") =>
        $"BEGIN:VEVENT\nUID:{title}@x\nDTSTAMP:20260101T000000Z\nDTSTART{start}\nDTEND{end}\nSUMMARY:{title}{(more.Length > 0 ? "\n" + more : "")}\nEND:VEVENT\n";

    private static List<string> Lines(string events)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("en-GB");
        try { return Agenda.Next(Read(events.TrimEnd()), Now, 10).Select(i => $"{i.When}: {i.Title}").ToList(); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Shows_what_is_left_today_and_tomorrow_in_local_time() => Assert.Equal(
        ["Today: Holiday", "Now, until 15:30: Going on", "18:00: Dinner", "Tomorrow 09:30: Dentist"],
        Lines(Event(":20261226T223000Z", ":20261226T233000Z", "Dentist") + Event(":20261226T070000Z", ":20261226T080000Z", "Dinner") +
            Event(":20261226T033000Z", ":20261226T043000Z", "Going on") + Event(":20261226T010000Z", ":20261226T020000Z", "Over") +
            Event(";VALUE=DATE:20261226", ";VALUE=DATE:20261227", "Holiday") + Event(":20261228T010000Z", ":20261228T020000Z", "Too far")));

    [Fact]
    public void Repeating_events_follow_their_changes()
    {
        const string zone = ";TZID=Australia/Sydney";
        Assert.Equal(["17:00: Gym", "Tomorrow 20:00: Gym late"], Lines(
            Event($"{zone}:20250101T170000", $"{zone}:20250101T180000", "Gym", "RRULE:FREQ=DAILY") +
            // Tomorrow's was moved and renamed.
            $"BEGIN:VEVENT\nUID:Gym@x\nDTSTAMP:20260101T000000Z\nRECURRENCE-ID{zone}:20261227T170000\nDTSTART{zone}:20261227T200000\nDTEND{zone}:20261227T210000\nSUMMARY:Gym late\nEND:VEVENT\n" +
            // Today's was deleted.
            Event($"{zone}:20261219T160000", $"{zone}:20261219T170000", "Club", $"RRULE:FREQ=WEEKLY\nEXDATE{zone}:20261226T160000")));
    }

    [Fact]
    public void Long_events_and_cancelled_ones() => Assert.Equal(["Today: Trip"],
        Lines(Event(";VALUE=DATE:20261220", ";VALUE=DATE:20270102", "Trip") + Event(":20261226T070000Z", ":20261226T080000Z", "Off", "STATUS:CANCELLED")));

    [Fact]
    public void The_same_event_in_two_calendars_shows_once()
    {
        var item = new AgendaItem(Now.AddHours(1), Now.AddHours(2), false, "Dinner");
        Assert.Single(Agenda.Next([item, item with { }], Now, 4));
        Assert.Equal(4, Agenda.Next(Enumerable.Range(0, 9).Select(i => item with { Title = $"{i}" }), Now, 4).Count);
    }

    [Fact]
    public void Reads_the_name_and_an_empty_calendar()
    {
        Assert.Equal("Mine", Agenda.Read("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nX-WR-CALNAME:Mine\r\nEND:VCALENDAR\r\n", Now, Sydney).Name);
        Assert.Empty(Read("X-A:b"));
    }

    [Theory]
    [InlineData("https://calendar.google.com/calendar/ical/me%40gmail.com/private-abc123/basic.ics", true)]
    [InlineData(" https://calendar.google.com/calendar/ical/x/public/basic.ics ", true)]
    [InlineData("http://calendar.google.com/calendar/ical/x/private-a/basic.ics", false)]
    [InlineData("https://calendar.google.com.evil.example/calendar/ical/x/basic.ics", false)]
    [InlineData("https://calendar.google.com/calendar/embed?src=me", false)]
    [InlineData("https://me@calendar.google.com/calendar/ical/x/basic.ics", false)]
    [InlineData("hello", false)]
    public void Only_accepts_google_calendar_links(string link, bool good) => Assert.Equal(good, Agenda.LinkProblem(link) == null);
}
