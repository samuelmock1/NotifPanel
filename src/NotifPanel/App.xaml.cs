using System.IO;
using System.Windows;

namespace NotifPanel;

public partial class App : Application
{
    private readonly nint _inFrontBefore = Native.GetForegroundWindow();
    internal static Task<int>? KeyboardGivenBack { get; private set; }
    private Mutex? _single;
    private EventWaitHandle? _wake;
    private AppHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        KeyFocus.Watch();
        // Not on this thread, which is busy while starting.
        KeyboardGivenBack = Task.Run(() => Native.GiveKeyboardBackAsync(_inFrontBefore));
        // Options for testing: --data <folder> uses separate settings; --snapshots <folder> saves pictures and exits.
        string? Option(string name)
        {
            var i = Array.IndexOf(e.Args, name);
            return i >= 0 && i + 1 < e.Args.Length ? e.Args[i + 1] : null;
        }
        var testData = Option("--data");
        var folder = testData ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotifPanel");

        if (testData == null)
        {
            // Only one copy at a time; starting it again just opens the first.
            _single = new Mutex(true, "NotifPanel.Single", out var first);
            _wake = new EventWaitHandle(false, EventResetMode.AutoReset, "NotifPanel.Wake");
            if (!first)
            {
                _wake.Set();
                Shutdown();
                return;
            }
            ThreadPool.RegisterWaitForSingleObject(_wake,
                (_, _) => Dispatcher.BeginInvoke(() => _host?.OpenByHand()), null, Timeout.Infinite, false);
        }

        // Keep running after an unexpected error, and note where it happened. The message itself is left out,
        // in case it quotes a notification.
        DispatcherUnhandledException += (_, error) =>
        {
            error.Handled = true;
            try
            {
                Directory.CreateDirectory(folder);
                var log = Path.Combine(folder, "errors.log");
                if (File.Exists(log) && new FileInfo(log).Length > 200_000) File.Delete(log);
                File.AppendAllText(log, $"{DateTime.Now:s} {error.Exception.GetType().Name}\n{error.Exception.StackTrace}\n\n");
            }
            catch (IOException) { }
            if (_host == null) Shutdown(1); // It never got going, so don't stay behind unseen.
        };

        // The full test presses keys and opens windows, so it only runs when nobody has touched the PC for 10 minutes.
        var snapshots = Option("--snapshots");
        var quiet = snapshots != null && (e.Args.Contains("--quiet") || Native.IdleMilliseconds() < 600_000);
        _host = new AppHost(folder, isTest: testData != null, quiet);
        _host.Start();
        if (snapshots != null) _ = Snapshots.RunAsync(_host, snapshots, int.TryParse(Option("--instagram"), out var part) ? part : null, e.Args.Contains("--themes"), e.Args.Contains("--popups"), e.Args.Contains("--readme"), int.TryParse(Option("--memory"), out var cards) ? cards : null);
        // Started by hand: open it so there is something to see. Started by Windows: stay in the tray.
        else if (_host.IsFirstTime) _host.OpenGuide();
        else if (!e.Args.Contains(Autostart.Option)) _host.OpenByHand();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
