using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

public partial class HiddenPage : StackPanel
{
    private sealed record Row(HiddenEntry Entry, FilterRule? Rule)
    {
        public string Heading => $"{Entry.App}  ·  {Entry.Time.ToLocalTime():ddd d MMM}, {Entry.Time.ToLocalTime():t}";
        public Visibility RuleButton => Rule == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static readonly int[] Limits = [0, 50, 200, 500, HiddenLog.MostAllowed];
    private readonly AppHost _host;

    public HiddenPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        LimitBox.ItemsSource = Limits.Select(n => n == 0 ? "none (don't save)" : n.ToString()).ToList();
        LimitBox.SelectedIndex = Math.Max(0, Array.FindLastIndex(Limits, n => n <= host.Settings.HiddenLimit));
        Loaded += (_, _) => { _host.Center.Changed += ShowList; ShowList(); };
        Unloaded += (_, _) => _host.Center.Changed -= ShowList;
    }

    private void ShowList()
    {
        List.ItemsSource = _host.Hidden.Entries
            .Select(e => new Row(e, _host.Settings.Rules.Find(r => r.Id == e.RuleId))).ToList();
        Empty.Visibility = _host.Hidden.Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearList(object sender, RoutedEventArgs e) { _host.Hidden.Clear(); ShowList(); }

    private void EditRule(object sender, RoutedEventArgs e)
    {
        if (((Row)((FrameworkElement)sender).DataContext).Rule is { } rule) RuleEditor.Open(_host, rule);
    }

    private void LimitChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || LimitBox.SelectedIndex < 0) return;
        _host.Settings.HiddenLimit = Limits[LimitBox.SelectedIndex];
        _host.Apply();
    }
}
