using System.Windows;
using System.Windows.Controls;

namespace NotifPanel;

public partial class SettingsWindow : Window
{
    public SettingsWindow(AppHost host)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        void Match() => Native.MatchTitleBar(this);
        Themes.Changed += Match;
        Closed += (_, _) => Themes.Changed -= Match;
        AddPage("General", "\uE713", new GeneralPage(host));
        AddPage("Theme", "\uE790", new ThemePage(host));
        AddPage("Pop-ups", "\uE8BD", new PopUpsPage(host));
        AddPage("Focus modes", "\uE708", new FocusPage(host));
        AddPage("People and rules", "\uE716", new RulesPage(host));
        AddPage("Alerts", "\uEA8F", new AlertsPage(host));
        AddPage("Widgets", "\uF246", new WidgetsPage(host));
        AddPage("History", "\uE81C", new HistoryPage(host));
        AddPage("Hidden", "\uED1A", new HiddenPage(host));
        AddPage("Linked chats", "\uE71B", new LinksPage(host));
    }

    public void GoTo(string page) => Tabs.SelectedItem = Tabs.Items.OfType<TabItem>().First(t => (string)t.Header == page);

    private void AddPage(string title, string icon, UIElement page)
    {
        var heading = new TextBlock { Text = title };
        heading.SetResourceReference(StyleProperty, "PageTitle");
        var tab = new TabItem
        {
            Header = title, Tag = icon,
            Content = new ScrollViewer
            {
                Content = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch, Children = { heading, page } },
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(28, 24, 32, 36), Focusable = false
            }
        };
        tab.SetResourceReference(StyleProperty, "PageListItem");
        Tabs.Items.Add(tab);
    }
}
