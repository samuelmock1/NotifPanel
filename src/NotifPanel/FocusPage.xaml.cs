using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

public partial class FocusPage : Grid
{
    private readonly AppHost _host;
    private bool _loading;

    public FocusPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Auto.IsChecked = host.Settings.AutoGaming;
        ListModes(host.Settings.ActiveMode);
        IsVisibleChanged += (_, _) => ShowAppsSeen();
    }

    private void AutoChanged(object sender, RoutedEventArgs e)
    {
        _host.Settings.AutoGaming = Auto.IsChecked == true;
        _host.Apply();
    }

    private FocusMode? Mode => ModeList.SelectedItem as FocusMode;

    private void ListModes(FocusMode select)
    {
        ModeList.ItemsSource = _host.Settings.Modes.ToList();
        ModeList.SelectedItem = select;
    }

    private void ShowAppsSeen()
    {
        var apps = _host.Center.AppsSeen;
        AppsSeen.Text = apps.Count == 0 ? "" : "Apps seen so far: " + string.Join(", ", apps);
    }

    private void ModeChosen(object sender, SelectionChangedEventArgs e)
    {
        if (Mode is not { } m) return;
        var isOff = m.Id is FocusMode.OffId or FocusMode.DoNotDisturbId; // These two can't be changed.
        OffText.Text = m.Id == FocusMode.OffId
            ? "Off shows everything, apart from what your rules on the “People and rules” page hide. Choose another mode on the left to change it."
            : "Do not disturb stops every pop-up, even from VIPs and urgent words, until you switch it off. Messages still arrive in the panel.";
        OffText.Visibility = isOff ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = isOff ? Visibility.Collapsed : Visibility.Visible;
        Delete.IsEnabled = !isOff;
        _loading = true;
        NameBox.Text = m.Name;
        ShowOthers.IsChecked = m.AllowOthers;
        HideOthers.IsChecked = !m.AllowOthers;
        PopUps.IsChecked = m.PopUps;
        AllowPeople.Text = string.Join("\n", m.AllowedPeople);
        BlockPeople.Text = string.Join("\n", m.BlockedPeople);
        AllowApps.Text = string.Join("\n", m.AllowedApps);
        BlockApps.Text = string.Join("\n", m.BlockedApps);
        _loading = false;
        ShowAppsSeen();
    }

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (_loading || Mode is not { } m) return;
        if (NameBox.Text.Trim().Length > 0) m.Name = NameBox.Text.Trim();
        m.AllowOthers = ShowOthers.IsChecked == true;
        m.PopUps = PopUps.IsChecked == true;
        m.AllowedPeople = Lines(AllowPeople);
        m.BlockedPeople = Lines(BlockPeople);
        m.AllowedApps = Lines(AllowApps);
        m.BlockedApps = Lines(BlockApps);
        if (sender == NameBox) ModeList.Items.Refresh();
        _host.ApplySoon();
    }

    private static List<string> Lines(TextBox box) =>
        box.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    private void NewMode(object sender, RoutedEventArgs e)
    {
        var mode = new FocusMode { Name = "New mode" };
        _host.Settings.Modes.Add(mode);
        _host.Apply();
        ListModes(mode);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void DeleteMode(object sender, RoutedEventArgs e)
    {
        if (Mode is not { } m || m.Id is FocusMode.OffId or FocusMode.DoNotDisturbId) return;
        if (MessageBox.Show($"Delete the mode “{m.Name}”?", "NotifPanel", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        _host.Settings.Modes.Remove(m);
        if (_host.Settings.ActiveModeId == m.Id) _host.Settings.ActiveModeId = FocusMode.OffId;
        _host.Apply();
        ListModes(_host.Settings.ActiveMode);
    }
}
