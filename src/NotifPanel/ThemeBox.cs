using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotifPanel;

public enum BoxKind { Round, Cut, Hexagon, Fold, Folder, Slant }

/// <summary>A border that can also have cut corners, a folded corner and so on, for the themes.</summary>
public sealed class ThemeBox : Border
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(BoxKind), typeof(ThemeBox),
        new FrameworkPropertyMetadata(BoxKind.Round, FrameworkPropertyMetadataOptions.AffectsRender));
    public BoxKind Kind { get => (BoxKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>The size of the tab on a folder.</summary>
    public const double TabWidth = 215, TabHeight = 26;

    protected override void OnRender(DrawingContext draw)
    {
        if (Kind == BoxKind.Round) { base.OnRender(draw); return; }
        double line = BorderThickness.Left, w = ActualWidth - line, h = ActualHeight - line, o = line / 2;
        if (w <= 0 || h <= 0) return;
        var c = Math.Min(CornerRadius.TopLeft, Math.Min(w, h) / 2);
        Point[] points = Kind switch
        {
            BoxKind.Cut => [new(0, 0), new(w - c, 0), new(w, c), new(w, h), new(c, h), new(0, h - c)],
            BoxKind.Hexagon => [new(w * .25, h * .03), new(w * .75, h * .03), new(w, h / 2), new(w * .75, h * .97), new(w * .25, h * .97), new(0, h / 2)],
            BoxKind.Fold => [new(0, 0), new(w - Fold, 0), new(w, Fold), new(w, h), new(0, h)],
            BoxKind.Folder => [new(0, 4), new(4, 0), new(TabWidth - 10, 0), new(TabWidth, TabHeight), new(w, TabHeight), new(w, h), new(0, h)],
            _ => [new(8, 0), new(w, 0), new(w - 8, h), new(0, h)]
        };
        var pen = line > 0 && BorderBrush != null ? new Pen(BorderBrush, line) : null;
        // The back of a folder shows beside its tab, so buttons there aren't left floating.
        if (Kind == BoxKind.Folder) draw.DrawRoundedRectangle(BorderBrush, null, new Rect(0, 0, ActualWidth, ActualHeight), 4, 4);
        draw.DrawGeometry(Background, pen, Shape(points, o));
        if (Kind == BoxKind.Fold) draw.DrawGeometry(BorderBrush, pen, Shape([new(w - Fold, 0), new(w, Fold), new(w - Fold, Fold)], o));
    }

    private const double Fold = 14;

    private static StreamGeometry Shape(Point[] points, double offset)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new(points[0].X + offset, points[0].Y + offset), true, true);
            foreach (var p in points[1..]) g.LineTo(new(p.X + offset, p.Y + offset), true, false);
        }
        shape.Freeze();
        return shape;
    }
}
