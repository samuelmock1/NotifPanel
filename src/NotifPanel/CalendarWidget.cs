using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Shows what's next in Google Calendar, from the private links pasted in the settings. Only goes online while switched
/// on, only to Google, and only to read. Events are held in memory; links are saved encrypted.
/// </summary>
public sealed class CalendarWidget
{
    private const int MostShown = 4;
    private static readonly HttpClient Web = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 30_000_000 };
    private readonly AppHost _host;
    private readonly JsonFile<CalendarLinks> _file;
    private readonly CalendarLinks _links;
    private readonly Dictionary<string, List<AgendaItem>> _items = [];
    private long _next;
    private bool _busy;
    private string _problem = "";

    public CalendarWidget(AppHost host)
    {
        _host = host;
        _file = new(Path.Combine(host.DataFolder, "calendars.dat"),
            b => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser), b => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser));
        _links = _file.Load();
    }

    public IReadOnlyList<CalendarLink> Links => _links.Links;

    /// <summary>Tries a link and remembers it if it works.</summary>
    /// <returns>What went wrong, or null.</returns>
    public async Task<string?> AddAsync(string url)
    {
        url = url.Trim();
        if (Agenda.LinkProblem(url) is { } wrong) return wrong;
        if (_links.Links.Exists(l => l.Url == url)) return "That calendar is already here.";
        try
        {
            var (name, items) = await ReadAsync(url);
            _links.Links.Add(new() { Name = name, Url = url });
            _items[url] = items;
            _file.Save(_links);
            Show();
            return null;
        }
        catch (Exception e) when (IsExpected(e)) { return Explain(e); }
    }

    public void Remove(CalendarLink link)
    {
        _links.Links.Remove(link);
        _items.Remove(link.Url);
        if (_links.Links.Count == 0) _file.Delete(); else _file.Save(_links);
        _problem = "";
        Show();
    }

    /// <summary>Call every few seconds. Asks Google again at most every 15 minutes, or 5 after a failure.</summary>
    public async Task RefreshAsync()
    {
        if (_host.IsTest) return;
        Show();
        if (!_host.Settings.Calendar || _busy || _links.Links.Count == 0 || (Environment.TickCount64 < _next && _links.Links.TrueForAll(l => _items.ContainsKey(l.Url) || _problem.Length > 0))) return;
        _busy = true;
        var problem = "";
        try
        {
            foreach (var link in _links.Links.ToList())
                try
                {
                    var (_, items) = await ReadAsync(link.Url);
                    if (_links.Links.Contains(link)) _items[link.Url] = items;
                }
                catch (Exception e) when (IsExpected(e)) { problem = $"{link.Name}: {Explain(e)}"; }
        }
        finally { _busy = false; }
        _problem = problem;
        _next = Environment.TickCount64 + (problem.Length > 0 ? 5 : 15) * 60_000;
        Show();
    }

    private void Show()
    {
        var on = _host.Settings.Calendar && _links.Links.Count > 0;
        var next = on ? Agenda.Next(_items.Values.SelectMany(i => i), DateTimeOffset.Now, MostShown).Select(i => new AgendaVm(i.When, i.Title)).ToList() : [];
        _host.PanelVm.ShowAgenda(next, !on ? "" : _problem.Length > 0 ? _problem : next.Count == 0 && _items.Count > 0 ? "Nothing in your calendar today or tomorrow." : "");
    }

    /// <summary>Reading a long calendar can take a moment, so not on the window's thread.</summary>
    internal static Task<(string Name, List<AgendaItem> Items)> ReadAsync(string url) => Task.Run(async () =>
        Agenda.Read(await Web.GetStringAsync(url), DateTimeOffset.Now, TimeZoneInfo.Local));

    private static bool IsExpected(Exception e) => e is not (OutOfMemoryException or NullReferenceException);

    /// <summary>Never includes the link.</summary>
    private static string Explain(Exception e) => e switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized } => "Google doesn't recognise the link any more. Copy it again in Settings, Widgets.",
        HttpRequestException or TaskCanceledException => "Google Calendar couldn't be reached.",
        _ => "This calendar couldn't be read."
    };
}
