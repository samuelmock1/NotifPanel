namespace NotifPanel.Core;

/// <summary>One notification, whichever source it came from.</summary>
public sealed record Notice
{
    /// <summary>Unique name for this notification. Contains no message text, so it is safe to save.</summary>
    public required string Key { get; init; }

    /// <summary>The app Windows says it came from, e.g. "Phone Link".</summary>
    public required string SourceApp { get; init; }

    /// <summary>The app to show and filter by. Same as SourceApp unless an iPhone app name was recognised.</summary>
    public required string App { get; init; }

    /// <summary>Windows' id for the program on this PC, to open it. Empty for iPhone notifications.</summary>
    public string AppId { get; init; } = "";

    public string Title { get; init; } = "";
    /// <summary>Second line on some iPhone notifications, e.g. a group chat's name.</summary>
    public string Subtitle { get; init; } = "";
    public string Text { get; init; } = "";
    public DateTimeOffset Time { get; init; }

    /// <summary>When it came back from being snoozed, if it was.</summary>
    public DateTimeOffset? BackAt { get; init; }
    public DateTimeOffset SortTime => BackAt ?? Time;

    /// <summary>Every separate piece of text Windows supplied, untouched (shown under "Show details").</summary>
    public IReadOnlyList<string> Parts { get; init; } = [];

    /// <summary>Already there when the app started, so it must not pop up as if it were new.</summary>
    public bool IsBacklog { get; init; }

    /// <summary>True for made-up demo notifications.</summary>
    public bool IsDemo { get; init; }

    /// <summary>Windows' own number for it, used only to remove it from Windows too.</summary>
    public uint WindowsId { get; init; }
}
