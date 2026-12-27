namespace NotifPanel.Core;

/// <summary>How a new notification appears.</summary>
public enum PopUpStyle { Banners, KillFeed, Ticker, Glow, Pill, Dock }

public enum PopUpSide { Left, Centre, Right }

/// <summary>A message split up for one line: who wrote it, in which chat, and what.</summary>
public sealed record MessageLine(string Who, string Where, string Said)
{
    public static MessageLine Of(Notice n)
    {
        var said = n.Text.ReplaceLineEndings(" ").Trim();
        // The iPhone puts a group's name on its own line. Other apps write "Anish: hello" under the group's name.
        if (n.Subtitle.Length > 0 && People.InText(n) == null) return new(n.Title.Length > 0 ? n.Title : n.App, n.Subtitle, said);
        if (n.App is not ("Messages" or "iMessage") && Faces.IsChatApp(n.App) && n.Title.Length > 0 && People.InText(n) is { } name && name != n.Title && name.Split(' ').Length <= 3)
            return new(name, n.Title, said[(said.IndexOf(':') + 1)..].Trim());
        return new(n.Title.Length > 0 ? n.Title : n.App, "", said);
    }
}

/// <summary>A colour for each app. Icons keep their own; these are for lights, rings and names.</summary>
public static class AppColours
{
    private static readonly Dictionary<string, (string Strong, string Name)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Messages"] = ("#34C759", "#6BE58F"), ["iMessage"] = ("#34C759", "#6BE58F"), ["WhatsApp"] = ("#25D366", "#5EE89A"),
        ["Discord"] = ("#5865F2", "#B4BAFF"), ["Instagram"] = ("#E1306C", "#FF9CC0"), ["Gmail"] = ("#EA4335", White), ["Snapchat"] = ("#FFFC00", White),
        ["Telegram"] = ("#2AABEE", White), ["Messenger"] = ("#0A7CFF", White), ["YouTube"] = ("#FF0000", White), ["Spotify"] = ("#1DB954", White),
        ["Calendar"] = ("#FF453A", White), ["Phone"] = ("#34C759", White), ["FaceTime"] = ("#34C759", White), ["Outlook"] = ("#0F6CBD", White),
        ["Teams"] = ("#6264A7", White), ["Slack"] = ("#E01E5A", White), ["Reddit"] = ("#FF4500", White), ["TikTok"] = ("#25F4EE", White)
    };
    private const string White = "#FFFFFF";

    public static string Strong(string app) => Known.TryGetValue(app, out var c) ? c.Strong : "#8E9BFF";
    /// <summary>Easy to read as text on a dark line.</summary>
    public static string Name(string app) => Known.TryGetValue(app, out var c) ? c.Name : White;
}

/// <summary>Sorts messages by person instead of by app.</summary>
public static class Faces
{
    private static readonly HashSet<string> ChatApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Messages", "iMessage", "WhatsApp", "Instagram", "Discord", "Snapchat", "Telegram", "Messenger", "Signal", "Phone", "FaceTime",
        "Teams", "Microsoft Teams", "Slack", "WeChat", "LINE", "Viber", "Facebook", "Threads", "X", "Skype", "Google Chat"
    };

    public static bool IsChatApp(string app) => ChatApps.Contains(app);

    /// <summary>The person, or the group for a group chat. Null for things that aren't from anybody, such as a calendar.</summary>
    public static string? Of(Notice n)
    {
        if (!IsChatApp(n.App) || n.Title.Length == 0) return null;
        var line = MessageLine.Of(n);
        var name = line.Where.Length > 0 ? line.Where : line.Who;
        // Discord adds the place: "Eli (#general, Game Night)".
        var place = name.IndexOf(" (", StringComparison.Ordinal);
        return place > 0 ? name[..place] : name;
    }

    /// <summary>One or two letters for a face, different from the ones already used if possible.</summary>
    public static string Initials(string name, IReadOnlyCollection<string> taken)
    {
        var words = name.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToList();
        if (words.Count == 0 || name.TrimStart().StartsWith('+')) // A phone number: its end says more than its start.
        {
            var digits = string.Concat(name.Where(char.IsLetterOrDigit));
            return digits.Length == 0 ? "?" : digits[^Math.Min(2, digits.Length)..].ToUpper();
        }
        var usual = string.Concat(words.Take(2).Select(w => char.ToUpper(w[0])));
        if (!taken.Contains(usual)) return usual;
        foreach (var letter in words[0].Skip(1).Concat(words.Skip(1).SelectMany(w => w.Skip(1))).Where(char.IsLetterOrDigit))
            if ($"{char.ToUpper(words[0][0])}{char.ToLower(letter)}" is var other && !taken.Contains(other)) return other;
        return usual;
    }
}
