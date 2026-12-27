using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotifPanel;

/// <summary>Something drawn for a picture theme. It uses the theme's decoration colour and never catches the mouse itself.</summary>
public abstract class Drawn : FrameworkElement
{
    private static FrameworkPropertyMetadata Redraw(object value) => new(value, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(Drawn), Redraw(Brushes.Gold));
    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    /// <summary>How much of a mute is left, from 1 to 0. Also 0 when nothing is muted.</summary>
    public static readonly DependencyProperty LeftOverProperty = DependencyProperty.Register(nameof(LeftOver), typeof(double), typeof(Drawn), Redraw(0d));
    public double LeftOver { get => (double)GetValue(LeftOverProperty); set => SetValue(LeftOverProperty, value); }

    protected Drawn()
    {
        IsHitTestVisible = false;
        SetResourceReference(InkProperty, "Line");
    }

    protected static SolidColorBrush Paint(string colour)
    {
        var brush = new SolidColorBrush(Themes.ToColour(colour));
        brush.Freeze();
        return brush;
    }

    protected static Pen Line(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (pen.CanFreeze) pen.Freeze();
        return pen;
    }

    protected static Geometry Path(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }
    /// <summary>Numbers for a path, always with a point.</summary>
    protected static string N(FormattableString path) => FormattableString.Invariant(path);
    /// <summary>A place on a circle. Angles run clockwise from the right.</summary>
    protected static Point On(Point centre, double radius, double angle) => new(centre.X + radius * Math.Cos(angle * Math.PI / 180), centre.Y + radius * Math.Sin(angle * Math.PI / 180));
}

/// <summary>Lotus: a round leaf with a notch. While muted, the notch opens wider as time runs out.</summary>
public sealed class LilyPad : Drawn
{
    public double Turn { get; init; }
    private static readonly Brush Leaf = Shade();
    private static readonly Pen Vein = Line(Paint("#40D8F0C8"), 0.8);

    private static Brush Shade()
    {
        var brush = new LinearGradientBrush(Themes.ToColour("#4E8F6A"), Themes.ToColour("#23563F"), 70);
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext draw)
    {
        var r = ActualWidth / 2 - 1;
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        var notch = LeftOver > 0 ? 26 + (1 - LeftOver) * 290 : 26;
        var (from, to) = (Turn + notch / 2, Turn + 360 - notch / 2);
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(On(middle, 3, Turn), true, true);
            g.LineTo(On(middle, r, from), true, true);
            g.ArcTo(On(middle, r, to), new(r, r), 0, to - from > 180, SweepDirection.Clockwise, true, true);
        }
        shape.Freeze();
        draw.DrawGeometry(Leaf, Line(Ink, 1.3), shape);
        for (var a = from + 26; a < to - 12; a += 42) draw.DrawLine(Vein, On(middle, 4, a), On(middle, r - 3, a));
    }
}

/// <summary>Lotus: the stem over the picture. It ends where the stem beside the messages starts.</summary>
public sealed class HeroStem(string path, double thickness) : Drawn
{
    protected override void OnRender(DrawingContext draw) => draw.DrawGeometry(null, Line(Ink, thickness), Path(path));
}

/// <summary>Lotus: the stem beside the messages, as long as there are messages.</summary>
public sealed class StemView : Drawn
{
    /// <summary>How far the stem is from the panel's edge, and from the edge of the list.</summary>
    public const double At = 24, InList = 10;
    private double _from, _to;

    public void Stretch(double from, double to)
    {
        if (_from == from && _to == to) return;
        (_from, _to) = (from, to);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext draw)
    {
        if (_to <= _from) return;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new(At, _from), false, false);
            for (var y = _from; y < _to; y += 130) g.BezierTo(new(At + 3, y + 43), new(At - 3, y + 87), new(At, y + 130), true, true);
        }
        shape.Freeze();
        draw.PushClip(new RectangleGeometry(new(0, _from - 2, At * 2, _to - _from + 2)));
        draw.DrawGeometry(null, Line(Ink, 2.4), shape);
        draw.Pop();
    }
}

/// <summary>Lotus: a flower that is further open for each next focus mode.</summary>
public sealed class LotusFlower : Drawn
{
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(nameof(Mode), typeof(string), typeof(LotusFlower), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Mode { get => (string)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(nameof(IsOn), typeof(bool), typeof(LotusFlower), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsOn { get => (bool)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private static readonly Brush Pink = Paint("#F6C7D8"), Closed = Paint("#D92A5A62");
    private static readonly Pen PinkEdge = Line(Paint("#FFFFFF"), 1.1), ClosedEdge = Line(Paint("#8FC2BD"), 1.1);

    protected override void OnRender(DrawingContext draw)
    {
        double[] angles = Mode switch { "off" => [0], "dnd" => [-24, 24], "gaming" => [-68, 68, -36, 36, 0], _ => [-42, 42, 0] };
        var foot = new Point(ActualWidth / 2, ActualHeight - 1);
        var h = ActualHeight - 3;
        var petal = Path(N($"M0,0 C{-h * .34},{-h * .3} {-h * .27},{-h * .74} 0,{-h} C{h * .27},{-h * .74} {h * .34},{-h * .3} 0,0 Z"));
        foreach (var a in angles)
        {
            draw.PushTransform(new TranslateTransform(foot.X, foot.Y));
            draw.PushTransform(new RotateTransform(a));
            draw.PushTransform(new ScaleTransform(1, 1 - Math.Abs(a) / 380));
            draw.DrawGeometry(IsOn ? Pink : Closed, IsOn ? PinkEdge : ClosedEdge, petal);
            draw.Pop(); draw.Pop(); draw.Pop();
        }
    }
}

/// <summary>Wisteria: a flower with five petals and a white middle.</summary>
public sealed class WisteriaFlower : Drawn
{
    private static readonly Brush Petal = Paint("#A08BE6");
    private static readonly Pen Edge = Line(Brushes.White, 1.3);

    protected override void OnRender(DrawingContext draw)
    {
        var (middle, s) = (new Point(ActualWidth / 2, ActualHeight / 2 + 1), ActualWidth / 54);
        for (var i = 0; i < 5; i++)
        {
            draw.PushTransform(new RotateTransform(i * 72, middle.X, middle.Y));
            draw.DrawEllipse(Petal, Edge, new(middle.X, middle.Y - 16 * s), 9.5 * s, 11.5 * s);
            draw.Pop();
        }
        draw.DrawEllipse(Brushes.White, null, middle, 13 * s, 13 * s);
    }
}

/// <summary>Wisteria: what a flower hangs from. While muted it loses petals as time runs out.</summary>
public sealed class WisteriaVine : Drawn
{
    private static readonly Brush[] Petals = [Paint("#A08BE6"), Paint("#7C62D0"), Paint("#B9A8F0")];
    private static readonly Pen Stalk = Line(Paint("#6A54B8"), 1);

    protected override void OnRender(DrawingContext draw)
    {
        var x = ActualWidth / 2;
        draw.DrawLine(Stalk, new(x, 0), new(x, ActualHeight));
        var count = Math.Max(1, (int)(ActualHeight / 9));
        var shown = LeftOver > 0 ? (int)Math.Ceiling(count * LeftOver) : count;
        for (var i = 0; i < shown; i++)
        {
            var side = i % 2 == 0 ? -1 : 1;
            var at = new Point(x + side * 4.5, 5 + i * 9);
            draw.PushTransform(new RotateTransform(side * 35, at.X, at.Y));
            draw.DrawEllipse(Petals[i % 3], null, at, 4.6, 3.1);
            draw.Pop();
        }
    }
}

/// <summary>Wisteria: the line the focus modes hang on.</summary>
public sealed class SaggingLine : Drawn
{
    protected override void OnRender(DrawingContext draw) =>
        draw.DrawGeometry(null, Line(Ink, 1.4), Path(N($"M0,2 Q{ActualWidth / 2},{ActualHeight * 2 - 2} {ActualWidth},2")));
}

/// <summary>Sakura: a cherry blossom with notched petals.</summary>
public sealed class CherryBlossom : Drawn
{
    public double Turn { get; init; }
    private static readonly Brush Petal = Paint("#FFD3E3");
    private static readonly Pen Edge = Line(Paint("#E98BB2"), 0.9);

    protected override void OnRender(DrawingContext draw)
    {
        var (middle, r) = (new Point(ActualWidth / 2, ActualHeight / 2), ActualWidth / 2 - 1);
        var petal = Path(N($"M0,{-r * .2} C{-r * .5},{-r * .42} {-r * .43},{-r * .86} {-r * .15},{-r} L0,{-r * .82} L{r * .15},{-r} C{r * .43},{-r * .86} {r * .5},{-r * .42} 0,{-r * .2} Z"));
        for (var i = 0; i < 5; i++)
        {
            draw.PushTransform(new TranslateTransform(middle.X, middle.Y));
            draw.PushTransform(new RotateTransform(Turn + i * 72));
            draw.DrawGeometry(Petal, Edge, petal);
            draw.Pop(); draw.Pop();
        }
        draw.DrawEllipse(Brushes.White, null, middle, r * .47, r * .47);
    }
}

/// <summary>Sakura: the branch the blossoms grow on.</summary>
public sealed class CherryBranch : Drawn
{
    private static readonly Brush Wood = Paint("#2B1322");

    protected override void OnRender(DrawingContext draw)
    {
        draw.DrawGeometry(null, Line(Wood, 7), Path("M380,10 C332,30 312,84 322,138 C330,180 338,216 334,264"));
        draw.DrawGeometry(null, Line(Wood, 6), Path("M334,262 C332,318 318,350 264,356"));
        draw.DrawGeometry(null, Line(Wood, 3.4), Path("M320,146 C304,152 288,148 271,143 M334,254 C318,264 304,262 290,256"));
    }
}

/// <summary>Sakura: the sticks of the fan, between the pivot and the ribs.</summary>
public sealed class FanSticks : Drawn
{
    protected override void OnRender(DrawingContext draw)
    {
        var pivot = new Point(Fan.Outer, Fan.Outer);
        for (var i = 0; i <= 8; i++) draw.DrawLine(Line(Ink, 1.2), pivot, On(pivot, Fan.Inner, Fan.From + i * Fan.Sweep / 8));
        draw.DrawEllipse(Ink, null, pivot, 5.5, 5.5);
    }
}

/// <summary>Sakura: puts the focus modes in a fan. Each gets the whole space and draws only its own rib.</summary>
public sealed class Fan : Panel
{
    public const double Inner = 52, Outer = 116, From = 196, Sweep = 146.5, Gap = 2.5;
    /// <summary>Which rib, and of how many.</summary>
    public static readonly DependencyProperty PlaceProperty = DependencyProperty.RegisterAttached("Place", typeof(Point), typeof(Fan),
        new FrameworkPropertyMetadata(new Point(0, 4), FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    protected override Size MeasureOverride(Size room)
    {
        foreach (UIElement child in Children) child.Measure(new(Outer * 2, Outer + 6));
        return new(Outer * 2, Outer + 6);
    }

    protected override Size ArrangeOverride(Size room)
    {
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].SetValue(PlaceProperty, new Point(i, Math.Max(4, Children.Count)));
            Children[i].Arrange(new(0, 0, Outer * 2, Outer + 6));
        }
        return room;
    }
}

/// <summary>Sakura: one rib of the fan, with a focus mode's name on it.</summary>
public sealed class FanRib : Drawn
{
    private static FrameworkPropertyMetadata Redraw(object value) => new(value, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(FanRib), Redraw(Brushes.Black));
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public static readonly DependencyProperty WordsProperty = DependencyProperty.Register(nameof(Words), typeof(string), typeof(FanRib), Redraw(""));
    public string Words { get => (string)GetValue(WordsProperty); set => SetValue(WordsProperty, value); }
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(Brush), typeof(FanRib), Redraw(Brushes.White));
    public Brush Text { get => (Brush)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register(nameof(Edge), typeof(double), typeof(FanRib), Redraw(1.4));
    public double Edge { get => (double)GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }

    public FanRib() => IsHitTestVisible = true; // Its shape is what can be clicked.

    protected override void OnRender(DrawingContext draw)
    {
        var place = (Point)GetValue(Fan.PlaceProperty);
        var each = (Fan.Sweep - (place.Y - 1) * Fan.Gap) / place.Y;
        var (from, pivot) = (Fan.From + place.X * (each + Fan.Gap), new Point(Fan.Outer, Fan.Outer));
        var to = from + each;
        var rib = new StreamGeometry();
        using (var g = rib.Open())
        {
            g.BeginFigure(On(pivot, Fan.Inner, from), true, true);
            g.LineTo(On(pivot, Fan.Outer, from), true, true);
            g.ArcTo(On(pivot, Fan.Outer, to), new(Fan.Outer, Fan.Outer), 0, false, SweepDirection.Clockwise, true, true);
            g.LineTo(On(pivot, Fan.Inner, to), true, true);
            g.ArcTo(On(pivot, Fan.Inner, from), new(Fan.Inner, Fan.Inner), 0, false, SweepDirection.Counterclockwise, true, true);
        }
        rib.Freeze();
        draw.DrawGeometry(Fill, Line(Ink, Edge), rib);
        var middle = (from + to) / 2;
        var font = new Typeface((FontFamily)GetValue(TextBlock.FontFamilyProperty), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var text = new FormattedText(Words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, place.Y > 4 ? 11 : 12.5, Text, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = 2 * 86 * Math.Sin(each * Math.PI / 360) - 3, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
        var at = On(pivot, 86, middle);
        draw.PushTransform(new RotateTransform(middle + 90, at.X, at.Y));
        draw.DrawText(text, new(at.X - text.MaxTextWidth / 2, at.Y - text.Height / 2));
        draw.Pop();
    }
}

/// <summary>Sakura: the branch that the paper slips hang from.</summary>
public sealed class SlipBranch : Drawn
{
    public SlipBranch() => SetResourceReference(InkProperty, "CardBorder");
    protected override void OnRender(DrawingContext draw)
    {
        var w = ActualWidth;
        draw.DrawGeometry(null, Line(Ink, 6), Path(N($"M-4,9 C{w * .3},2 {w * .55},14 {w * .75},7 C{w * .85},4 {w * .95},6 {w + 4},3")));
    }
}

/// <summary>Clocktower: a ring on the tower's clock that empties as the mute runs out.</summary>
public sealed class ClockRing : Drawn
{
    /// <summary>Pop-ups are off, with or without an end.</summary>
    public static readonly DependencyProperty IsSilentProperty = DependencyProperty.Register(nameof(IsSilent), typeof(bool), typeof(ClockRing), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsSilent { get => (bool)GetValue(IsSilentProperty); set => SetValue(IsSilentProperty, value); }

    public ClockRing() => SetResourceReference(InkProperty, "Accent");

    protected override void OnRender(DrawingContext draw)
    {
        var part = LeftOver > 0 ? LeftOver : IsSilent ? 1 : 0;
        if (part == 0) return; // The painted clock, as it is.
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        const double r = 27;
        draw.DrawEllipse(null, new Pen(Paint("#3A3F50"), 4), middle, r, r);
        for (var i = 0; i < 12; i++) draw.DrawLine(Line(Paint("#F4F5FA"), i % 3 == 0 ? 1.8 : 1.1), On(middle, 33, i * 30), On(middle, i % 3 == 0 ? 40 : 38, i * 30));
        if (part >= 0.999) { draw.DrawEllipse(null, new Pen(Ink, 4), middle, r, r); return; }
        var ring = new StreamGeometry();
        using (var g = ring.Open())
        {
            g.BeginFigure(On(middle, r, -90), false, false);
            g.ArcTo(On(middle, r, -90 + 360 * part), new(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, true);
        }
        ring.Freeze();
        draw.DrawGeometry(null, Line(Ink, 4), ring);
    }
}

/// <summary>A strip of the theme's picture, with the face, above the newest pop-up.</summary>
public sealed class FaceStrip : Border
{
    public FaceStrip()
    {
        SetResourceReference(HeroView.ShapeProperty, "PanelShape");
        SizeChanged += (_, _) => Fill();
        IsVisibleChanged += (_, _) => Fill();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == HeroView.ShapeProperty) Fill();
    }

    private void Fill() =>
        Background = IsVisible && ActualWidth > 0 ? HeroView.Face((Core.Shape)GetValue(HeroView.ShapeProperty), ActualWidth, VisualTreeHelper.GetDpi(this).DpiScaleX) : null;
}
