namespace NotifPanel.Core;

/// <summary>Several sources used as one.</summary>
public sealed class CombinedSource : INotificationSource
{
    private readonly INotificationSource[] _sources;
    private readonly string?[] _problems;

    public event Action<Notice>? Arrived;
    public event Action<string?>? ProblemChanged;

    public CombinedSource(params INotificationSource[] sources)
    {
        _sources = sources;
        _problems = new string?[sources.Length];
        for (var i = 0; i < sources.Length; i++)
        {
            var index = i;
            sources[i].Arrived += n => Arrived?.Invoke(n);
            sources[i].ProblemChanged += p =>
            {
                string all;
                lock (_problems)
                {
                    _problems[index] = p;
                    all = string.Join("\n", _problems.Where(x => !string.IsNullOrEmpty(x)));
                }
                ProblemChanged?.Invoke(all.Length > 0 ? all : null);
            };
        }
    }

    public void Start() { foreach (var s in _sources) s.Start(); }
    public void Remove(Notice notice) { foreach (var s in _sources) s.Remove(notice); }
    public void Dispose() { foreach (var s in _sources) s.Dispose(); }
}
