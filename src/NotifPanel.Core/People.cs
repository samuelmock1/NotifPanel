using System.Text.RegularExpressions;

namespace NotifPanel.Core;

/// <summary>Works out who a notification is from. A best guess, because Phone Link's exact format isn't known yet.</summary>
public static partial class People
{
    // "Jake: who's driving?" - a short name, a colon, a space. Not "https://" or "10:30".
    [GeneratedRegex(@"^\s*(?<name>[^:\r\n]{1,40}):\s+\S")]
    private static partial Regex NameThenColon();

    /// <summary>The name before a colon at the start of the text, as group chats usually show it.</summary>
    public static string? InText(Notice n)
    {
        var match = NameThenColon().Match(n.Text);
        return match.Success ? match.Groups["name"].Value.Trim() : null;
    }

    public static string Sender(Notice n) => InText(n) ?? n.Title;

    /// <summary>
    /// Every name it could be from: before the colon, and the title. Both are used, so a direct message from
    /// Mum saying "Reminder: dentist" still counts as being from Mum.
    /// </summary>
    public static IEnumerable<string> Candidates(Notice n)
    {
        if (InText(n) is { } name) yield return name;
        yield return n.Title;
    }

    /// <summary>"Alex" matches "Alex" and "Alex Carter", but not "Alexander". Ignores capitals.</summary>
    public static bool ContainsWords(string text, string words)
    {
        words = words.Trim();
        if (words.Length == 0) return false;
        for (var i = text.IndexOf(words, StringComparison.CurrentCultureIgnoreCase); i >= 0;
             i = i + 1 < text.Length ? text.IndexOf(words, i + 1, StringComparison.CurrentCultureIgnoreCase) : -1)
        {
            var end = i + words.Length;
            var startsClean = i == 0 || !char.IsLetterOrDigit(text[i - 1]) || !char.IsLetterOrDigit(words[0]);
            var endsClean = end >= text.Length || !char.IsLetterOrDigit(text[end]) || !char.IsLetterOrDigit(words[^1]);
            if (startsClean && endsClean) return true;
        }
        return false;
    }

    public static bool IsFrom(Notice n, string person) => Candidates(n).Any(c => ContainsWords(c, person));
}
