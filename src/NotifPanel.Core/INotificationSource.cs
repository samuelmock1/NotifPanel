namespace NotifPanel.Core;

/// <summary>Where notifications come from. Events may be raised on any thread.</summary>
public interface INotificationSource : IDisposable
{
    event Action<Notice>? Arrived;

    /// <summary>Raised with a plain-words problem, or null when everything is fine.</summary>
    event Action<string?>? ProblemChanged;

    void Start();

    /// <summary>Also remove it where it came from (Windows' notification centre).</summary>
    void Remove(Notice notice);
}
