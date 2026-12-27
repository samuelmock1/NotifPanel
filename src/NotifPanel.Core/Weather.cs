using System.Globalization;
using System.Text.Json;

namespace NotifPanel.Core;

/// <summary>A town chosen for the weather.</summary>
public sealed class Place
{
    public string Name { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public sealed record WeatherNow(string Picture, string Words, int Now, int Low, int High, int? Rain, string Unit)
{
    public string Line => $"{Now}{Unit} {Words}";
    public string Details => $"{Low}° to {High}°{(Rain is { } r ? $"  ·  rain {r}%" : "")}";
}

/// <summary>Writes the questions for Open-Meteo's free weather service and reads its answers. Doesn't go online itself.</summary>
public static class Weather
{
    public const string Site = "https://open-meteo.com/";

    public static Uri SearchAddress(string town) => new($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(town.Trim())}&count=6&language=en&format=json");

    /// <summary>Only the town's own position is sent, rounded to about a kilometre.</summary>
    public static Uri Address(Place p, bool fahrenheit) => new(string.Create(CultureInfo.InvariantCulture,
        $"https://api.open-meteo.com/v1/forecast?latitude={p.Latitude:0.00}&longitude={p.Longitude:0.00}&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=1{(fahrenheit ? "&temperature_unit=fahrenheit" : "")}"));

    public static List<Place> ReadPlaces(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results)) return [];
        return results.EnumerateArray().Select(r => new Place
        {
            Name = string.Join(", ", new[] { "name", "admin1", "country" }.Select(k => r.TryGetProperty(k, out var v) ? v.GetString() : null).Where(s => !string.IsNullOrEmpty(s)).Distinct()),
            Latitude = r.GetProperty("latitude").GetDouble(), Longitude = r.GetProperty("longitude").GetDouble()
        }).ToList();
    }

    public static WeatherNow Read(string json, bool fahrenheit)
    {
        using var doc = JsonDocument.Parse(json);
        var now = doc.RootElement.GetProperty("current");
        var day = doc.RootElement.GetProperty("daily");
        static int Whole(JsonElement e) => (int)Math.Round(e.GetDouble(), MidpointRounding.AwayFromZero);
        var rain = day.GetProperty("precipitation_probability_max")[0];
        var (picture, words) = Describe(now.GetProperty("weather_code").GetInt32(), now.GetProperty("is_day").GetInt32() == 1);
        return new(picture, words, Whole(now.GetProperty("temperature_2m")), Whole(day.GetProperty("temperature_2m_min")[0]), Whole(day.GetProperty("temperature_2m_max")[0]),
            rain.ValueKind == JsonValueKind.Number ? Whole(rain) : null, fahrenheit ? "°F" : "°C");
    }

    /// <summary>The standard weather code numbers (WMO) in plain words.</summary>
    public static (string Picture, string Words) Describe(int code, bool day) => code switch
    {
        0 => day ? ("☀️", "Sunny") : ("🌙", "Clear"),
        1 => day ? ("🌤️", "Mostly sunny") : ("🌙", "Mostly clear"),
        2 => ("⛅", "Partly cloudy"),
        3 => ("☁️", "Cloudy"),
        45 or 48 => ("🌫️", "Foggy"),
        >= 51 and <= 57 => ("🌦️", "Drizzle"),
        >= 61 and <= 67 => ("🌧️", "Rain"),
        (>= 71 and <= 77) or 85 or 86 => ("🌨️", "Snow"),
        >= 80 and <= 82 => ("🌧️", "Showers"),
        >= 95 => ("⛈️", "Thunderstorm"),
        _ => ("🌡️", "")
    };
}
