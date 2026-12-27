using System.Windows;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Creates or changes one rule, showing straight away what it would hide.</summary>
public partial class RuleEditor : Window
{
    private readonly AppHost _host;
    private readonly FilterRule _original;
    private readonly bool _ready;

    public RuleEditor(AppHost host, FilterRule rule)
    {
        _host = host;
        _original = rule;
        InitializeComponent();
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        AppBox.ItemsSource = host.Center.AppsSeen;
        FieldBox.SelectedIndex = (int)rule.Field;
        MatchBox.SelectedIndex = (int)rule.Match;
        ValueBox.Text = rule.Value;
        AppBox.Text = rule.App;
        ChatBox.Text = rule.Chat;
        _ready = true;
        ShowPreview();
        Loaded += (_, _) => { if (host.Quiet) return; Activate(); ValueBox.Focus(); };
    }

    /// <summary>Opens the editor; saves the rule if the user presses Save.</summary>
    public static void Open(AppHost host, FilterRule rule)
    {
        var editor = new RuleEditor(host, rule);
        if (editor.ShowDialog() != true) return;
        var edited = editor.Read();
        var rules = host.Settings.Rules;
        var index = rules.FindIndex(r => r.Id == rule.Id);
        if (index >= 0) rules[index] = edited;
        else rules.Add(edited);
        host.Apply();
    }

    private FilterRule Read() => new()
    {
        Id = _original.Id, Enabled = _original.Enabled, Field = (RuleField)FieldBox.SelectedIndex,
        Match = (RuleMatch)MatchBox.SelectedIndex, Value = ValueBox.Text.Trim(), App = AppBox.Text.Trim(), Chat = ChatBox.Text.Trim()
    };

    private void Edited(object sender, RoutedEventArgs e) { if (_ready) ShowPreview(); }

    private void ShowPreview()
    {
        var rule = Read();
        var problem = rule.Problem();
        SaveButton.IsEnabled = problem == null;
        Summary.Text = problem ?? rule.Describe();
        var all = _host.Center.All;
        var hits = all.Where(rule.Matches).ToList();
        Preview.Text = problem != null ? "" :
            $"This matches {hits.Count} of the {all.Count} notifications here now." +
            string.Concat(hits.Take(5).Select(n => $"\n•  {n.App}: {n.Title} – {Short(n.Text)}")) + (hits.Count > 5 ? "\n…" : "");
    }

    private static string Short(string text)
    {
        text = text.ReplaceLineEndings(" ");
        return text.Length > 60 ? text[..60] + "…" : text;
    }

    private void SaveRule(object sender, RoutedEventArgs e) => DialogResult = true;
}
