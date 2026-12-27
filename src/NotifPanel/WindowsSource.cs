using System.IO;
using NotifPanel.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace NotifPanel;

/// <summary>
/// Reads real notifications from every app. Windows' "something changed" event doesn't work for apps
/// without a package (see DECISIONS.md), so this asks for the current list every 1.5 seconds.
/// </summary>
public sealed class WindowsSource(Func<IReadOnlyList<string>> phoneApps, bool skipPhoneLink = false) : INotificationSource
{
    public const string NoAccess = "Windows hasn't allowed this app to read notifications yet.";
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(1.5);
    private readonly CancellationTokenSource _stop = new();
    private Dictionary<string, string> _seen = [];
    private bool _firstRead = true;
    private readonly HashSet<string> _iconsTried = [];

    public event Action<Notice>? Arrived;
    public event Action<string?>? ProblemChanged;

    public void Start() => _ = Task.Run(PollAsync);

    /// <summary>Shows Windows' permission prompt if needed. Call from the UI thread, after a click.</summary>
    public static async Task<bool> AskForAccessAsync() =>
        await UserNotificationListener.Current.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed;

    private async Task PollAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var listener = UserNotificationListener.Current;
                if (listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed)
                {
                    Read(await listener.GetNotificationsAsync(NotificationKinds.Toast));
                    ProblemChanged?.Invoke(null);
                }
                else ProblemChanged?.Invoke(NoAccess);
            }
            catch (Exception e)
            {
                ProblemChanged?.Invoke($"Couldn't read Windows notifications (error 0x{e.HResult:X8}). Trying again…");
            }
            try { await Task.Delay(PollEvery, _stop.Token); } catch (OperationCanceledException) { }
        }
    }

    private void Read(IReadOnlyList<UserNotification> current)
    {
        var seen = new Dictionary<string, string>();
        foreach (var n in current.OrderBy(n => n.CreationTime))
        {
            Notice? notice;
            try { notice = Convert(n); }
            catch { continue; } // One odd notification must not stop the others; it is retried next time.
            if (skipPhoneLink && NoticeParser.IsPhoneLink(notice.SourceApp)) continue; // Would show everything twice.
            LearnIcon(n, notice);
            var content = string.Join("\u001f", notice.Parts);
            seen[notice.Key] = content;
            // New, or an existing one whose text changed.
            if ((!_seen.TryGetValue(notice.Key, out var before) || before != content) && !_stop.IsCancellationRequested)
                Arrived?.Invoke(notice);
        }
        _seen = seen;
        _firstRead = false;
    }

    /// <summary>Ask Windows once for the icon of a program on this PC.</summary>
    private void LearnIcon(UserNotification n, Notice notice)
    {
        if (NoticeParser.IsPhoneLink(notice.SourceApp) || !_iconsTried.Add(notice.App)) return;
        try
        {
            using var logo = n.AppInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64)).OpenReadAsync().AsTask().GetAwaiter().GetResult();
            using var stream = logo.AsStreamForRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            AppIcons.Learn(notice.App, copy);
        }
        catch { /* Some programs have none; they get a letter instead. */ }
    }

    private Notice Convert(UserNotification n)
    {
        string source;
        // Some desktop programs have no app details, and asking for them throws.
        try { source = n.AppInfo.DisplayInfo.DisplayName; } catch { source = ""; }
        if (string.IsNullOrWhiteSpace(source)) source = "Unknown app";

        var parts = n.Notification.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?
            .GetTextElements().Select(t => t.Text ?? "").ToList() ?? [];
        var (app, title, text) = NoticeParser.Parse(source, parts, phoneApps());
        var id = "";
        try { id = n.AppInfo.AppUserModelId ?? ""; } catch { /* Not every program has one. */ }
        return new Notice
        {
            AppId = id,
            Key = $"win-{n.Id}-{n.CreationTime.UtcTicks}", WindowsId = n.Id,
            SourceApp = source, App = app, Title = title, Text = text, Parts = parts,
            Time = n.CreationTime.ToLocalTime(), IsBacklog = _firstRead
        };
    }

    public void Remove(Notice notice)
    {
        try { UserNotificationListener.Current.RemoveNotification(notice.WindowsId); }
        catch { /* Already gone from Windows. */ }
    }

    public void Dispose() => _stop.Cancel();
}
