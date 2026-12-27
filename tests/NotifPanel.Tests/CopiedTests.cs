using NotifPanel.Core;

namespace NotifPanel.Tests;

public class CopiedTests
{
    [Fact]
    public void Keeps_the_newest_few_without_repeats()
    {
        var copied = new CopiedTexts();
        foreach (var t in new[] { "a", "b", "c", "d", "e", "f" }) Assert.True(copied.Add(t));
        Assert.False(copied.Add("f"));
        Assert.False(copied.Add("  "));
        Assert.False(copied.Add(null));
        Assert.False(copied.Add(new string('x', CopiedTexts.MostLetters + 1)));
        Assert.True(copied.Add("c"));
        Assert.Equal(["c", "f", "e", "d", "b"], copied.Texts);
        copied.Clear();
        Assert.Empty(copied.Texts);
    }
}
