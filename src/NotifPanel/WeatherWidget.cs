using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// The only part of the app that goes online by itself, and only while the weather is switched on. It sends the town
/// typed in the settings (or its position) to Open-Meteo, and nothing else.
/// </summary>
public sealed class WeatherWidget(AppHost host)
{
    private static readonly HttpClient Web = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 200_000 };
    private static readonly bool Fahrenheit = !RegionInfo.CurrentRegion.IsMetric && RegionInfo.CurrentRegion.TwoLetterISORegionName == "US";
    private long _next, _read;
    private string _shownFor = "";
    private bool _busy;

    public static async Task<List<Place>> FindAsync(string town) => Weather.ReadPlaces(await Web.GetStringAsync(Weather.SearchAddress(town)));
    internal static async Task<WeatherNow> ReadAsync(Place place) => Weather.Read(await Web.GetStringAsync(Weather.Address(place, Fahrenheit)), Fahrenheit);

    /// <summary>Call every few seconds. Asks again at most every 30 minutes, or 5 after a failure.</summary>
    public async Task RefreshAsync()
    {
        var place = host.Settings.Weather ? host.Settings.WeatherPlace : null;
        if (place == null) { (host.PanelVm.Weather, _shownFor) = (null, ""); return; }
        if (_busy || host.IsTest || (_shownFor == place.Name && Environment.TickCount64 < _next)) return;
        if (_shownFor != place.Name) host.PanelVm.Weather = null;
        (_busy, _shownFor) = (true, place.Name);
        try
        {
            var now = await ReadAsync(place);
            if (host.Settings.Weather && host.Settings.WeatherPlace?.Name == place.Name) host.PanelVm.Weather = new(now, place.Name);
            _read = Environment.TickCount64;
            _next = _read + 30 * 60_000;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Weather from up to two hours ago is still useful, e.g. just after the PC wakes up. Older would mislead.
            if (Environment.TickCount64 - _read > 2 * 60 * 60_000) host.PanelVm.Weather = null;
            _next = Environment.TickCount64 + 5 * 60_000;
        }
        finally { _busy = false; }
    }
}
