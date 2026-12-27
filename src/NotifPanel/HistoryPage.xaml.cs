using System.Windows;
using System.Windows.Controls;

namespace NotifPanel;

public partial class HistoryPage : StackPanel
{
    private const int MostShown = 100;
    private readonly AppHost _host;

    public HistoryPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Keep.IsChecked = host.Settings.KeepHistory;
        Loaded += (_, _) => { _host.Center.Changed += ShowList; ShowList(); if (!host.Quiet) SearchBox.Focus(); };
        Unloaded += (_, _) => _host.Center.Changed -= ShowList;
    }

    private void ShowList()
    {
        var found = _host.Center.Search(SearchBox.Text);
        List.ItemsSource = found.Take(MostShown).Select(n => new CardVm(n)).ToList();
        Count.Text = found.Count == 0 ? (SearchBox.Text.Trim().Length > 0 ? "Nothing found." : "Nothing yet.")
            : found.Count > MostShown ? $"{found.Count} found, showing the newest {MostShown}. Type a name, app or word to narrow it down."
            : $"{found.Count} found. Type a name, app or word to search.";
    }

    private void KeepChanged(object sender, RoutedEventArgs e) { _host.Center.KeepHistory(Keep.IsChecked == true); _host.Apply(); }
    private void SearchChanged(object sender, TextChangedEventArgs e) { if (IsLoaded) ShowList(); }
    private void ClearHistory(object sender, RoutedEventArgs e) { _host.Center.ClearHistory(); ShowList(); }
}
