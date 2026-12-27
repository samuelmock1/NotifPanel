namespace NotifPanel.Core;

/// <summary>Decides which apps and people get through while it is switched on.</summary>
public sealed class FocusMode
{
    public const string OffId = "off";
    /// <summary>No pop-ups at all, not even from VIPs, until it is switched off.</summary>
    public const string DoNotDisturbId = "dnd";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>What happens to anything not in the lists below.</summary>
    public bool AllowOthers { get; set; } = true;
    public bool PopUps { get; set; } = true;
    public List<string> AllowedPeople { get; set; } = [];
    public List<string> BlockedPeople { get; set; } = [];
    public List<string> AllowedApps { get; set; } = [];
    public List<string> BlockedApps { get; set; } = [];

    public static List<FocusMode> Defaults() =>
    [
        new() { Id = OffId, Name = "Off" },
        DoNotDisturb(),
        new() { Id = "study", Name = "Study", AllowOthers = false },
        new() { Id = "gaming", Name = "Gaming", PopUps = false }
    ];

    private static FocusMode DoNotDisturb() => new() { Id = DoNotDisturbId, Name = "Do not disturb", PopUps = false };

    /// <summary>For settings saved before this mode existed.</summary>
    public static void AddMissing(List<FocusMode> modes)
    {
        if (!modes.Exists(m => m.Id == DoNotDisturbId)) modes.Insert(Math.Min(1, modes.Count), DoNotDisturb());
    }

    /// <summary>
    /// People count more than apps, and blocking counts more than allowing:
    /// blocked person, allowed person, blocked app, allowed app, then everything else.
    /// Returns why it was hidden, or null if it gets through.
    /// </summary>
    public string? WhyHidden(Notice n)
    {
        if (Id is OffId or DoNotDisturbId) return null;
        if (BlockedPeople.Find(p => People.IsFrom(n, p)) is { } person) return $"{Name} mode blocks {person}";
        if (AllowedPeople.Exists(p => People.IsFrom(n, p))) return null;
        if (BlockedApps.Find(a => Filters.IsApp(n, a)) is { } app) return $"{Name} mode blocks {app}";
        if (AllowedApps.Exists(a => Filters.IsApp(n, a))) return null;
        return AllowOthers ? null : $"{Name} mode only lets through chosen people and apps";
    }
}
