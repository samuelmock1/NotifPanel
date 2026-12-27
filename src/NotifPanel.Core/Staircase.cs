namespace NotifPanel.Core;

/// <summary>Midnight Clocktower: each message is a step, wider than the one above it.</summary>
public static class Staircase
{
    public const double First = 228, Wider = 22, Widest = 338;
    public static double WidthOf(int step) => Math.Min(Widest, First + Wider * Math.Max(0, step));
}
