using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PictureThemeTests
{
    [Theory]
    [InlineData("a", "a,b,c,d")]
    [InlineData("d", "a,b,c,d")]
    [InlineData("f", "a,b,c,f")]
    [InlineData("gone", "a,b,c,d")]
    public void Only_a_few_modes_fit_but_the_one_that_is_on_always_shows(string on, string shown)
    {
        var modes = "abcdef".Select(c => new FocusMode { Id = c.ToString() }).ToList();
        Assert.Equal(shown, string.Join(",", FocusMode.Few(modes, on, 4)));
        Assert.Equal("a,b", string.Join(",", FocusMode.Few(modes.Take(2).ToList(), "b", 4)));
    }

    [Fact]
    public void What_is_left_of_a_mute_goes_from_one_to_nothing()
    {
        var settings = new AppSettings();
        var mute = new MuteTimer(settings);
        Assert.Equal(0, mute.Part(15));
        mute.MuteFor(15);
        Assert.Equal(1, mute.Part(15), 2);
        Assert.Equal(0.5, mute.Part(30), 2);
        Assert.Equal(1, mute.Part(5));
    }

    [Fact]
    public void Four_themes_have_a_picture() =>
        Assert.Equal(["clocktower", "lotus", "wisteria", "sakura"], Theme.BuiltIn.Where(t => Theme.HasPicture(t.Shape)).Select(t => t.Id));
}
