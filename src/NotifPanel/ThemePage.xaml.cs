using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Themes and layouts.</summary>
public partial class ThemePage : StackPanel
{
    private readonly AppHost _host;
    private bool _ready;

    public ThemePage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        var s = host.Settings;
        PopUpLook.ItemsSource = PanelLook.ItemsSource = new Dictionary<CardLook, string>
        {
            [CardLook.Standard] = "Standard: small icon at the top",
            [CardLook.BigIcon] = "Big icon on the side",
            [CardLook.Compact] = "Compact: one line"
        };
        (PopUpLook.SelectedValue, PanelLook.SelectedValue) = (s.PopUpLook, s.PanelLook);
        ListThemes();
        ReplyArrow.IsChecked = s.ReplyArrow;
        _ready = true;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var s = _host.Settings;
        (s.PopUpLook, s.PanelLook) = ((CardLook)PopUpLook.SelectedValue, (CardLook)PanelLook.SelectedValue);
        s.ReplyArrow = ReplyArrow.IsChecked == true;
        _host.Apply();
    }

    /// <summary>Choosing one in the list only shows it.</summary>
    private void Looked(object sender, RoutedEventArgs e)
    {
        if (ThemeBox.SelectedItem is not ThemeVm theme) return;
        Preview.DataContext = theme;
        (UseButton.IsEnabled, UseButton.Content) = (!theme.IsInUse, theme.IsInUse ? "In use" : "Use this theme");
    }

    private void Use(object sender, RoutedEventArgs e)
    {
        if (ThemeBox.SelectedItem is not ThemeVm { IsInUse: false } theme) return;
        _host.Settings.ThemeId = theme.Id;
        _host.Apply();
        foreach (var t in _themes) t.IsInUse = t == theme;
        Looked(sender, e);
    }

    /// <summary>For tests: show one, and use it.</summary>
    internal void TestTheme(string id, bool use) { ThemeBox.SelectedValue = id; if (use) Use(this, new()); }

    private List<ThemeVm> _themes = [];

    private void ListThemes()
    {
        var s = _host.Settings;
        var now = Theme.Find(s.ThemeId, s.OwnThemes).Id;
        var themes = _themes = Themes.Offered.Concat(s.OwnThemes).Select(t => new ThemeVm(t) { IsInUse = t.Id == now }).ToList();
        ThemeBox.ItemsSource = themes;
        _ = Dispatcher.InvokeAsync(() => ThemeVm.DrawAsync(_host, themes), System.Windows.Threading.DispatcherPriority.Background);
        ThemeBox.SelectedValue = now;
    }

    private void DeleteTheme(object sender, RoutedEventArgs e)
    {
        var theme = (ThemeVm)((FrameworkElement)sender).DataContext;
        if (MessageBox.Show(Window.GetWindow(this)!, $"Delete “{theme.Name}”? This can't be undone.", "Delete theme", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _host.DeleteTheme(theme.Id);
        _ready = false;
        ListThemes();
        _ready = true;
    }

    private void OpenStudio(object sender, RoutedEventArgs e)
    {
        new StudioWindow(_host) { Owner = Window.GetWindow(this) }.ShowDialog();
        _ready = false;
        ListThemes();
        _ready = true;
    }
}
