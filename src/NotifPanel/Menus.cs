using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Menu entries shared by the panel and the tray icon.</summary>
public static class Menus
{
    public static ContextMenu New() => new() { Style = (System.Windows.Style)System.Windows.Application.Current.FindResource("AppMenu") };

    public static MenuItem Item(string text, Action action, bool ticked = false)
    {
        // A TextBlock, because plain text would turn underscores in names into shortcut letters.
        var item = new MenuItem { Header = new TextBlock { Text = ticked ? "✓  " + text : text } };
        item.Click += (_, _) => action();
        return item;
    }

    public static IEnumerable<Control> Mute(AppHost host)
    {
        if (host.Mute.IsMuted)
        {
            yield return Item($"Unmute now ({host.Mute.Label})", host.Unmute);
            yield return new Separator();
        }
        yield return Item("Do not disturb, until I turn it off",
            () => host.SetMode(host.DoNotDisturb ? FocusMode.OffId : FocusMode.DoNotDisturbId), ticked: host.DoNotDisturb);
        foreach (var minutes in new[] { 15, 30, 60 })
            yield return Item($"Mute for {minutes} minutes", () => host.MuteFor(minutes));
        yield return Item("Custom…", () =>
        {
            AskMinutes(host, "Mute everything for how long?", minutes => host.MuteFor(minutes));
        });
    }

    public static IEnumerable<Control> Modes(AppHost host) =>
        host.Settings.Modes.Select(m => Item(m.Name, () => host.SetMode(m.Id), ticked: m.Id == host.Settings.ActiveMode.Id));

    public static string OrderName(PanelOrder order) => order == PanelOrder.ByTime ? "Newest first" : "Grouped by app";

    public static IEnumerable<Control> Orders(AppHost host) =>
        Enum.GetValues<PanelOrder>().Select(o => Item(OrderName(o), () => host.SetOrder(o), ticked: o == host.Settings.Order));

    public static IEnumerable<Control> Card(AppHost host, CardVm card)
    {
        var n = card.Notice;
        var name = People.Sender(n);
        if (PcApps.Find(n) is { } id) yield return Item($"Open {n.App}", () => host.OpenApp(id));
        if (name.Length > 0)
            yield return Times(host, $"Mute {name} for", $"Mute {name} for how long?", minutes => host.MuteOne(name, "", minutes));
        if (n.App.Length > 0)
            yield return Times(host, $"Mute {n.App} for", $"Mute {n.App} for how long?", minutes => host.MuteOne("", n.App, minutes));
        if (host.Center.IsUrgent(n)) yield return Item("Not urgent", () => host.Center.SetNotUrgent(n));
        yield return Times(host, "Snooze this card for", "Bring this card back after how long?", minutes => host.Snooze(n, minutes));
        if (name.Length > 0)
        {
            var vip = host.Settings.Vips.Exists(v => v.Equals(name, StringComparison.CurrentCultureIgnoreCase));
            yield return Item($"Always let {name} through (VIP)", () => host.SetVip(name, !vip), ticked: vip);
        }
        yield return new Separator();
        if (People.Sender(n).Length > 0)
            yield return Item($"Mute {People.Sender(n)} everywhere…", () => host.SuggestRule(FilterRule.ForSender(n)));
        if (n.Title.Length > 0)
        {
            if (FilterRule.KnowsChat(n))
                yield return Item($"Mute this chat ({(n.Subtitle.Length > 0 ? n.Subtitle : n.Title)})…", () => host.SuggestRule(FilterRule.ForChat(n)));
            yield return Item($"Mute {People.Sender(n)} only in {n.App}…", () => host.SuggestRule(FilterRule.ForSenderInApp(n)));
        }
        yield return new Separator();
        if (n.Title.Length > 0)
            yield return Item(Replies.IsInstagram(n.App) || Replies.FindLink(n, host.Settings) == null ? "Link this chat…" : "Change this chat's link…", () => host.LinkChat(n));
        yield return Item("Show details", () => host.ShowDetails(n));
    }

    private static MenuItem Times(AppHost host, string text, string question, Action<int> choose)
    {
        var menu = new MenuItem { Header = new TextBlock { Text = text } };
        foreach (var (minutes, label) in new[] { (15, "15 minutes"), (30, "30 minutes"), (60, "1 hour"), (180, "3 hours") })
            menu.Items.Add(Item(label, () => choose(minutes)));
        menu.Items.Add(Item("Custom…", () => AskMinutes(host, question, choose)));
        return menu;
    }

    public const string TimeHelp = "Type a time such as 45 minutes, 2 hours or 1 day. The most is 7 days.";

    /// <summary>Asks in the panel itself, or in a small window if the panel is closed (from the tray icon).</summary>
    private static void AskMinutes(AppHost host, string question, Action<int> choose)
    {
        if (host.AsWindow is { IsActive: true } window) { window.AskTime(question, choose); return; }
        if (host.Panel.IsOpen) { host.Panel.AskTime(question, choose); return; }
        var answer = InputDialog.Ask("NotifPanel", question, "45 minutes", text => Commands.ReadTime(text) != null ? null : TimeHelp);
        if (answer != null && Commands.ReadTime(answer) is { } minutes) choose(minutes);
    }
}
