using NotifPanel.Core;

namespace NotifPanel.Tests;

public class SameSongTests
{
    [Theory]
    [InlineData("Song", "Ann", "song ", "Ann, Ben", true)]
    [InlineData("Song", "Ann", "Song", "", true)]
    [InlineData("Song", "Ann", "Song", "Ben", false)]
    [InlineData("Song", "Ann", "Other", "Ann", false)]
    [InlineData("", "", "", "", false)]
    public void Knows_the_same_song(string a, string by, string b, string by2, bool same) => Assert.Equal(same, SameSong.Matches(a, by, b, by2));

    [Fact]
    public void Shows_one_song_once_and_two_songs_twice()
    {
        var clock = new TestClock();
        var same = new SameSong(clock);
        Assert.Equal((true, true), same.Choose(false, true, true));
        Assert.Equal((true, false), same.Choose(true, true, true));
        // Skipped: the phone still says the old song for a moment.
        clock.Now = clock.Now.AddSeconds(3);
        Assert.Equal((true, false), same.Choose(false, true, true));
        // Still different later, so they really are two songs.
        clock.Now = clock.Now.AddSeconds(6);
        Assert.Equal((true, true), same.Choose(false, true, true));
    }

    [Fact]
    public void Shows_whichever_is_playing()
    {
        var same = new SameSong(new TestClock());
        Assert.Equal((false, true), same.Choose(true, false, true));
        Assert.Equal((true, false), same.Choose(true, true, false));
        Assert.Equal((true, false), same.Choose(true, false, false));
        Assert.Equal((true, true), same.Choose(false, false, true));
    }
}
