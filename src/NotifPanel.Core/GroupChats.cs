namespace NotifPanel.Core;

/// <summary>Finds messages from the same Instagram group chat, so they can be folded away under one heading.</summary>
public static class GroupChats
{
    /// <summary>The group's name, or null if it isn't an Instagram group or the group has no name.</summary>
    public static string? Name(Notice n)
    {
        if (!Replies.IsInstagram(n.App)) return null;
        // The iPhone gives a group's name separately. A colon in its messages is only something the person wrote.
        var name = n.Subtitle.Trim().Length > 0 ? n.Subtitle : n.SourceApp == NoticeParser.IPhone ? "" : MessageLine.Of(n).Where;
        return name.Trim() is { Length: > 0 } known ? known : null;
    }

    /// <summary>
    /// Brings each group's messages together where its newest one is. Everything else keeps its place. A single message
    /// needs no heading, unless the chat is folded: then it must not come out by itself.
    /// </summary>
    public static List<(string? Chat, List<T> Items)> Gather<T>(IEnumerable<T> items, Func<T, Notice> notice, Func<string, bool> isFolded)
    {
        var result = new List<(string? Chat, List<T> Items)>();
        var chats = new Dictionary<string, List<T>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (Name(notice(item)) is not { } name) { result.Add((null, [item])); continue; }
            if (chats.TryGetValue(name, out var chat)) { chat.Add(item); continue; }
            result.Add((name, chats[name] = [item]));
        }
        return result.ConvertAll(r => r.Chat != null && r.Items.Count == 1 && !isFolded(r.Chat) ? (null, r.Items) : r);
    }
}
