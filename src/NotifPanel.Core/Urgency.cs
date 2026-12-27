using System.Text.RegularExpressions;

namespace NotifPanel.Core;

/// <summary>
/// Guesses which messages matter now, with simple English word patterns on this PC. Two strengths: one of the user's own
/// words ("urgent") also gets through mutes and focus modes; plans and pressing messages are only listed first.
/// </summary>
public static partial class Urgency
{
    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\b(?:no (?:rush|hurry)|(?:not|isn't|nothing|never) (?:that |very |really |super )?(?:urgent|important)|whenever|when you (?:get|have|'ve got) (?:a |some )?(?:min|minute|chance|moment|sec|second|time))\b", Any)]
    private static partial Regex Calm();
    [GeneratedRegex(@"\bunsubscribe\b|\d ?% off\b|\b(?:sale|discount|promo|voucher|giveaway|special offer|offer ends|deals?)\b", Any)]
    private static partial Regex Advert();
    [GeneratedRegex(@"\b(?:(?:call|ring|phone) me|answer (?:me|your phone)|pick up (?:the|your) phone|need (?:you|help|your help)|help me|hurry|right (?:now|away)|straight away|immediately|as soon as (?:you can|possible)|where are you|are you (?:ok|okay|here|there)|running (?:\S+ ){0,3}late|don't be late|i'm (?:here|outside)|waiting for you|emergency|important|deadline|last minute|cancell?ed|due (?:today|tonight|tomorrow))\b", Any)]
    private static partial Regex Pressing();
    [GeneratedRegex(@"\b(?:today|tonight|tomorrow|tmrw?|this (?:morning|afternoon|evening|weekend)|(?:mon|tues|wednes|thurs|fri|satur|sun)day|(?:at|by|before|until|till|around) \d{1,2}|\d{1,2}:\d{2}|\d{1,2} ?[ap]m)\b", Any)]
    private static partial Regex When();
    [GeneratedRegex(@"\?|\b(?:meet(?:ing)?|come|coming|free|busy|available|dinner|lunch|breakfast|appointment|interview|exam|test|due|call|see you|be there|let's|can you|could you|reschedule|moved|book(?:ed)?|leaving|pick (?:you|me) up)\b", Any)]
    private static partial Regex Plan();

    /// <summary>Contains one of the user's own urgent words.</summary>
    public static bool HasWord(Notice n, AppSettings settings) =>
        settings.Urgent && Read(n) is var text && settings.UrgentWords.Exists(w => People.ContainsWords(text, w)) && !Calm().IsMatch(text);

    public static bool IsUrgent(Notice n, AppSettings settings)
    {
        if (!settings.Urgent) return false;
        if (HasWord(n, settings)) return true;
        var text = Read(n);
        if (Calm().IsMatch(text) || Advert().IsMatch(text)) return false;
        return Pressing().IsMatch(text) || (When().IsMatch(text) && (Plan().IsMatch(text) || IsCalendar(n)));
    }

    private static bool IsCalendar(Notice n) => n.App.Contains("calendar", StringComparison.OrdinalIgnoreCase) || n.App.Equals("Reminders", StringComparison.OrdinalIgnoreCase);

    /// <summary>The message. The title is a person's name in most apps, but an email's subject may be in it.</summary>
    private static string Read(Notice n) =>
        (n.App.Contains("mail", StringComparison.OrdinalIgnoreCase) || n.App.Contains("outlook", StringComparison.OrdinalIgnoreCase)
            ? $"{n.Title}\n{n.Subtitle}\n{n.Text}" : n.Text).Replace('’', '\'');
}

/// <summary>No pop-ups between two times every day.</summary>
public static class QuietHours
{
    /// <summary>Works past midnight too. The same start and end means never.</summary>
    public static bool IsNow(AppSettings settings, TimeProvider? clock = null) =>
        settings.QuietHours && TimeOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime).IsBetween(settings.QuietFrom, settings.QuietTo);
}
