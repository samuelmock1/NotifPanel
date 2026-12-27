using System.Windows;
using System.Windows.Automation;

namespace NotifPanel;

/// <summary>Asks for one line of text.</summary>
public partial class InputDialog : Window
{
    private readonly Func<string, string?> _check;

    private InputDialog(string title, string question, string value, Func<string, string?> check)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        _check = check;
        Title = title;
        Question.Text = question;
        AutomationProperties.SetName(Answer, question);
        Answer.Text = value;
        Loaded += (_, _) => { Activate(); Answer.Focus(); Answer.SelectAll(); };
    }

    /// <param name="check">Returns what's wrong with the answer, or null if it's fine.</param>
    /// <returns>The answer, or null if cancelled.</returns>
    public static string? Ask(string title, string question, string value, Func<string, string?> check)
    {
        var dialog = new InputDialog(title, question, value, check);
        return dialog.ShowDialog() == true ? dialog.Answer.Text.Trim() : null;
    }

    private void Accept(object sender, RoutedEventArgs e)
    {
        var problem = _check(Answer.Text.Trim());
        if (problem == null) DialogResult = true;
        else Error.Text = problem;
    }
}
