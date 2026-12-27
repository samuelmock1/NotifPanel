using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NotifPanel.Core;

/// <summary>A message in the iPhone's inbox, or a contact (no text). Only ever held in memory.</summary>
public sealed record PhoneEntry(string Name, string Number, string Text = "");

/// <summary>Works out who a text or iMessage reply goes to, and how to write it for the iPhone. Never guesses.</summary>
public static partial class Texting
{
    [GeneratedRegex(@"<msg\s(?<all>(?:[^>""]|""[^""]*"")*)>")]
    private static partial Regex Message();
    [GeneratedRegex(@"(?<key>[\w-]+)\s*=\s*""(?<value>[^""]*)""")]
    private static partial Regex Attribute();

    /// <summary>A message that arrived in the iPhone's Messages app and was read straight from the iPhone.</summary>
    public static bool IsText(Notice n) => n.SourceApp == NoticeParser.IPhone && n.App == "Messages" && !n.IsDemo;

    /// <summary>The iPhone puts a group's name, or who else is in it, on the second line.</summary>
    public static bool IsGroup(Notice n) => n.Subtitle.Length > 0;

    public static List<PhoneEntry> ReadInbox(string xml) => Message().Matches(xml).Select(m =>
    {
        var a = Attribute().Matches(m.Groups["all"].Value).GroupBy(x => x.Groups["key"].Value).ToDictionary(g => g.Key, g => WebUtility.HtmlDecode(g.First().Groups["value"].Value));
        return new PhoneEntry(a.GetValueOrDefault("sender_name", "").Trim(), a.GetValueOrDefault("sender_addressing", "").Trim(), a.GetValueOrDefault("subject", ""));
    }).ToList();

    public static List<PhoneEntry> ReadContacts(string cards)
    {
        var found = new List<PhoneEntry>();
        var name = "";
        // A long line continues on the next one after a space.
        foreach (var line in cards.ReplaceLineEndings("\n").Replace("\n ", "").Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Split(';')[0].Split('.')[^1].ToUpperInvariant();
            var value = line[(colon + 1)..].Trim();
            if (key == "BEGIN") name = "";
            else if (key == "FN") name = value.Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
            else if (key == "TEL" && IsNumber(value)) found.Add(new(name, value));
        }
        return found;
    }

    /// <summary>The one number this message came from, or null with the reason.</summary>
    /// <param name="contacts">Only used if the inbox doesn't settle it.</param>
    public static (string? Number, string Problem) FindNumber(Notice n, IReadOnlyList<PhoneEntry> inbox, IReadOnlyList<PhoneEntry> contacts)
    {
        bool Same(PhoneEntry e) => e.Name.Equals(n.Title.Trim(), StringComparison.CurrentCultureIgnoreCase) || (IsNumber(n.Title) && Digits(e.Number) == Digits(n.Title));
        var from = inbox.Where(Same).ToList();
        var exact = Numbers(from.Where(e => SameText(e.Text, n.Text)));
        if (exact.Count == 1) return (exact[0], "");
        var all = exact.Count > 1 ? exact : Numbers(from.Concat(contacts.Where(Same)));
        if (all.Count == 1) return (all[0], "");
        if (all.Count > 1) return (null, $"{n.Title} has more than one number, and I can't tell which one this came from.");
        return IsNumber(n.Title) ? (Clean(n.Title), "") : (null, $"I couldn't find a phone number for {n.Title}.");
    }

    private static List<string> Numbers(IEnumerable<PhoneEntry> entries) =>
        entries.Where(e => IsNumber(e.Number)).DistinctBy(e => Digits(e.Number)).Select(e => Clean(e.Number)).ToList();

    private static bool IsNumber(string s) => s.Count(char.IsAsciiDigit) >= 5 && s.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+()-./".Contains(c));
    private static string Clean(string s) => string.Concat(s.Where(c => char.IsAsciiDigit(c) || c == '+'));

    /// <summary>The last nine digits, so +61 412… and 0412… are the same number.</summary>
    private static string Digits(string s)
    {
        var d = string.Concat(s.Where(char.IsAsciiDigit));
        return d.Length > 9 ? d[^9..] : d;
    }

    private static bool SameText(string a, string b)
    {
        static string Plain(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))).TrimEnd('…');
        (a, b) = (Plain(a), Plain(b));
        // Either side may have been cut short, but only a long one.
        return a.Length > 0 && (a == b || (Math.Min(a.Length, b.Length) >= 40 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal))));
    }

    /// <summary>The reply in the form Bluetooth messaging uses (bMessage). The iPhone decides between iMessage and SMS.</summary>
    public static byte[] Write(string number, string text)
    {
        text = text.ReplaceLineEndings("\r\n").Replace("END:MSG", "/END:MSG");
        var message = $"BEGIN:MSG\r\n{text}\r\nEND:MSG\r\n";
        return Encoding.UTF8.GetBytes("BEGIN:BMSG\r\nVERSION:1.0\r\nSTATUS:READ\r\nTYPE:SMS_GSM\r\nFOLDER:telecom/msg/outbox\r\nBEGIN:BENV\r\n" +
            $"BEGIN:VCARD\r\nVERSION:2.1\r\nN:;;;;\r\nTEL:{Clean(number)}\r\nEND:VCARD\r\n" +
            $"BEGIN:BBODY\r\nCHARSET:UTF-8\r\nLENGTH:{Encoding.UTF8.GetByteCount(message)}\r\n{message}END:BBODY\r\nEND:BENV\r\nEND:BMSG\r\n");
    }
}
