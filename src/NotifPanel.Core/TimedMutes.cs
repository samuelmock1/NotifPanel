namespace NotifPanel.Core;

/// <summary>No pop-ups from one person, one app, or one person in one app, until a time. Their cards still reach the panel.</summary>
public sealed class TimedMute
{
    public string Person { get; set; } = "";
    public string App { get; set; } = "";
    public DateTimeOffset Until { get; set; }

    public bool Matches(Notice n) => (Person.Length > 0 || App.Length > 0)
        && (Person.Length == 0 || People.IsFrom(n, Person)) && (App.Length == 0 || Filters.IsApp(n, App));

    public string Name => Person.Length > 0 && App.Length > 0 ? $"{Person} in {App}" : Person.Length > 0 ? Person : App;
}

public sealed class TimedMutes(AppSettings settings, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public List<TimedMute> Active => settings.TimedMutes.FindAll(m => m.Until > _clock.GetUtcNow());
    public bool IsMuted(Notice n) => Active.Exists(m => m.Matches(n));
    public string Label(TimedMute m) => MuteTimer.Describe(m.Until - _clock.GetUtcNow());

    /// <summary>Starts again from now if the same person or app is already muted.</summary>
    public void Add(string person, string app, int minutes)
    {
        var mute = new TimedMute
        {
            Person = person.Trim(), App = app.Trim(),
            Until = _clock.GetUtcNow().AddMinutes(Math.Clamp(minutes, 1, MuteTimer.MaxMinutes))
        };
        settings.TimedMutes.RemoveAll(m => m.Until <= _clock.GetUtcNow() || m.Name.Equals(mute.Name, StringComparison.CurrentCultureIgnoreCase));
        settings.TimedMutes.Add(mute);
    }

    /// <summary>Ends every mute for a person or app. "Alex" also ends one for "Alex Carter".</summary>
    public int Remove(string name) => settings.TimedMutes.RemoveAll(m => People.ContainsWords(m.Name, name));
}
