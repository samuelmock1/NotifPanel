using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotifPanel.Core;

namespace NotifPanel;

public partial class GeneralPage : StackPanel
{
    private readonly AppHost _host;
    private readonly bool _ready;

    public GeneralPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        var s = host.Settings;
        UseDemo.IsChecked = s.Source == SourceKind.Demo;
        UseWindows.IsChecked = s.Source == SourceKind.Windows;
        AlsoRemove.IsChecked = s.AlsoRemoveFromWindows;
        FoldChats.IsChecked = s.FoldGroupChats;
        Direct.IsChecked = s.IPhoneDirect;
        HotkeyBox.Text = s.Hotkey;
        HotkeyStatus.Text = host.Hotkey.Status;
        MonitorBox.ItemsSource = Monitors.All();
        MonitorBox.SelectedValue = Monitors.Find(s.MonitorId).Id;
        LeftEdge.IsChecked = s.Edge == PanelEdge.Left;
        RightEdge.IsChecked = s.Edge == PanelEdge.Right;
        WithStart.IsChecked = s.OpenWithStart;
        (Centre.IsChecked, Centre.IsEnabled) = (s.CentreWithStart, s.OpenWithStart);
        Clock.IsChecked = s.ReplaceClock;
        ClickAway.IsChecked = s.CloseOnClickAway;
        AsWindow.IsChecked = s.OpensAsWindow;
        StartUp.IsChecked = s.StartWithWindows;
        ShowDemo();
        _ready = true;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var s = _host.Settings;
        s.Source = UseWindows.IsChecked == true ? SourceKind.Windows : SourceKind.Demo;
        s.AlsoRemoveFromWindows = AlsoRemove.IsChecked == true;
        s.FoldGroupChats = FoldChats.IsChecked == true;
        s.IPhoneDirect = Direct.IsChecked == true;
        s.MonitorId = MonitorBox.SelectedValue as string ?? "";
        s.Edge = LeftEdge.IsChecked == true ? PanelEdge.Left : PanelEdge.Right;
        s.OpenWithStart = WithStart.IsChecked == true;
        (s.CentreWithStart, Centre.IsEnabled) = (Centre.IsChecked == true, s.OpenWithStart);
        s.ReplaceClock = Clock.IsChecked == true;
        s.CloseOnClickAway = ClickAway.IsChecked == true;
        s.OpensAsWindow = AsWindow.IsChecked == true;
        s.StartWithWindows = StartUp.IsChecked == true;
        ShowDemo();
        _host.Apply();
    }

    private void ShowDemo() => DemoNow.Visibility = _host.Settings.Source == SourceKind.Demo ? Visibility.Visible : Visibility.Collapsed;

    private void ShowWindow(object sender, RoutedEventArgs e) => _host.ShowWindow();
    private void OpenGuide(object sender, RoutedEventArgs e) => _host.OpenGuide();

    private void ShowCredits(object sender, RoutedEventArgs e)
    {
        var window = new Window { Title = "Credits and licences", Width = 700, Height = 640, Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner };
        window.SetResourceReference(StyleProperty, "AppWindow");
        window.SourceInitialized += (_, _) => Native.MatchTitleBar(window);
        window.Content = new TextBox { Text = Credits(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(16) };
        window.Show();
    }

    /// <summary>They are inside the app, so they travel with it even as a single file.</summary>
    internal static string Credits() => string.Join("\n\n", new[] { "Credits.txt" }.Concat(
        new[] { "AlegreyaSans", "AtkinsonHyperlegible", "ChakraPetch", "Cinzel", "CormorantGaramond", "IBMPlexSans", "Inter", "JetBrainsMono", "Manrope", "Marcellus", "Nunito", "ShipporiMinchoB1", "SpaceGrotesk" }.Select(f => $"Fonts/{f}-OFL.txt")).Select(file =>
    {
        using var reader = new System.IO.StreamReader(Application.GetResourceStream(new Uri($"pack://application:,,,/{file}")).Stream);
        return reader.ReadToEnd();
    }));

    private void SendDemo(object sender, RoutedEventArgs e) => _host.SendDemo();

    private async void AskForAccess(object sender, RoutedEventArgs e)
    {
        AccessResult.Visibility = Visibility.Visible;
        try
        {
            AccessResult.Text = await WindowsSource.AskForAccessAsync()
                ? "Good: Windows allows NotifPanel to read notifications."
                : "Not allowed yet. Click “Open Windows' page”, then turn on “Notification access” and “Let apps access your notifications”.";
        }
        catch (Exception ex) { AccessResult.Text = "Windows couldn't answer: " + ex.Message; }
    }

    private void OpenPrivacyPage(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true });

    private void HotkeyFocused(object sender, RoutedEventArgs e)
    {
        _host.PauseHotkey();
        HotkeyBox.Text = "Press a key…";
    }

    private void HotkeyUnfocused(object sender, RoutedEventArgs e)
    {
        _host.Apply();
        HotkeyBox.Text = _host.Settings.Hotkey;
        HotkeyStatus.Text = _host.Hotkey.Status;
    }

    private void HotkeyPressed(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.Tab) return;
        e.Handled = true;
        var isPlain = (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0;
        var isSpecial = key is (>= Key.F1 and <= Key.F24) or Key.Pause or Key.Scroll or Key.Insert;
        if (key != Key.Escape && isPlain && !isSpecial)
        {
            HotkeyStatus.Text = "That key is needed for typing. Use a function key, or add Ctrl or Alt.";
            return;
        }
        if (key != Key.Escape) _host.Settings.Hotkey = new KeyCombo(Keyboard.Modifiers, key).ToString();
        Keyboard.ClearFocus();
    }
}
