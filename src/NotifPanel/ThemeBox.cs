using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotifPanel;

public enum BoxKind { Round, Cut, Hexagon, Fold, Folder, Slant, Step, Ribbon, Twig, Soft, Lines }

/// <summary>A border that can also have cut corners, a folded corner and so on, for the themes.</summary>
public sealed class ThemeBox : Border
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(BoxKind), typeof(ThemeBox),
        new FrameworkPropertyMetadata(BoxKind.Round, FrameworkPropertyMetadataOptions.AffectsRender));
    public BoxKind Kind { get => (BoxKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>Pointed at, or reached with the keyboard. Everything inside a box that watches for it knows, so buttons can appear.</summary>
    public static readonly DependencyProperty LitProperty = DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(ThemeBox),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetLit(DependencyObject on) => (bool)on.GetValue(LitProperty);
    public static void SetLit(DependencyObject on, bool value) => on.SetValue(LitProperty, value);

    /// <summary>Watch the mouse, and light up after this many milliseconds. Below 0: don't.</summary>
    public static readonly DependencyProperty LitAfterProperty = DependencyProperty.RegisterAttached("LitAfter", typeof(int), typeof(ThemeBox), new PropertyMetadata(-1));
    public static int GetLitAfter(DependencyObject on) => (int)on.GetValue(LitAfterProperty);
    public static void SetLitAfter(DependencyObject on, int value) => on.SetValue(LitAfterProperty, value);
    private System.Windows.Threading.DispatcherTimer? _soon;

    protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e) { base.OnMouseEnter(e); Watch(); }
    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { base.OnMouseLeave(e); Watch(); }

    internal void Watch()
    {
        var after = GetLitAfter(this);
        _soon?.Stop();
        if (after < 0) { if (GetLit(this) && ReadLocalValue(LitProperty) != DependencyProperty.UnsetValue) ClearValue(LitProperty); return; }
        // A click also gives a button the keyboard; only the Tab key should keep the buttons in view.
        var byKeys = KeyFocus.GetWithin(this);
        if (!IsMouseOver && !byKeys) { SetLit(this, false); return; }
        if (after == 0 || byKeys) { SetLit(this, true); return; }
        if (_soon == null)
        {
            _soon = new();
            _soon.Tick += (_, _) => { _soon.Stop(); if (IsMouseOver) SetLit(this, true); };
        }
        _soon.Interval = TimeSpan.FromMilliseconds(after);
        _soon.Start();
    }

    /// <summary>How wide the place is that this box stands in the middle of.</summary>
    private double _around;

    protected override Size MeasureOverride(Size room)
    {
        if (Kind == BoxKind.Lines && _around != room.Width) { _around = room.Width; InvalidateVisual(); } // Its lines reach to the sides.
        return base.MeasureOverride(room);
    }

    /// <summary>The top edge of a step, and how deep a ribbon is cut.</summary>
    private const double Edge = 9, Cut = 22;

    /// <summary>The size of the tab on a folder.</summary>
    public const double TabWidth = 215, TabHeight = 26;

    protected override void OnRender(DrawingContext draw)
    {
        if (Kind == BoxKind.Round) { base.OnRender(draw); return; }
        if (Kind is BoxKind.Twig or BoxKind.Soft or BoxKind.Lines) { DrawMore(draw); return; }
        double line = BorderThickness.Left, w = ActualWidth - line, h = ActualHeight - line, o = line / 2;
        if (w <= 0 || h <= 0) return;
        if (Kind == BoxKind.Step)
        {
            draw.DrawRectangle(Background, null, new(0, Edge, ActualWidth, Math.Max(0, ActualHeight - Edge)));
            draw.DrawGeometry(BorderBrush, null, Shape([new(8, 0), new(ActualWidth - 8, 0), new(ActualWidth, Edge), new(0, Edge)], 0));
            return;
        }
        var c = Math.Min(CornerRadius.TopLeft, Math.Min(w, h) / 2);
        Point[] points = Kind switch
        {
            BoxKind.Cut => [new(0, 0), new(w - c, 0), new(w, c), new(w, h), new(c, h), new(0, h - c)],
            BoxKind.Hexagon => [new(w * .25, h * .03), new(w * .75, h * .03), new(w, h / 2), new(w * .75, h * .97), new(w * .25, h * .97), new(0, h / 2)],
            BoxKind.Fold => [new(0, 0), new(w - Fold, 0), new(w, Fold), new(w, h), new(0, h)],
            BoxKind.Ribbon => [new(0, 0), new(w, 0), new(w - Cut, h / 2), new(w, h), new(0, h)],
            BoxKind.Folder => [new(0, 4), new(4, 0), new(TabWidth - 10, 0), new(TabWidth, TabHeight), new(w, TabHeight), new(w, h), new(0, h)],
            _ => [new(8, 0), new(w, 0), new(w - 8, h), new(0, h)]
        };
        var pen = line > 0 && BorderBrush != null ? new Pen(BorderBrush, line) : null;
        // The back of a folder shows beside its tab, so buttons there aren't left floating.
        if (Kind == BoxKind.Folder) draw.DrawRoundedRectangle(BorderBrush, null, new Rect(0, 0, ActualWidth, ActualHeight), 4, 4);
        draw.DrawGeometry(Background, pen, Shape(points, o));
        if (Kind == BoxKind.Fold) draw.DrawGeometry(BorderBrush, pen, Shape([new(w - Fold, 0), new(w, Fold), new(w - Fold, Fold)], o));
    }

    private void DrawMore(DrawingContext draw)
    {
        if (Kind == BoxKind.Twig)
        {
            draw.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight)); // So the mouse doesn't leave between a card and its buttons.
            if (BorderBrush == null) return;
            var twig = new StreamGeometry();
            using (var g = twig.Open())
            {
                g.BeginFigure(new(StemView.InList, 31), false, false);
                g.BezierTo(new(StemView.InList + 12, 31), new(Padding.Left - 14, 24), new(Padding.Left, 22), true, true);
            }
            twig.Freeze();
            draw.DrawGeometry(null, new Pen(BorderBrush, 1.6), twig);
            return;
        }
        if (Kind == BoxKind.Lines)
        {
            var side = double.IsFinite(_around) ? (_around - ActualWidth) / 2 : 0;
            if (side < 20 || BorderBrush == null) return;
            foreach (var x in new[] { -side + 4, ActualWidth + 8 }) draw.DrawRectangle(BorderBrush, null, new(x, Math.Round(ActualHeight / 2), side - 12, 1));
            return;
        }
        // A soft shadow made of a few faint shapes: a real one for every card would be slow, and blurs the words.
        var r = CornerRadius.TopLeft;
        for (var i = 6; i >= 1; i--) draw.DrawRoundedRectangle(Shadow, null, new(-i, 2.5 - i, ActualWidth + 2 * i, ActualHeight + 2 * i), r + i, r + i);
        base.OnRender(draw);
    }

    private static readonly Brush Shadow = Faint();
    private static Brush Faint() { var b = new SolidColorBrush(Color.FromArgb(7, 40, 20, 90)); b.Freeze(); return b; }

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
