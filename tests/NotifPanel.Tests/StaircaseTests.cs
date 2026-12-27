using NotifPanel.Core;

namespace NotifPanel.Tests;

public class StaircaseTests
{
    [Theory]
    [InlineData(0, 228)]
    [InlineData(1, 250)]
    [InlineData(4, 316)]
    [InlineData(5, 338)]
    [InlineData(6, 338)]
    [InlineData(200, 338)]
    [InlineData(-1, 228)]
    public void Each_step_is_wider_up_to_the_full_width(int step, double width) => Assert.Equal(width, Staircase.WidthOf(step));
}
