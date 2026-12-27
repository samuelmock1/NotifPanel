using System.Globalization;
using System.Text;
using NotifPanel.Core;

namespace NotifPanel.Tests;

public class WidgetTests
{
    private readonly TestClock _clock = new();
    private readonly AppSettings _settings = new();

    [Theory]
    [InlineData("timer 10 minutes", 10)]
    [InlineData("set a timer for 1 hour 30 minutes", 90)]
    [InlineData("10 minute timer", 10)]
    [InlineData("start a 45-minute timer", 45)]
    [InlineData("Timer 5", 5)]
    [InlineData("timer for half an hour", 30)]
    [InlineData("timer", 0)]
    [InlineData("timer 30 seconds", 0)]
    [InlineData("timer 0", 0)]
    [InlineData("timer 3 days", 0)]
    public void Understands_timers(string text, int minutes)
    {
        var c = Commands.Parse(text, [], _settings.Modes);
        Assert.Equal((minutes > 0 ? CommandKind.Timer : CommandKind.Unknown, minutes), (c.Kind, c.Minutes));
    }

    [Fact]
    public void Other_commands_still_work()
    {
        Assert.Equal(CommandKind.StopTimer, Commands.Parse("cancel the timer", [], _settings.Modes).Kind);
        Assert.Equal(CommandKind.Mute, Commands.Parse("mute Samuel for 10 minutes", [], _settings.Modes).Kind);
        Assert.Equal(CommandKind.Mode, Commands.Parse("study mode", [], _settings.Modes).Kind);
    }

    [Fact]
    public void Timer_finishes_once_and_can_be_cancelled()
    {
        var timer = new Countdown(_settings, _clock);
        timer.Start(90);
        Assert.Equal("1:30:00 left", timer.Label);
        Assert.Null(timer.TakeFinished());
        _clock.Now = _clock.Now.AddMinutes(90);
        Assert.Contains("1 hour 30 minutes", timer.TakeFinished()!.Text);
        Assert.Null(timer.TakeFinished());
        timer.Start(5);
        timer.Stop();
        _clock.Now = _clock.Now.AddMinutes(5);
        Assert.Null(timer.TakeFinished());
    }

    [Fact]
    public void Timer_card_shows_in_every_mode()
    {
        _settings.ActiveModeId = "study";
        var timer = new Countdown(_settings, _clock);
        timer.Start(1);
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.True(Filters.Decide(timer.TakeFinished()!, _settings).Shown);
    }

    [Fact]
    public void Weather_is_off_until_switched_on() => Assert.False(_settings.Weather);

    [Fact]
    public void Reads_places_and_weather()
    {
        var places = Weather.ReadPlaces("""{"results":[{"name":"London","latitude":51.50853,"longitude":-0.12574,"country":"United Kingdom","admin1":"England"},{"name":"Singapore","latitude":1.2,"longitude":103.8,"country":"Singapore"}]}""");
        Assert.Equal(["London, England, United Kingdom", "Singapore"], places.Select(p => p.Name));
        Assert.Empty(Weather.ReadPlaces("""{"generationtime_ms":0.3}"""));

        const string json = """{"current":{"temperature_2m":12.5,"weather_code":3,"is_day":0},"daily":{"temperature_2m_max":[13.0],"temperature_2m_min":[-0.4],"precipitation_probability_max":[RAIN]}}""";
        var now = Weather.Read(json.Replace("RAIN", "100"), false);
        Assert.Equal(("13°C Cloudy", "0° to 13°  ·  rain 100%"), (now.Line, now.Details));
        Assert.Equal("0° to 13°", Weather.Read(json.Replace("RAIN", "null"), true).Details);
    }

    [Fact]
    public void Addresses_are_right_in_every_language_and_send_little()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // Writes 51,5 instead of 51.5.
            Assert.Contains("latitude=51.51&longitude=-0.13&", Weather.Address(new Place { Latitude = 51.50853, Longitude = -0.12574 }, false).Query);
        }
        finally { CultureInfo.CurrentCulture = before; }
        Assert.Contains("name=S%C3%A3o%20Paulo%26x&", Weather.SearchAddress(" São Paulo&x ").AbsoluteUri);
    }

    [Fact]
    public void Reads_music_from_the_iphone()
    {
        byte[] Update(byte entity, byte item, string text) => [entity, item, 0, .. Encoding.UTF8.GetBytes(text)];
        Assert.Equal((MusicItem.Title, "Café"), Ancs.ReadMusic(Update(2, 2, "Café")));
        Assert.Equal((MusicItem.Playing, "1,1.0,12.3"), Ancs.ReadMusic(Update(0, 1, "1,1.0,12.3")));
        Assert.Null(Ancs.ReadMusic(Update(1, 0, "x")));
        Assert.Null(Ancs.ReadMusic([2, 2]));
    }
}
