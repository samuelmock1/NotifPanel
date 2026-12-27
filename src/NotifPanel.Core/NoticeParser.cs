namespace NotifPanel.Core;

/// <summary>Turns the loose pieces of text Windows gives into app, title and text.</summary>
public static class NoticeParser
{
    /// <summary>iPhone apps looked for inside Phone Link notifications. Editable in settings.</summary>
    public static readonly string[] DefaultPhoneApps =
    [
        "Messages", "iMessage", "Instagram", "WhatsApp", "Discord", "Snapchat", "Messenger", "Facebook", "Telegram",
        "Signal", "TikTok", "Gmail", "Mail", "Outlook", "Phone", "FaceTime", "Calendar", "Reminders", "Teams",
        "Slack", "X", "Reddit", "YouTube", "Spotify"
    ];

    /// <summary>Source name for notifications read straight from the phone.</summary>
    public const string IPhone = "iPhone";

    /// <summary>Messages from this app itself, such as the timer.</summary>
    public const string Own = "NotifPanel";
    public static bool IsFromPhone(string sourceApp) => sourceApp == IPhone || IsPhoneLink(sourceApp);

    public static bool IsPhoneLink(string sourceApp) =>
        sourceApp.Contains("Phone Link", StringComparison.OrdinalIgnoreCase) ||
        sourceApp.Contains("Your Phone", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// We don't yet know where Phone Link puts the iPhone app's name. If the first or last piece of text is
    /// exactly a known app name, use it as the app and leave it out of the title and text.
    /// Otherwise everything stays under "Phone Link".
    /// </summary>
    public static (string App, string Title, string Text) Parse(
        string sourceApp, IReadOnlyList<string> parts, IEnumerable<string> phoneApps)
    {
        var rest = parts.Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var app = sourceApp;
        // At least two other pieces must remain, so a chat simply called "Phone" isn't mistaken for the app.
        if (IsPhoneLink(sourceApp) && rest.Count >= 3)
        {
            var known = phoneApps.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var index = known.Contains(rest[0]) ? 0 : known.Contains(rest[^1]) ? rest.Count - 1 : -1;
            if (index >= 0)
            {
                app = rest[index];
                rest.RemoveAt(index);
            }
        }
        return (app, rest.FirstOrDefault() ?? "", string.Join("\n", rest.Skip(1)));
    }
}
