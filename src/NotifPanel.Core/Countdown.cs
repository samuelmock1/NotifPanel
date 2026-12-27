namespace NotifPanel.Core;

/// <summary>One timer, kept in the settings so it carries on after a restart.</summary>
public sealed class Countdown(AppSettings settings, TimeProvider? clock = null)
{
    public const int MaxMinutes = 24 * 60;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string Label => settings.TimerEnds is { } ends ? MuteTimer.Describe(ends - _clock.GetUtcNow()) : "";

    public void Start(int minutes) =>
        (settings.TimerMinutes, settings.TimerEnds) = (Math.Clamp(minutes, 1, MaxMinutes), _clock.GetUtcNow().AddMinutes(Math.Clamp(minutes, 1, MaxMinutes)));

    public void Stop() => settings.TimerEnds = null;

    /// <summary>The message to show if the timer has just run out. Only once.</summary>
    public Notice? TakeFinished()
    {
        if (settings.TimerEnds is not { } ends || ends > _clock.GetUtcNow()) return null;
        settings.TimerEnds = null;
        var text = $"Your timer for {Length(settings.TimerMinutes)} has finished.";
        return new Notice
        {
            // IsBacklog: the app shows this pop-up itself, whatever is muted.
            Key = $"timer-{ends.UtcTicks}", SourceApp = NoticeParser.Own, App = "Timer", Title = "Time's up", Text = text, Parts = [text],
            Time = ends.ToOffset(_clock.LocalTimeZone.GetUtcOffset(ends)), IsBacklog = true
        };
    }

    public static string Length(int minutes)
    {
        static string Part(int n, string word) => n == 0 ? "" : $"{n} {word}{(n == 1 ? "" : "s")}";
        return $"{Part(minutes / 60, "hour")} {Part(minutes % 60, "minute")}".Trim();
    }
}
