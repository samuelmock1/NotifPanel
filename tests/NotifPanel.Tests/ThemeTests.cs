using NotifPanel.Core;

namespace NotifPanel.Tests;

public class ThemeTests
{
    public static TheoryData<string> Ids => new(Theme.BuiltIn.Select(t => t.Id));

    [Theory, MemberData(nameof(Ids))]
    public void Every_theme_has_every_colour_and_can_be_read(string id)
    {
        var theme = Theme.Find(id, []);
        Assert.Equal(id, theme.Id);
        foreach (var (key, _) in Theme.ColourNames) Assert.NotNull(Contrast.Read(theme.Colours[key]));
        foreach (var font in new[] { theme.HeadFont, theme.BodyFont, theme.LabelFont }) Assert.Contains(font, Theme.Fonts);
        // Known and left alone: today's faint grey on a card under the mouse is 4.4 to 1.
        Assert.Equal(id == "default" ? ["App names and times on cards under the mouse"] : [], theme.HardToRead());
    }

    [Fact]
    public void Contrast_follows_the_standard()
    {
        Assert.Equal(21, Contrast.Ratio("#000000", "#FFFFFFFF"), 1);
        Assert.Equal(4.54, Contrast.Ratio("#767676", "#FFFFFF"), 2);
    }

    [Fact]
    public void A_copy_can_change_without_changing_the_original()
    {
        var copy = Theme.Default.Copy("mine", "Mine");
        copy.Colours["TextMain"] = "#2D2D2D";
        Assert.Equal("#FFFFFF", Theme.Default.Colours["TextMain"]);
        Assert.Contains("Names and headings on cards", copy.HardToRead());
        copy.Colours["TextMain"] = "nonsense";
        Assert.Equal("#FFFFFF", copy.Colour("TextMain"));
        Assert.Same(copy, Theme.Find("mine", [copy]));
        Assert.Same(Theme.Default, Theme.Find("deleted", []));
    }
}
