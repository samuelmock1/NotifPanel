using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>The first-time guide: pairing the iPhone and letting it share its notifications.</summary>
public partial class WelcomeWindow : Window
{
    private readonly AppHost _host;
    private readonly DispatcherTimer _timer;
    private DateTime? _since;

    public WelcomeWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 20); // It scrolls on small screens.
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        var s = host.Settings;
        Ways.Text = $"Press {s.Hotkey}, or click the small bell near the clock. It may be behind the ^ arrow.";
        (Clock.IsChecked, WithStart.IsChecked, StartUp.IsChecked) = (s.ReplaceClock, s.OpenWithStart, s.StartWithWindows);
        if (IsReal) _since = DateTime.Now;
        _timer = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => ShowState(), Dispatcher);
        Closed += (_, _) => { _timer.Stop(); _code?.TrySetResult(false); };
        ShowState();
    }

    private bool IsReal => _host.Settings is { Source: SourceKind.Windows, IPhoneDirect: true };

    private void ShowState()
    {
        ConnectButton.Visibility = IsReal ? Visibility.Collapsed : Visibility.Visible;
        State.Text = !IsReal ? "Until then, the panel shows made-up messages so you can look around."
            : _host.IPhoneConnected ? "Connected. New notifications will show up in the panel."
            : _host.PanelVm.Problem is { Length: > 0 } problem ? problem : "Looking for your iPhone…";
        Fix.Visibility = _pairing || IsReal && !_host.IPhoneConnected && _host.PanelVm.Problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_host.IPhoneConnected && !_pairing) FixState.Visibility = Visibility.Collapsed;
        Help.Visibility = IsReal && !_host.IPhoneConnected && DateTime.Now - _since > TimeSpan.FromSeconds(45) ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Connect(object sender, RoutedEventArgs e)
    {
        (_host.Settings.Source, _host.Settings.IPhoneDirect) = (SourceKind.Windows, true);
        _since = DateTime.Now;
        _host.Apply();
        ShowState();
        // For this PC's own notifications. The iPhone's arrive without it.
        try { await WindowsSource.AskForAccessAsync(); } catch (Exception) { }
    }

    /// <summary>For pictures: the guide while it asks about the code.</summary>
    internal void TestFix()
    {
        _pairing = true;
        ConnectButton.Visibility = Visibility.Collapsed;
        (State.Text, FixButton.IsEnabled) = (PhoneTroubles.Text(PhoneTrouble.SoundOnly), false);
        (FixState.Text, FixState.Visibility) = ("Does your iPhone show 123456? Accept it there too.", Visibility.Visible);
        Fix.Visibility = CodeQuestion.Visibility = Visibility.Visible;
        FixButton.BringIntoView();
        _timer.Stop();
    }

    private bool _pairing;
    private TaskCompletionSource<bool>? _code;

    private async void FinishPairing(object sender, RoutedEventArgs e)
    {
        if (_host.IsTest) return;
        (_pairing, FixButton.IsEnabled) = (true, false);
        void Tell(string text) => Dispatcher.BeginInvoke(() => (FixState.Text, FixState.Visibility) = (text, Visibility.Visible));
        try
        {
            var (done, text) = await Task.Run(() => IPhonePairing.RunAsync(Tell, code => Dispatcher.InvokeAsync(() =>
            {
                Tell($"Does your iPhone show {code}? Accept it there too.");
                CodeQuestion.Visibility = Visibility.Visible;
                return (_code = new()).Task;
            }).Task.Unwrap()));
            Tell(text);
            if (done) _host.ReconnectPhone();
        }
        catch (Exception problem) { Tell($"Pairing didn't work (error 0x{problem.HResult:X8}). Turn Bluetooth off and on, on both, and try again."); }
        CodeQuestion.Visibility = Visibility.Collapsed;
        (_pairing, FixButton.IsEnabled) = (false, true);
    }

    private void SameCode(object sender, RoutedEventArgs e) => Answer(true);
    private void OtherCode(object sender, RoutedEventArgs e) => Answer(false);
    private void Answer(bool same) { CodeQuestion.Visibility = Visibility.Collapsed; _code?.TrySetResult(same); }

    private async void AskForReplies(object sender, RoutedEventArgs e)
    {
        AskButton.IsEnabled = false;
        (ReplyState.Text, ReplyState.Visibility) = ("Asking…", Visibility.Visible);
        // Away from the window, so a slow Bluetooth step can't freeze it, and never longer than 45 seconds.
        try { ReplyState.Text = _host.IsTest ? "" : await Task.Run(IPhoneTexts.AskAsync).WaitAsync(TimeSpan.FromSeconds(45)); }
        catch (TimeoutException) { ReplyState.Text = "Your iPhone didn't answer. Keep it close and unlocked, then ask again."; }
        AskButton.IsEnabled = true;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        var s = _host.Settings;
        (s.ReplaceClock, s.OpenWithStart, s.StartWithWindows) = (Clock.IsChecked == true, WithStart.IsChecked == true, StartUp.IsChecked == true);
        _host.Apply();
    }

    private void OpenBluetooth(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
    private void Finish(object sender, RoutedEventArgs e) { Close(); _host.ShowPanel(); }
}
