using System.Windows;
using System.Windows.Controls;

namespace NotifPanel;

/// <summary>Settings for urgent messages and quiet hours.</summary>
public partial class AlertsPage : StackPanel
{
    private sealed record Choice(TimeOnly Time) { public string Label => Time.ToString("t"); }

    private readonly AppHost _host;
    private readonly bool _ready;

    public AlertsPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        var s = host.Settings;
        (Urgent.IsChecked, Quiet.IsChecked) = (s.Urgent, s.QuietHours);
        Words.Text = string.Join("\n", s.UrgentWords);
        // Every half hour, plus whatever is already set.
        var times = Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30)).Append(s.QuietFrom).Append(s.QuietTo)
            .Distinct().Order().Select(t => new Choice(t)).ToList();
        (From.ItemsSource, To.ItemsSource) = (times, times);
        (From.SelectedValue, To.SelectedValue) = (s.QuietFrom, s.QuietTo);
        ShowEnabled();
        _ready = true;
    }

    private void ShowEnabled()
    {
        Words.IsEnabled = Urgent.IsChecked == true;
        From.IsEnabled = To.IsEnabled = Quiet.IsChecked == true;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var s = _host.Settings;
        (s.Urgent, s.QuietHours) = (Urgent.IsChecked == true, Quiet.IsChecked == true);
        (s.QuietFrom, s.QuietTo) = ((TimeOnly)From.SelectedValue, (TimeOnly)To.SelectedValue);
        ShowEnabled();
        _host.Apply();
    }

    private void WordsEdited(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        _host.Settings.UrgentWords = Words.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        _host.ApplySoon();
    }
}
