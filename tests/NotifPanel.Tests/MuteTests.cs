using NotifPanel.Core;

namespace NotifPanel.Tests;

public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

public class MuteTests
{
    private readonly TestClock _clock = new();
    private readonly AppSettings _settings = new();
    private MuteTimer Mute => new(_settings, _clock);

    [Fact]
    public void Runs_out_by_itself()
    {
        Assert.False(Mute.IsMuted);
        Mute.MuteFor(15);
        Assert.Equal("15:00 left", Mute.Label);
        _clock.Now = _clock.Now.AddMinutes(14).AddSeconds(28);
        Assert.Equal("0:32 left", Mute.Label);
        _clock.Now = _clock.Now.AddSeconds(32);
        Assert.False(Mute.IsMuted);
        Assert.Equal("", Mute.Label);
    }

    [Fact]
    public void Can_be_restarted_and_cancelled()
    {
        Mute.MuteFor(60);
        Mute.MuteFor(15);
        Assert.Equal(TimeSpan.FromMinutes(15), Mute.Remaining);
        Mute.MuteFor(125);
        Assert.Equal("2:05:00 left", Mute.Label);
        Mute.Unmute();
        Assert.False(Mute.IsMuted);
    }

    [Theory]
    [InlineData(-5, 1)]
    [InlineData(int.MaxValue, MuteTimer.MaxMinutes)]
    public void Silly_values_are_limited(int minutes, int expected)
    {
        Mute.MuteFor(minutes);
        Assert.Equal(expected, Mute.Remaining.TotalMinutes);
    }

    [Fact]
    public void Survives_a_restart()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "s.json");
        Mute.MuteFor(30);
        new JsonFile<AppSettings>(path).Save(_settings);
        Assert.Equal("30:00 left", new MuteTimer(new JsonFile<AppSettings>(path).Load(), _clock).Label);
    }
}
