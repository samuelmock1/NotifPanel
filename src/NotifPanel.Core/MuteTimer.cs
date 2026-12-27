namespace NotifPanel.Core;

/// <summary>"Mute for X minutes": no pop-ups until the time runs out. The panel still collects notifications.</summary>
public sealed class MuteTimer(AppSettings settings, TimeProvider? clock = null)
{
    public const int MaxMinutes = 7 * 24 * 60;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public TimeSpan Remaining =>
        settings.MutedUntil is { } until && until > _clock.GetUtcNow() ? until - _clock.GetUtcNow() : TimeSpan.Zero;

    public bool IsMuted => Remaining > TimeSpan.Zero;

    /// <summary>Starts again from now; it doesn't add to time already left.</summary>
    public void MuteFor(int minutes) =>
        settings.MutedUntil = _clock.GetUtcNow().AddMinutes(Math.Clamp(minutes, 1, MaxMinutes));

    public void Unmute() => settings.MutedUntil = null;

    /// <summary>How much of a mute of this length is left, from 1 down to 0.</summary>
    public double Part(double minutes) => Math.Clamp(Remaining.TotalMinutes / Math.Max(1, minutes), 0, 1);

    /// <summary>For example "14:32 left" or "1:05:00 left"; empty when not muted.</summary>
    public string Label => Describe(Remaining);

    public static string Describe(TimeSpan remaining)
    {
        var left = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        if (left <= TimeSpan.Zero) return "";
        return left.TotalHours >= 1
            ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00} left"
            : $"{left.Minutes}:{left.Seconds:00} left";
    }
}
