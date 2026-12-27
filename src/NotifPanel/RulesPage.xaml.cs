using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

public partial class RulesPage : StackPanel
{
    private sealed record Row(FilterRule Rule)
    {
        public bool Enabled { get => Rule.Enabled; set => Rule.Enabled = value; }
        public string Description => Rule.Describe();
    }

    private readonly AppHost _host;

    public RulesPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Loaded += (_, _) => ShowRules();
        IsVisibleChanged += (_, _) => { if (!VipBox.IsKeyboardFocused) VipBox.Text = string.Join("\n", _host.Settings.Vips); };
    }

    private void VipsEdited(object sender, TextChangedEventArgs e)
    {
        if (!VipBox.IsKeyboardFocused) return; // Filled in by the page, not typed.
        _host.Settings.Vips = VipBox.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        _host.ApplySoon();
    }

    private void ShowRules()
    {
        RuleList.ItemsSource = _host.Settings.Rules.Select(r => new Row(r)).ToList();
        Empty.Visibility = _host.Settings.Rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static FilterRule Rule(object sender) => ((Row)((FrameworkElement)sender).DataContext).Rule;

    private void NewRule(object sender, RoutedEventArgs e) { RuleEditor.Open(_host, new FilterRule()); ShowRules(); }
    private void EditRule(object sender, RoutedEventArgs e) { RuleEditor.Open(_host, Rule(sender)); ShowRules(); }
    private void RuleSwitched(object sender, RoutedEventArgs e) => _host.Apply();

    private void DeleteRule(object sender, RoutedEventArgs e)
    {
        _host.Settings.Rules.Remove(Rule(sender));
        _host.Apply();
        ShowRules();
    }
}
