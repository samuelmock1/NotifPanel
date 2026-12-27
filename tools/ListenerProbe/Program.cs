using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

// Tiny test: can an app WITHOUT an installer package use the notification listener?
// It never calls RequestAccessAsync, so it never shows a prompt, and it prints only counts.
static void Try(string name, Func<object?> f)
{
    try { Console.WriteLine($"{name}: {f()}"); }
    catch (Exception e) { Console.WriteLine($"{name}: FAILED {e.GetType().Name} 0x{e.HResult:X8} {e.Message}"); }
}

Try("Package identity", () => Windows.ApplicationModel.Package.Current.Id.FullName);
Try("GetAccessStatus", () => UserNotificationListener.Current.GetAccessStatus());
Try("Read notifications (count only)", () => UserNotificationListener.Current
    .GetNotificationsAsync(NotificationKinds.Toast).AsTask().GetAwaiter().GetResult().Count);
Try("Subscribe to NotificationChanged", () =>
{
    UserNotificationListener.Current.NotificationChanged += (_, _) => { };
    return "ok";
});

// Then try the app's real source end to end. The script send-test-toast.ps1 sends the toast it looks for.
if (args is ["--source", var marker])
{
    int backlog = 0, fresh = 0, unnamed = 0, untitled = 0;
    using var source = new NotifPanel.WindowsSource(() => NotifPanel.Core.NoticeParser.DefaultPhoneApps);
    source.ProblemChanged += p => { if (p != null) Console.WriteLine("Problem: " + p); };
    source.Arrived += n =>
    {
        if (n.IsBacklog) backlog++; else fresh++;
        if (n.SourceApp == "Unknown app") unnamed++;
        if (n.Title == "") untitled++;
        if (n.Title != marker) return; // Only our own test toast is ever printed.
        Console.WriteLine($"Test toast arrived: app='{n.SourceApp}' text='{n.Text}' after {(DateTimeOffset.Now - n.Time).TotalSeconds:0.0}s");
        source.Remove(n);
    };
    source.Start();
    Console.WriteLine("Listening");
    await Task.Delay(12000);
    Console.WriteLine($"backlog={backlog} new={fresh} withoutAppName={unnamed} withoutTitle={untitled}");
}

// Try the direct iPhone connection. Prints app names and text lengths only, never the text.
if (args is ["--iphone", var minutes])
{
    using var phone = new NotifPanel.IPhoneSource();
    phone.ProblemChanged += p => Console.WriteLine($"{DateTime.Now:HH:mm:ss} " + (p ?? "Connected to the iPhone"));
    phone.Arrived += n => Console.WriteLine($"{DateTime.Now:HH:mm:ss} ARRIVED {n.App}: title {n.Title.Length}, subtitle {n.Subtitle.Length}, " +
        $"message {n.Text.Length} letters, nameBeforeColon={NotifPanel.Core.People.InText(n) != null}, old={n.IsBacklog}");
    phone.Start();
    await Task.Delay(TimeSpan.FromMinutes(double.Parse(minutes)));
    Console.WriteLine($"Ended: events={phone.EventCount} failed={phone.FailedCount}");
}
