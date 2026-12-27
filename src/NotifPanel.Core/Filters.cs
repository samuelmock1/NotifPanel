namespace NotifPanel.Core;

/// <param name="Reason">Why it was hidden, in plain words; empty when shown.</param>
public sealed record Decision(bool Shown, string Reason = "", string RuleId = "")
{
    public static readonly Decision Show = new(true);
}

/// <summary>The one place that decides whether a notification is shown.</summary>
public static class Filters
{
    /// <summary>Matches the iPhone app or the Windows app, so "Phone Link" covers everything from the phone.</summary>
    public static bool IsApp(Notice n, string app) =>
        app.Trim().Length > 0 &&
        (n.App.Equals(app.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
         n.SourceApp.Equals(app.Trim(), StringComparison.CurrentCultureIgnoreCase));

    public static bool IsVip(Notice n, AppSettings settings) => settings.Vips.Exists(v => People.IsFrom(n, v));

    /// <summary>Only rules hide, in every mode and even VIPs and urgent words. A focus mode just stops pop-ups.</summary>
    public static Decision Decide(Notice n, AppSettings settings)
    {
        if (n.SourceApp == NoticeParser.Own) return Decision.Show;
        return settings.Rules.Find(r => r.Enabled && r.Matches(n)) is { } rule ? new(false, rule.Describe(), rule.Id) : Decision.Show;
    }
}
