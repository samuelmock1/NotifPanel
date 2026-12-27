namespace NotifPanel.Core;

/// <summary>Which program on this PC belongs to a notification.</summary>
public static class AppChoice
{
    /// <param name="byName">The PC's apps: name, then Windows' id for it.</param>
    public static string? Find(Notice n, IReadOnlyDictionary<string, string> byName)
    {
        if (n.IsDemo) return null;
        if (n.AppId.Length > 0 && !NoticeParser.IsPhoneLink(n.SourceApp)) return n.AppId;
        // Apple's own apps share names with Windows' (Photos, Calendar), but not what's in them.
        if (n.Key.StartsWith("ios-com.apple.", StringComparison.OrdinalIgnoreCase)) return null;
        return byName.GetValueOrDefault(n.App);
    }
}
