namespace NotifPanel.Core;

/// <summary>A place on the screen, in real pixels.</summary>
public readonly record struct Box(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>Where the Start menu was last time on one monitor, so the panel can open beside it without waiting.</summary>
public sealed class StartPlace
{
    public string Monitor { get; set; } = "";
    public Box Box { get; set; }
}

/// <summary>Start menus differ in size and place from PC to PC, so this works out where the panel goes each time.</summary>
public static class StartSpace
{
    /// <summary>How far to move Start sideways, so that it and the panel together are in the middle, as with Phone Link's part.</summary>
    /// <returns>0 if Start isn't in the middle by itself, or there isn't room.</returns>
    public static int Aside(Box work, Box start, int width, int margin, int gap, PanelEdge usual)
    {
        var added = width - 2 * margin + gap;
        var offCentre = Math.Abs(start.Left + start.Right - work.Left - work.Right) / 2;
        if (offCentre > work.Width / 50 || start.Width + added > work.Width) return 0;
        return usual == PanelEdge.Right ? -added / 2 : added / 2;
    }

    public static Box Shift(this Box box, int by) => box with { Left = box.Left + by, Right = box.Right + by };

    /// <summary>
    /// Right beside the Start menu and as tall as it, on the usual side if there is room, or else the side with more.
    /// </summary>
    /// <param name="work">The monitor, without the taskbar.</param>
    /// <param name="start">The open Start menu, or null if it couldn't be measured.</param>
    /// <param name="width">The panel's window, including the see-through margin around it.</param>
    /// <param name="gap">Between Start and the visible panel.</param>
    public static (Box Panel, PanelEdge Side) Beside(Box work, Box? start, int width, int margin, int gap, PanelEdge usual)
    {
        Box AtEdge(PanelEdge side, int top, int bottom) =>
            side == PanelEdge.Left ? new(work.Left, top, work.Left + width, bottom) : new(work.Right - width, top, work.Right, bottom);

        if (start is not { } s || s.Right <= work.Left || s.Left >= work.Right || s.Bottom <= work.Top || s.Top >= work.Bottom)
            return (AtEdge(usual, work.Top, work.Bottom), usual);
        int left = s.Left - work.Left, right = work.Right - s.Right, needed = width - 2 * margin + gap;
        var side = (usual == PanelEdge.Left ? left : right) >= needed || left == right ? usual : left > right ? PanelEdge.Left : PanelEdge.Right;
        int top = Math.Max(work.Top, s.Top - margin), bottom = Math.Min(work.Bottom, s.Bottom + margin);
        if ((side == PanelEdge.Left ? left : right) < needed) return (AtEdge(side, top, bottom), side); // Start covers part of it.
        var x = side == PanelEdge.Left ? s.Left - gap - width + margin : s.Right + gap - margin;
        return (new(x, top, x + width, bottom), side);
    }
}
