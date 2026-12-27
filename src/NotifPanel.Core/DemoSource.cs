namespace NotifPanel.Core;

/// <summary>Makes up realistic notifications so everything can be tried without a phone.</summary>
public sealed class DemoSource(TimeSpan interval, TimeProvider? clock = null) : INotificationSource
{
    // App, title, text. In group chats the title is the chat and the sender is in the text.
    private static readonly (string App, string Title, string Text)[] Script =
    [
        ("Messages", "Mum", "Are you coming for dinner on Sunday?"),
        ("Instagram", "Weekend plans with Negative Dogs", "Anish: who's driving on Saturday?"),
        ("Discord", "Eli (#general, Game Night)", "anyone on tonight? need one more"),
        ("Messages", "Karl Ye", "Running 10 min late, sorry!"),
        ("Instagram", "Weekend plans with Negative Dogs", "Priya: I can take 3 people"),
        ("Instagram", "anish.w", "sent you a reel"),
        ("WhatsApp", "Study Group", "Liam: did anyone finish question 4?"),
        ("Messages", "Dad", "Call me when you get a minute"),
        ("Instagram", "Weekend plans with Negative Dogs", "Anish: also bring snacks 🍕"),
        ("Gmail", "Your parcel is on its way", "Estimated delivery: tomorrow before 1pm"),
        ("Discord", "Tom", "check the clip I just posted"),
        ("Messages", "Family", "Mum: photo from today 📷"),
        ("Instagram", "priya_k", "haha yes exactly"),
        ("WhatsApp", "Study Group", "Sofia: library at 3?"),
        ("Messages", "+44 7700 900123", "Your demo code is 123456. Don't share it."),
        ("Calendar", "Dentist", "Tomorrow at 09:30"),
        ("Instagram", "Flat 12", "Karl: whose turn is it to do the bins"),
        ("Messages", "Karl Ye", "Here! Which table?"),
    ];

    private const int BacklogCount = 8;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private ITimer? _timer;
    private int _next;

    public event Action<Notice>? Arrived;
    public event Action<string?>? ProblemChanged;

    public void Start()
    {
        ProblemChanged?.Invoke(null);
        for (var i = 0; i < BacklogCount; i++)
            Send(_clock.GetLocalNow().AddMinutes(-3 * (BacklogCount - i)), backlog: true);
        _timer = _clock.CreateTimer(_ => SendOne(), null, interval, interval);
    }

    public void SendOne() => Send(_clock.GetLocalNow(), backlog: false);

    private void Send(DateTimeOffset time, bool backlog)
    {
        (string App, string Title, string Text) line;
        lock (_lock) line = Script[_next++ % Script.Length];
        Arrived?.Invoke(new Notice
        {
            Key = "demo-" + Guid.NewGuid().ToString("N"),
            SourceApp = "Phone Link", App = line.App, Title = line.Title, Text = line.Text,
            Parts = [line.App, line.Title, line.Text], Time = time, IsBacklog = backlog, IsDemo = true
        });
    }

    public void Remove(Notice notice) { }
    public void Dispose() => _timer?.Dispose();
}
