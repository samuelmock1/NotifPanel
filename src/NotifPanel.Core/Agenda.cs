using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;

namespace NotifPanel.Core;

/// <summary>A calendar's private link. Works like a password, so it is only saved encrypted.</summary>
public sealed class CalendarLink
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>The contents of calendars.dat, which is encrypted.</summary>
public sealed class CalendarLinks
{
    public List<CalendarLink> Links { get; set; } = [];
}

/// <summary>One event. Whole-day ones run from midnight to midnight.</summary>
public sealed record AgendaItem(DateTimeOffset Start, DateTimeOffset End, bool AllDay, string Title);

/// <summary>Reads Google Calendar's own calendar files. Doesn't go online itself and can't change anything.</summary>
public static class Agenda
{
    /// <summary>Why this isn't a Google Calendar link, or null if it is one.</summary>
    public static string? LinkProblem(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "calendar.google.com" && uri.IsDefaultPort && uri.UserInfo.Length == 0
            && uri.AbsolutePath.StartsWith("/calendar/ical/", StringComparison.Ordinal) && uri.AbsolutePath.EndsWith(".ics", StringComparison.Ordinal)
            ? null : "That isn't the right link. It starts with https://calendar.google.com/calendar/ical/ and ends with .ics.";

    /// <summary>The calendar's name, and everything not over yet today and tomorrow.</summary>
    public static (string Name, List<AgendaItem> Items) Read(string file, DateTimeOffset now, TimeZoneInfo zone)
    {
        var calendar = Ical.Net.Calendar.Load(file) ?? throw new FormatException("Not a calendar.");
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        DateTimeOffset Local(DateTime t) => new(t, zone.GetUtcOffset(t));
        DateTimeOffset At(CalDateTime t) => !t.HasTime || t.IsFloating ? Local(DateTime.SpecifyKind(t.Value, DateTimeKind.Unspecified))
            : TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(t.AsUtc, DateTimeKind.Utc)), zone);

        var end = Local(today.AddDays(2));
        // A day extra on both sides, because the file's time zones can differ from this PC's.
        var items = calendar.GetOccurrences<CalendarEvent>(new CalDateTime(DateTime.SpecifyKind(today.AddDays(-1), DateTimeKind.Utc)))
            .TakeWhileBefore(new CalDateTime(DateTime.SpecifyKind(today.AddDays(3), DateTimeKind.Utc)))
            .Select(o => (Event: (CalendarEvent)o.Source, o.Period))
            .Where(o => !string.Equals(o.Event.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            .Select(o =>
            {
                var start = At(o.Period.StartTime);
                var allDay = !o.Period.StartTime.HasTime;
                var finish = o.Period.EffectiveEndTime is { } e ? At(e) : allDay ? Local(start.DateTime.AddDays(1)) : start;
                return new AgendaItem(start, finish, allDay, string.IsNullOrWhiteSpace(o.Event.Summary) ? "Busy" : o.Event.Summary.Trim());
            })
            .Where(i => i.Start < end && (i.End > now || i.Start >= now)).ToList();
        return (calendar.Properties.FirstOrDefault(p => p.Name == "X-WR-CALNAME")?.Value as string ?? "Google Calendar", items);
    }

    /// <summary>The next few to show, whole-day ones first within each day.</summary>
    public static List<(string When, string Title)> Next(IEnumerable<AgendaItem> items, DateTimeOffset now, int most)
    {
        var today = now.Date;
        return items.Where(i => i.End > now || i.Start >= now)
            .Select(i => (Item: i, Day: i.Start.Date < today ? today : i.Start.Date)).Where(i => i.Day <= today.AddDays(1))
            .OrderBy(i => i.Day).ThenByDescending(i => i.Item.AllDay).ThenBy(i => i.Item.Start).DistinctBy(i => (i.Item.Start, i.Item.End, i.Item.Title)).Take(most)
            .Select(i => (i.Day > today ? $"Tomorrow{(i.Item.AllDay ? "" : $" {i.Item.Start:t}")}" : i.Item.AllDay ? "Today" : i.Item.Start <= now ? $"Now, until {i.Item.End:t}" : $"{i.Item.Start:t}", i.Item.Title)).ToList();
    }
}
