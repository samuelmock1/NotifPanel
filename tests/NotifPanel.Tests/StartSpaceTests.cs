using NotifPanel.Core;

namespace NotifPanel.Tests;

public class StartSpaceTests
{
    // The panel's window is 400 wide with a 12 margin, so 376 can be seen.
    private static (Box Panel, PanelEdge Side) Beside(Box work, Box? start, PanelEdge usual) => StartSpace.Beside(work, start, 400, 12, 8, usual);
    private static readonly Box Screen = new(0, 0, 1920, 1032);

    [Fact]
    public void Sits_right_beside_start_and_is_as_tall()
    {
        // Measured on a real PC, with Phone Link's panel showing.
        var (panel, side) = Beside(Screen, new(403, 155, 1517, 1019), PanelEdge.Right);
        Assert.Equal((PanelEdge.Right, new Box(1513, 143, 1913, 1031)), (side, panel));
        Assert.Equal(1517 + 8, panel.Left + 12);
        (panel, side) = Beside(Screen, new(403, 155, 1517, 1019), PanelEdge.Left);
        Assert.Equal((PanelEdge.Left, 403 - 8), (side, panel.Right - 12));
    }

    [Fact]
    public void Start_and_the_panel_are_centred_together()
    {
        var start = new Box(544, 155, 1376, 1019); // Measured on a real PC, without Phone Link's part.
        foreach (var usual in new[] { PanelEdge.Right, PanelEdge.Left })
        {
            var moved = start.Shift(StartSpace.Aside(Screen, start, 400, 12, 8, usual));
            var (panel, side) = Beside(Screen, moved, usual);
            Assert.Equal(usual, side);
            Assert.Equal(1920, Math.Min(moved.Left, panel.Left + 12) + Math.Max(moved.Right, panel.Right - 12)); // As much space on both sides.
        }
        Assert.Equal(0, StartSpace.Aside(Screen, new(12, 155, 844, 1019), 400, 12, 8, PanelEdge.Right)); // Icons on the left.
        Assert.Equal(0, StartSpace.Aside(new(0, 0, 1200, 1032), new(184, 155, 1016, 1019), 400, 12, 8, PanelEdge.Right)); // No room.
    }

    [Theory]
    [InlineData(1920, 530, 1740, PanelEdge.Right, PanelEdge.Left)] // Something takes the right.
    [InlineData(1920, 0, 860, PanelEdge.Left, PanelEdge.Right)] // Taskbar icons, and so Start, on the left.
    [InlineData(1366, 250, 1116, PanelEdge.Right, PanelEdge.Right)] // Too small for either: the usual side.
    [InlineData(1366, 300, 1250, PanelEdge.Right, PanelEdge.Left)] // Too small, but one is better.
    public void Finds_the_free_side_and_stays_on_the_screen(int width, int left, int right, PanelEdge usual, PanelEdge expected)
    {
        var (panel, side) = Beside(new(0, 0, width, 1032), new(left, 155, right, 1019), usual);
        Assert.Equal(expected, side);
        Assert.True(panel.Left >= -12 && panel.Right <= width + 12);
        Assert.Equal(400, panel.Width);
    }

    [Fact]
    public void Works_on_a_monitor_left_of_the_main_one() =>
        Assert.Equal(-500 + 8 - 12, Beside(new(-1920, 0, 0, 1032), new(-1400, 155, -500, 1019), PanelEdge.Right).Panel.Left);

    [Fact]
    public void Uses_the_edge_of_the_screen_if_start_is_unknown_or_elsewhere()
    {
        var edge = (new Box(1520, 0, 1920, 1032), PanelEdge.Right);
        Assert.Equal(edge, Beside(Screen, null, PanelEdge.Right));
        Assert.Equal(edge, Beside(Screen, new(-1390, 155, -530, 1019), PanelEdge.Right));
    }
}
