namespace NotifPanel.Core;

/// <summary>Decides which apps and people may pop up while it is switched on. Everything still arrives in the panel.</summary>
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

    /// <summary>The ids of the modes to show where only a few fit: the first ones, and always the one that is on.</summary>
    public static IReadOnlyList<string> Few(IReadOnlyList<FocusMode> modes, string on, int most)
    {
        var first = modes.Take(most).Select(m => m.Id).ToList();
        if (first.Contains(on) || !modes.Any(m => m.Id == on)) return first;
        first[^1] = on;
        return first;
    }

    /// <summary>For settings saved before this mode existed.</summary>
    public static void AddMissing(List<FocusMode> modes)
    {
        if (!modes.Exists(m => m.Id == DoNotDisturbId)) modes.Insert(Math.Min(1, modes.Count), DoNotDisturb());
    }

    /// <summary>
    /// People count more than apps, and blocking counts more than allowing:
    /// blocked person, allowed person, blocked app, allowed app, then everything else.
    /// </summary>
    public bool LetsPopUp(Notice n)
    {
        if (Id == OffId) return true;
        if (Id == DoNotDisturbId || !PopUps) return false;
        if (BlockedPeople.Exists(p => People.IsFrom(n, p))) return false;
        if (AllowedPeople.Exists(p => People.IsFrom(n, p))) return true;
        if (BlockedApps.Exists(a => Filters.IsApp(n, a))) return false;
        return AllowOthers || AllowedApps.Exists(a => Filters.IsApp(n, a));
    }
}
