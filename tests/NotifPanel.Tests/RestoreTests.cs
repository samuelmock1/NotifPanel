using NotifPanel.Core;

namespace NotifPanel.Tests;

public class RestoreTests
{
    private static Notice N(string key, string source = NoticeParser.IPhone, int hoursAgo = 1) =>
        new() { Key = key, SourceApp = source, App = "Messages", Title = "Mum", Text = "Hi", Time = DateTimeOffset.UtcNow.AddHours(-hoursAgo) };

    [Fact]
    public void Brings_back_recent_iPhone_ones_that_were_not_dismissed()
    {
        var center = new NoticeCenter(new AppSettings());
        var popped = 0;
        foreach (var n in new[] { N("kept"), N("dismissed"), N("old", hoursAgo: 30), N("pc", "Discord") }) center.Add(n);
        center.Dismiss([center.All.First(n => n.Key == "dismissed")]);
        center.Reset();
        center.PopUp += _ => popped++;
        Assert.Equal(1, center.Restore());
        Assert.Equal(["kept"], center.Visible.Select(n => n.Key));
        Assert.Equal(0, popped);
        Assert.Equal(0, center.Restore()); // Never twice.
    }

    [Fact]
    public void Pinned_ones_stay_whatever_their_age_until_unpinned_or_dismissed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "np-pin-" + Guid.NewGuid());
        var (state, history) = (new JsonFile<AppState>(Path.Combine(folder, "s.json")), new JsonFile<HistoryData>(Path.Combine(folder, "h.json")));
        var center = new NoticeCenter(new AppSettings(), state, historyFile: history);
        foreach (var n in new[] { N("old", "Discord", 90), N("unpinned", "Discord", 90), N("dismissed", "Discord", 90) }) { center.Add(n); center.SetPinned(n, true); }
        center.SetPinned(N("unpinned"), false);
        center.Dismiss([N("dismissed")]);
        center.SaveHistory();
        // Started again.
        center = new NoticeCenter(new AppSettings(), state, historyFile: history);
        Assert.Equal(1, center.Restore());
        Assert.Equal("old", center.Visible.Single().Key);
        Assert.True(center.IsPinned(center.Visible[0]));
        for (var i = 0; i < NoticeCenter.MaxItems + 5; i++) center.Add(N($"n{i}"));
        Assert.Contains(center.All, n => n.Key == "old"); // A full panel drops others first.
        Directory.Delete(folder, true);
    }

    [Fact]
    public void Cleared_history_stays_away()
    {
        var center = new NoticeCenter(new AppSettings());
        center.Add(N("kept"));
        center.ClearHistory();
        center.Reset();
        Assert.Equal(0, center.Restore());
    }
}
