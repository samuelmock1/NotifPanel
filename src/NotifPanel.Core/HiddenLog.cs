namespace NotifPanel.Core;

public sealed class HiddenEntry
{
    public string Key { get; set; } = "";
    public string App { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTimeOffset Time { get; set; }
    public string Reason { get; set; } = "";
    public string RuleId { get; set; } = "";
}

/// <summary>The contents of hidden.dat (encrypted), which holds the text of hidden notifications.</summary>
public sealed class HiddenData
{
    /// <summary>Anything older was cleared by the user and mustn't come back.</summary>
    public DateTimeOffset ClearedAt { get; set; }
    public List<HiddenEntry> Entries { get; set; } = [];
}

/// <summary>Remembers what was hidden and why, up to a limit, newest first.</summary>
public sealed class HiddenLog(AppSettings settings, JsonFile<HiddenData>? file = null, TimeProvider? clock = null)
{
    public const int MostAllowed = 1000;
    private readonly HiddenData _data = file?.Load() ?? new HiddenData();

    public IReadOnlyList<HiddenEntry> Entries => _data.Entries;

    /// <summary>Record everything hidden right now. Already listed ones only get their reason updated.</summary>
    public void Record(IEnumerable<(Notice Notice, Decision Decision)> hidden)
    {
        var changed = false;
        foreach (var (n, why) in hidden)
        {
            if (n.Time <= _data.ClearedAt) continue;
            var entry = _data.Entries.Find(e => e.Key == n.Key);
            if (entry == null) _data.Entries.Add(entry = new HiddenEntry { Key = n.Key, Time = n.Time });
            else if (entry.Reason == why.Reason && entry.Text == n.Text && entry.Title == n.Title) continue;
            (entry.App, entry.Title, entry.Text, entry.Reason, entry.RuleId) = (n.App, n.Title, n.Text, why.Reason, why.RuleId);
            changed = true;
        }
        var limit = Math.Clamp(settings.HiddenLimit, 0, MostAllowed);
        if (!changed && _data.Entries.Count <= limit) return;
        var before = _data.Entries.Count;
        _data.Entries = _data.Entries.OrderByDescending(e => e.Time).Take(limit).ToList();
        if (changed || before != _data.Entries.Count) file?.Save(_data);
    }

    public void Clear()
    {
        _data.Entries.Clear();
        _data.ClearedAt = (clock ?? TimeProvider.System).GetUtcNow();
        file?.Save(_data);
    }
}
