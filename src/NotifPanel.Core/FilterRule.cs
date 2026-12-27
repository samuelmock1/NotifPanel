using System.Text.RegularExpressions;

namespace NotifPanel.Core;

public enum RuleField { Sender, Title, Text, TitleOrText }
public enum RuleMatch { Is, ContainsWords, Contains, StartsWith, Pattern }

/// <summary>Hides notifications that match. All the filled-in conditions must be true.</summary>
public sealed class FilterRule
{
    private static readonly TimeSpan PatternTimeLimit = TimeSpan.FromMilliseconds(100);

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public RuleField Field { get; set; } = RuleField.Sender;
    public RuleMatch Match { get; set; } = RuleMatch.Is;
    public string Value { get; set; } = "";
    /// <summary>Only in this app; empty means every app.</summary>
    public string App { get; set; } = "";
    /// <summary>Only when the title contains this; empty means every chat.</summary>
    public string Chat { get; set; } = "";

    public bool Matches(Notice n)
    {
        if (Value.Trim().Length == 0) return false; // A blank rule must never hide everything.
        if (App.Trim().Length > 0 && !Filters.IsApp(n, App)) return false;
        if (Chat.Trim().Length > 0 && !People.ContainsWords(n.Title, Chat) && !People.ContainsWords(n.Subtitle, Chat)) return false;
        return Field switch
        {
            RuleField.Sender => People.Candidates(n).Any(Test),
            RuleField.Title => Test(n.Title) || Test(n.Subtitle),
            RuleField.Text => Test(n.Text),
            _ => Test(n.Title) || Test(n.Subtitle) || Test(n.Text)
        };
    }

    private bool Test(string text)
    {
        const StringComparison any = StringComparison.CurrentCultureIgnoreCase;
        text = text.Trim();
        var value = Value.Trim();
        switch (Match)
        {
            case RuleMatch.Is: return text.Equals(value, any);
            case RuleMatch.ContainsWords: return People.ContainsWords(text, value);
            case RuleMatch.Contains: return text.Contains(value, any);
            case RuleMatch.StartsWith: return text.StartsWith(value, any);
            default:
                try { return Regex.IsMatch(text, value, RegexOptions.IgnoreCase, PatternTimeLimit); }
                catch (ArgumentException) { return false; } // Not a valid pattern; the editor says so.
                catch (RegexMatchTimeoutException) { return false; }
        }
    }

    /// <summary>What's wrong with this rule, or null.</summary>
    public string? Problem()
    {
        if (Value.Trim().Length == 0) return "Please fill in the name or words to look for.";
        if (Match != RuleMatch.Pattern) return null;
        try { _ = new Regex(Value); return null; }
        catch (ArgumentException e) { return "The advanced pattern isn't valid: " + e.Message; }
    }

    public string Describe()
    {
        var field = Field switch
        {
            RuleField.Sender => "the person", RuleField.Title => "the title",
            RuleField.Text => "the text", _ => "the title or text"
        };
        var match = Match switch
        {
            RuleMatch.Is => "is", RuleMatch.ContainsWords => "has the word(s)", RuleMatch.Contains => "contains",
            RuleMatch.StartsWith => "starts with", _ => "fits the pattern"
        };
        return $"Hide when {field} {match} “{Value.Trim()}”"
            + (App.Trim().Length > 0 ? $", only in {App.Trim()}" : "")
            + (Chat.Trim().Length > 0 ? $", only in the chat “{Chat.Trim()}”" : "");
    }

    /// <summary>Starting point for "Mute this sender": that person, everywhere.</summary>
    public static FilterRule ForSender(Notice n) => new() { Value = People.Sender(n) };

    /// <summary>False when only a name was supplied: it could be a direct message or a group, and there is no way to tell.</summary>
    public static bool KnowsChat(Notice n) => n.Subtitle.Length > 0 || People.InText(n) != null;

    /// <summary>Starting point for muting a person in one app only.</summary>
    public static FilterRule ForSenderInApp(Notice n) => new() { Value = People.Sender(n), App = n.App };

    /// <summary>Starting point for "Mute this chat": that exact title, in that app.</summary>
    public static FilterRule ForChat(Notice n) => new() { Field = RuleField.Title, Value = n.Subtitle.Length > 0 ? n.Subtitle : n.Title, App = n.App };
}
