using System.Text.RegularExpressions;

namespace NotifPanel.Core;

public enum CommandKind { Unknown, MuteAll, UnmuteAll, Mute, Unmute, Mode, Timer, StopTimer }

/// <param name="Problem">What's missing, in plain words, when the kind is Unknown.</param>
public sealed record Command(CommandKind Kind, string Person = "", string App = "", int Minutes = 0, string ModeId = "", string Problem = "");

/// <summary>Understands short typed requests such as "mute Alex for 15 minutes". Simple rules on this PC, no AI service.</summary>
public static partial class Commands
{
    public const string Help = "Try “mute Alex for 15 minutes”, “mute Instagram for 1 hour”, “study mode” or “timer 10 minutes”.";
    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Dictionary<string, int> Numbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = 1, ["an"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["ten"] = 10, ["fifteen"] = 15,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["forty five"] = 45, ["forty-five"] = 45, ["sixty"] = 60, ["ninety"] = 90
    };

    // One piece of time at the end; "1 hour 30 minutes" is read as two pieces.
    [GeneratedRegex(@"(?:^|\s+)(?:for\s+)?(?:and\s+)?(?:(?<half>half\s+an\s+hour|(?<=\sand\s+)a\s+half)|(?<n>\d{1,5}|an?|one|two|three|four|five|ten|fifteen|twenty|thirty|forty(?:[ -]five)?|sixty|ninety)\s*(?<unit>minutes?|mins?|m|hours?|hrs?|h|days?|d))$", Any)]
    private static partial Regex TimeAtEnd();
    [GeneratedRegex(@"^(?:please\s+|can you\s+|could you\s+)*(?<verb>un-?mute|mute|silence|snooze)\b\s*(?<rest>.*)$", Any)]
    private static partial Regex MuteWords();
    [GeneratedRegex(@"^(?:everything|everyone|everybody|all|all notifications|notifications|pop-?ups|it)$", Any)]
    private static partial Regex Everything();
    [GeneratedRegex(@"^(?:him|her|them|this|this (?:person|chat|sender|app)|that person)$", Any)]
    private static partial Regex Pointing();
    [GeneratedRegex(@"(?<=\S)(?:['’]s)?\s+(?:notifications|messages|pop-?ups)$", Any)]
    private static partial Regex ExtraWords();
    [GeneratedRegex(@"^(?<name>.+?)\s+(?:on|in|from)\s+(?<app>.+)$", Any)]
    private static partial Regex PersonInApp();
    [GeneratedRegex(@"^(?:please\s+)?(?<stop>turn off|stop|end|leave)?(?:turn on|switch to|go to|start|set|use)?\s*(?:the\s+)?(?:focus\s+)?(?:mode\s+)?(?:to\s+)?(?<name>.*?)(?:\s+mode)?(?:\s+on)?$", Any)]
    private static partial Regex ModeWords();

    [GeneratedRegex(@"^(?:cancel|stop|end|clear|turn off)\s+(?:the\s+|my\s+)?timer$", Any)]
    private static partial Regex StopTimer();
    [GeneratedRegex(@"^(?:please\s+)?(?:(?:set|start|make)\s+)?(?:me\s+)?(?:(?:a|the)\s+)?(?:(?<time>.+?)\s+timer|timer(?:\s+(?:for|of))?\s*(?<time>.*))$", Any)]
    private static partial Regex TimerWords();

    /// <param name="apps">App names to recognise, so "mute Instagram" is an app and "mute Samuel" a person.</param>
    public static Command Parse(string text, IEnumerable<string> apps, IReadOnlyList<FocusMode> modes)
    {
        text = text.Trim().TrimEnd('.', '!', '?').Trim();
        if (StopTimer().IsMatch(text)) return new(CommandKind.StopTimer);
        if (TimerWords().Match(text) is { Success: true } timer)
        {
            var time = timer.Groups["time"].Value.Replace('-', ' ').Trim();
            if (time.Length is > 0 and < 5 && time.All(char.IsAsciiDigit)) time += " minutes";
            var (extra, length) = TakeTime(time);
            return extra.Length == 0 && length is > 0 and <= Countdown.MaxMinutes ? new(CommandKind.Timer, Minutes: length)
                : Problem("For how long? For example “timer 10 minutes”. It can be 1 minute to 24 hours.");
        }
        if (MuteWords().Match(text) is { Success: true } mute)
        {
            var rest = mute.Groups["rest"].Value.Trim();
            var undo = mute.Groups["verb"].Value.StartsWith("un", StringComparison.OrdinalIgnoreCase);
            var minutes = 0;
            if (!undo) (rest, minutes) = TakeTime(rest);
            rest = ExtraWords().Replace(rest, "");
            if (Pointing().IsMatch(rest)) return Problem("I can't tell who that is. Type their name, or use ⋯ on their card.");

            var all = rest.Length == 0 || Everything().IsMatch(rest);
            if (undo) return all ? new(CommandKind.UnmuteAll) : Named(CommandKind.Unmute, rest, 0, apps);
            if (minutes < 1) return Problem($"For how long? For example “mute {(all ? "everything" : rest)} for 15 minutes”.");
            return all ? new(CommandKind.MuteAll, Minutes: minutes) : Named(CommandKind.Mute, rest, minutes, apps);
        }
        var words = ModeWords().Match(text);
        var name = words.Groups["name"].Value.Trim();
        if (name.ToLowerInvariant() is "mode" or "focus") name = "";
        if (name.ToLowerInvariant() is "dnd" or "don't disturb" or "don’t disturb") name = "do not disturb";
        var mode = modes.FirstOrDefault(m => m.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (words.Groups["stop"].Success && (mode != null || name.Length == 0)) return new(CommandKind.Mode, ModeId: FocusMode.OffId);
        return mode != null ? new(CommandKind.Mode, ModeId: mode.Id) : Problem(Help);
    }

    /// <summary>A length of time typed by itself. A bare number is minutes.</summary>
    /// <returns>Minutes, or null if it isn't clear or is over a week.</returns>
    public static int? ReadTime(string text)
    {
        text = text.Trim().TrimEnd('.');
        if (text.Length is > 0 and < 6 && text.All(char.IsAsciiDigit)) text += " minutes";
        var (rest, minutes) = TakeTime(text);
        return rest.Length == 0 && minutes is >= 1 and <= MuteTimer.MaxMinutes ? minutes : null;
    }

    private static Command Problem(string why) => new(CommandKind.Unknown, Problem: why);

    private static Command Named(CommandKind kind, string name, int minutes, IEnumerable<string> apps)
    {
        var known = apps.ToList();
        string? App(string s) => known.Find(a => a.Equals(s.Trim(), StringComparison.CurrentCultureIgnoreCase));
        if (App(name) is { } app) return new(kind, App: app, Minutes: minutes);
        if (PersonInApp().Match(name) is { Success: true } both && App(both.Groups["app"].Value) is { } inApp)
            return new(kind, both.Groups["name"].Value.Trim(), inApp, minutes);
        return new(kind, name, Minutes: minutes);
    }

    private static (string Name, int Minutes) TakeTime(string text)
    {
        var minutes = 0;
        while (TimeAtEnd().Match(text) is { Success: true } m)
        {
            var unit = char.ToLowerInvariant(m.Groups["unit"].Value.FirstOrDefault());
            var number = m.Groups["n"].Value;
            minutes += m.Groups["half"].Success ? 30
                : (Numbers.TryGetValue(number, out var n) ? n : int.Parse(number)) * (unit switch { 'h' => 60, 'd' => 1440, _ => 1 });
            text = text[..m.Index].Trim();
        }
        return (text, minutes);
    }
}
