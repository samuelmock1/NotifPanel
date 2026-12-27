using System.Globalization;

namespace NotifPanel.Core;

/// <summary>Whether two notifications are one message that reached both this PC and the iPhone.</summary>
public static class SameMessage
{
    /// <summary>An app may wait before it also tells the phone.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(3), Together = TimeSpan.FromSeconds(15);
    /// <summary>Texts this long aren't the same by chance.</summary>
    private const int Telling = 12;

    public static bool Is(Notice a, Notice b)
    {
        if (a.IsDemo || b.IsDemo || NoticeParser.IsFromPhone(a.SourceApp) == NoticeParser.IsFromPhone(b.SourceApp)) return false;
        var apart = (a.Time - b.Time).Duration();
        if (apart > Longest || Plain(a.App) != Plain(b.App)) return false;
        var (one, two) = (Plain(a.Text), Plain(b.Text));
        if (one.Length == 0 || two.Length == 0) return false;
        var (shorter, longer) = one.Length <= two.Length ? (one, two) : (two, one);
        var cut = shorter.EndsWith('…') || shorter.EndsWith("...", StringComparison.Ordinal);
        if (cut) shorter = shorter.TrimEnd('…', '.').TrimEnd();
        // The same, the same with "Name: " in front, or the start of it.
        var same = longer == shorter || longer.EndsWith(": " + shorter, StringComparison.Ordinal)
            || cut && shorter.Length >= Telling && longer.Contains(shorter, StringComparison.Ordinal);
        return same && (shorter.Length >= Telling || apart <= Together || Names(a).Any(x => Names(b).Any(y => People.ContainsWords(x, y) || People.ContainsWords(y, x))));
    }

    private static IEnumerable<string> Names(Notice n) => People.Candidates(n).Append(n.Subtitle).Where(s => s.Trim().Length > 0);

    /// <summary>Without differences you can't see: capitals, spacing and invisible characters.</summary>
    private static string Plain(string s) =>
        string.Join(' ', string.Concat(s.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
