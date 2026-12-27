using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Shape = NotifPanel.Core.Shape;

namespace NotifPanel;

/// <summary>
/// The picture at the top of the four picture themes, with the panel's buttons placed on it. It is drawn 376 wide and then
/// scaled as a whole, so picture and buttons can't drift apart. Empty and hidden in all other themes.
/// </summary>
public sealed class HeroView : Decorator
{
    private const double Design = 376, MostScale = 1.4, ShortHeight = 240, ShortModes = 178;
    private static readonly Point[] ShortSpots = [new(52, 126), new(142, 126), new(232, 126), new(322, 126)];
    /// <summary>From these panel heights at least three messages show with weather and music on.</summary>
    internal const double FullFrom = 980, ShortFrom = 700;

    private enum Size { None, Short, Full }

    /// <summary>Where a picture is shown: its whole width, and where its top left corner is.</summary>
    private sealed record Place(double Width, double Left, double Top);

    /// <param name="Tall">Width over height of the picture file, and its width in pixels.</param>
    /// <param name="Height">How far down the picture reaches, and the part of it before it fades.</param>
    /// <param name="Room">Where the panel's own contents start.</param>
    /// <param name="Spots">Centres of Search, Mute, Settings and Refresh, and how big they are drawn.</param>
    private sealed record Look(double Tall, int Pixels, Place Full, double Height, double Solid, double Room, Place Short, Point[] Spots, double[] Sizes,
        Point Title, double TitleSize, FontWeight TitleWeight, Point Plates, Rect Modes);

    private static readonly Dictionary<Shape, Look> Looks = new()
    {
        [Shape.Clocktower] = new(1200 / 1920d, 1200, new(562, 0, 0), 760, 0.60, 514, new(860, -236, -385), [new(69, 286), new(44, 349), new(79, 401), new(326, 32)], [44, 44, 44, 0],
            new(16, 14), 25, FontWeights.Normal, new(16, 52), new(62, 462, 252, 44)),
        [Shape.Lotus] = new(740 / 415d, 740, new(860, -158, 0), 470, 0.62, 468, new(900, -160, -84), [new(330, 48), new(315, 145), new(333, 241), new(287, 329)], [60, 54, 58, 50],
            new(20, 300), 33, FontWeights.SemiBold, new(20, 344), new(41, 398, 327, 54)),
        [Shape.Wisteria] = new(740 / 415d, 740, new(800, -236, 0), 440, 0.66, 454, new(800, -290, -118), [new(36, 109), new(98, 187), new(338, 93), new(158, 61)], [54, 54, 54, 54],
            new(18, 318), 32, FontWeights.Normal, new(18, 360), new(14, 396, 348, 56)),
        [Shape.Sakura] = new(740 / 387d, 740, new(912, -372, 0), 480, 0.68, 480, new(912, -370, -92), [new(334, 44), new(322, 134), new(334, 232), new(284, 328)], [54, 60, 52, 46],
            new(18, 20), 30, FontWeights.ExtraBold, new(62, 24), new(10, 312, 232, 122)),
    };

    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(Shape), typeof(HeroView),
        new PropertyMetadata(Shape.Default, (d, _) => { var h = (HeroView)d; h._size = Size.None; h.ShapeChanged?.Invoke(); }));
    public Shape Shape { get => (Shape)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    /// <summary>Only here to notice that the theme's corners changed.</summary>
    public static readonly DependencyProperty CornerProperty = DependencyProperty.Register("Corner", typeof(CornerRadius), typeof(HeroView),
        new PropertyMetadata(default(CornerRadius), (d, _) => ((HeroView)d).ShapeChanged?.Invoke()));

    public event Action? ShapeChanged;
    public event RoutedEventHandler? Search, Mute, Settings, Refresh, ClearAll, PickMode, PickOrder;

    /// <summary>For the small previews of a theme, which would be too low for a picture.</summary>
    public bool AlwaysPicture { get; set; }

    /// <summary>There is room beside the picture.</summary>
    public bool IsWide { get; private set; }
    private Canvas? _art;
    private static readonly Brush SideFade = MakeSideFade();

    private static LinearGradientBrush MakeSideFade()
    {
        // Measured over the whole width, because parts of the picture stick out of it.
        var fade = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(Design, 0),
            GradientStops = { new(Colors.Transparent, 0), new(Colors.Black, 0.12), new(Colors.Black, 0.88), new(Colors.Transparent, 1) } };
        fade.Freeze();
        return fade;
    }

    private Size _size;
    private double _scale, _sharpness;

    public HeroView()
    {
        (VerticalAlignment, HorizontalAlignment, Visibility) = (VerticalAlignment.Top, HorizontalAlignment.Center, Visibility.Collapsed);
        SetResourceReference(ShapeProperty, "PanelShape");
        SetResourceReference(CornerProperty, "PanelCorner");
    }

    /// <summary>Clear all has a place on this picture, so it isn't needed elsewhere.</summary>
    public bool HasClearAll => Shape == Shape.Wisteria;

    /// <summary>Choose the size that suits a panel.</summary>
    /// <returns>How much room it takes at the top, or null if the ordinary header should show.</returns>
    public double? Fit(double width, double height)
    {
        var look = Looks.GetValueOrDefault(Shape);
        var size = look == null || width <= 0 || !Themes.HasArt(Shape) ? Size.None : height >= FullFrom ? Size.Full : height >= ShortFrom || AlwaysPicture ? Size.Short : Size.None;
        if (size == Size.None)
        {
            (Child, _size, _stem, Visibility) = (null, Size.None, null, Visibility.Collapsed);
            return null;
        }
        var scale = Math.Min(width / Design, MostScale);
        var sharpness = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (size != _size || scale != _scale || sharpness != _sharpness)
        {
            // While a window is being resized only the scale changes, which needs no new parts.
            if (size != _size || Pixels(look!, size, scale * sharpness) != Pixels(look!, _size, _scale * _sharpness)) Child = new Viewbox { Child = Build(look!, size, scale * sharpness), Stretch = Stretch.Uniform };
            ((Viewbox)Child!).Width = Design * scale;
            (_size, _scale, _sharpness, Visibility) = (size, scale, sharpness, Visibility.Visible);
        }
        if (Shape == Shape.Lotus) PlaceStem(width);
        // In a wide window the picture doesn't reach the sides, so it fades out there.
        IsWide = width > Design * scale + 1;
        _art!.OpacityMask = IsWide ? SideFade : null;
        return (size == Size.Full ? look!.Room : ShortHeight + (Shape == Shape.Lotus ? 16 : 6)) * scale;
    }

    /// <summary>For tests: the buttons in the order the Tab key visits them.</summary>
    internal IReadOnlyList<Button> Buttons => Child is Viewbox { Child: Canvas all } ? all.Children.OfType<Button>().ToList() : [];

    private Canvas Build(Look look, Size size, double sharpness)
    {
        var full = size == Size.Full;
        var height = full ? look.Height : ShortHeight;
        var all = new Canvas { Width = Design, Height = height };
        _art = new Canvas { Width = Design, Height = height, IsHitTestVisible = false };
        _art.Children.Add(Picture(look, size, height, sharpness));
        if (Shape == Shape.Clocktower && full) _art.Children.Add(Dusk(height));
        all.Children.Add(_art);
        var spots = full ? look.Spots : ShortSpots;
        if (Shape == Shape.Lotus) Put(all, _stem = new HeroStem(StemPath(full, 24), 2.4), 0, 0);
        if (Shape == Shape.Sakura && full) { Put(all, new CherryBranch(), 0, 0); Put(all, new FanSticks { Width = Fan.Outer * 2, Height = Fan.Outer + 6 }, look.Modes.X, look.Modes.Y); }
        if (Shape == Shape.Wisteria)
        {
            for (var i = 0; i < 4; i++)
            {
                var vine = new WisteriaVine { Width = 24, Height = spots[i].Y - 14 };
                if (i == 1) vine.SetBinding(Drawn.LeftOverProperty, new Binding(nameof(PanelVm.MuteLeft)));
                Put(all, vine, spots[i].X - 12, 0);
            }
            Put(all, new SaggingLine { Width = Design - 28, Height = 18 }, 14, full ? look.Modes.Y + 1 : ShortModes + 1);
        }

        (string Icon, string Words, string Help, RoutedEventHandler Click)[] jobs =
        [
            ("\uE721", "Search", "Search history", (s, e) => Search?.Invoke(s, e)), ("\uEA8F", "Mute", "Mute pop-ups", (s, e) => Mute?.Invoke(s, e)),
            ("\uE713", "Settings", "Settings", (s, e) => Settings?.Invoke(s, e)), ("\uE72C", "Refresh", "Refresh", (s, e) => Refresh?.Invoke(s, e))
        ];
        for (var i = 0; i < jobs.Length; i++)
        {
            var (icon, words, help, click) = jobs[i];
            var button = new Button { ToolTip = help };
            AutomationProperties.SetName(button, help);
            button.Click += click;
            var sign = new TextBlock { Text = icon };
            sign.SetResourceReference(StyleProperty, i == 1 ? "HeroBell" : "HeroSign");
            var label = new TextBlock { Text = words };
            label.SetResourceReference(StyleProperty, "HeroWords");
            if (full && Shape == Shape.Clocktower && i == 3)
            {
                // Not a lamp: a plate with the sign and the word.
                button.SetResourceReference(StyleProperty, "HeroPlate");
                label.Margin = new(6, 0, 0, 0);
                button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, label } };
                (button.Width, button.Height) = (84, 40);
                Put(all, button, spots[i].X - 42, spots[i].Y - 20);
                continue;
            }
            // Something drawn with the sign on it, and the word on a plate below or beside it.
            button.SetResourceReference(StyleProperty, "HeroDrawn");
            var wide = full ? look.Sizes[i] : 46;
            var art = Art(i, sign);
            (art.Width, art.Height) = (wide, wide);
            var beside = full && Shape == Shape.Clocktower;
            var plate = new Border { Child = label, CornerRadius = new(9), Padding = new(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            plate.SetResourceReference(Border.BackgroundProperty, "PlateBack");
            plate.Margin = beside ? new(5, 0, 0, 0) : new(0, 2, 0, 0);
            button.Content = new StackPanel { Orientation = beside ? Orientation.Horizontal : Orientation.Vertical, Children = { new Grid { Width = beside ? wide : double.NaN, Children = { art, sign, Ring(button, wide + 6) } }, plate } };
            if (!beside) button.Width = 76;
            Put(all, button, spots[i].X - (beside ? wide / 2 : 38), spots[i].Y - wide / 2);
        }
        if (full && Shape == Shape.Clocktower) AddClock(all);

        var place = full ? look.Modes : new Rect(14, ShortModes, Design - 28, 54);
        var modes = new ItemsControl { Focusable = false, Width = place.Width, Height = place.Height };
        modes.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(PanelVm.HeroModes)));
        modes.SetResourceReference(StyleProperty, full ? "HeroModes" : "HeroModesShort");
        modes.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, e) => { e.Handled = true; PickMode?.Invoke(e.OriginalSource, e); }));
        Put(all, modes, place.X, place.Y);

        var title = new TextBlock { Text = "Notifications", FontSize = full ? look.TitleSize : 22, FontWeight = look.TitleWeight, Foreground = Brushes.White, IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.9, Color = Colors.Black } };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "HeadFont");
        if (Shape == Shape.Sakura && full) title.LayoutTransform = new RotateTransform(90);
        Put(all, title, full ? look.Title.X : 16, full ? look.Title.Y : 6);

        var plates = new StackPanel { Orientation = Orientation.Horizontal };
        var battery = new ContentControl { ToolTip = "iPhone battery" };
        battery.SetResourceReference(StyleProperty, "HeroBattery");
        plates.Children.Add(battery);
        var order = new Button { ToolTip = "Change the order", Height = 40, Margin = new(0, -9, 0, -9) }; // Easy to hit, though it looks as low as the plate beside it.
        order.SetResourceReference(StyleProperty, "HeroOrder");
        order.Click += (s, e) => PickOrder?.Invoke(s, e);
        plates.Children.Add(order);
        if (HasClearAll)
        {
            var clear = new Button { Content = "Clear all", Height = 40, Margin = new(6, -9, 0, -9) };
            clear.SetResourceReference(StyleProperty, "HeroLowPlate");
            clear.Click += (s, e) => ClearAll?.Invoke(s, e);
            plates.Children.Add(clear);
        }
        Put(all, plates, full ? look.Plates.X : 16, full ? look.Plates.Y : 42);
        return all;
    }

    /// <summary>What a button is drawn as. The sign gets a colour that can be read on it.</summary>
    private FrameworkElement Art(int which, TextBlock sign)
    {
        switch (Shape)
        {
            case Shape.Lotus:
                sign.Foreground = Brushes.White;
                var pad = new LilyPad { Turn = new[] { -108d, -48, 205, -8 }[which] };
                if (which == 1) pad.SetBinding(Drawn.LeftOverProperty, new Binding(nameof(PanelVm.MuteLeft)));
                return pad;
            case Shape.Wisteria:
                sign.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                sign.Margin = new(0, 1, 0, 0);
                return new WisteriaFlower();
            case Shape.Sakura:
                sign.Foreground = Brush("#2B1322");
                return new CherryBlossom { Turn = new[] { 0d, 14, -10, 22 }[which] };
            default:
                sign.Foreground = Brush("#10131A");
                var glow = new RadialGradientBrush { GradientStops = { new(Colors.White, 0), new(Themes.ToColour("#F2FFFFFF"), 0.45), new(Themes.ToColour("#66E8EDFF"), 0.72), new(Themes.ToColour("#00E8EDFF"), 1) } };
                glow.Freeze();
                return new Ellipse { Fill = glow };
        }
    }

    /// <summary>Round the drawing, while the Tab key is on its button.</summary>
    private static Ellipse Ring(Button button, double size)
    {
        var ring = new Ellipse { Width = size, Height = size, Margin = new(-4), StrokeThickness = 2.5, IsHitTestVisible = false };
        ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        ring.SetBinding(VisibilityProperty, new Binding { Path = new PropertyPath(KeyFocus.ShownProperty), Source = button, Converter = new BooleanToVisibilityConverter() });
        return ring;
    }

    private static SolidColorBrush Brush(string colour) { var b = new SolidColorBrush(Themes.ToColour(colour)); b.Freeze(); return b; }

    /// <summary>The tower's clock shows how much of a mute is left. Clicking it does the same as the Mute lamp.</summary>
    private void AddClock(Canvas all)
    {
        var ring = new ClockRing { Width = 84, Height = 84 };
        ring.SetBinding(Drawn.LeftOverProperty, new Binding(nameof(PanelVm.MuteLeft)));
        ring.SetBinding(ClockRing.IsSilentProperty, new Binding(nameof(PanelVm.IsSilent)));
        // The Tab key has the Mute lamp already.
        var button = new Button { Width = 84, Height = 84,  ToolTip = "Mute pop-ups", IsTabStop = false };
        AutomationProperties.SetName(button, "Mute timer");
        button.Content = new Grid { Children = { ring, Ring(button, 84) } };
        button.SetResourceReference(StyleProperty, "HeroDrawn");
        button.Click += (s, e) => Mute?.Invoke(s, e);
        Put(all, button, 185 - 42, 253 - 42);
        var words = new TextBlock();
        words.SetResourceReference(StyleProperty, "HeroWords");
        words.SetBinding(TextBlock.TextProperty, new Binding(nameof(PanelVm.MuteTime)));
        var plate = new Border { Child = words, CornerRadius = new(9), Padding = new(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Center };
        plate.SetResourceReference(Border.BackgroundProperty, "PlateBack");
        plate.SetBinding(VisibilityProperty, new Binding(nameof(PanelVm.MuteTime)) { Converter = new TextToVisibility() });
        Put(all, new Grid { Width = 110, IsHitTestVisible = false, Children = { plate } }, 185 - 55, 298);
    }

    /// <param name="end">Where the stem beside the list is, in the picture's own measure.</param>
    private static string StemPath(bool full, double end) => FormattableString.Invariant(full
        ? (FormattableString)$"M352,-4 C330,60 352,120 338,190 C322,262 350,330 300,392 C230,440 {end},432 {end},{FullFoot}"
        : $"M352,-4 C344,50 372,110 340,170 C310,232 {end},222 {end},{ShortFoot}");
    private const double FullFoot = 500, ShortFoot = 290;
    private HeroStem? _stem;

    /// <summary>Lotus: how far down the stem comes, for the part beside the messages to go on from there.</summary>
    public double StemFoot => (_size == Size.Full ? FullFoot : ShortFoot) * _scale;

    private void PlaceStem(double width)
    {
        if (_stem == null || Child is not Viewbox { Child: Canvas all }) return;
        // In a wide window the picture stands in the middle, and the stem still ends at the window's left side.
        var end = Math.Round((StemView.At - (width - Design * _scale) / 2) / _scale, 1);
        if (_stemEnd == end && all.Children.Contains(_stem)) return;
        var at = Math.Max(1, all.Children.IndexOf(_stem));
        all.Children.Remove(_stem);
        all.Children.Insert(at, _stem = new HeroStem(StemPath(_size == Size.Full, end), 2.4 / _scale));
        _stemEnd = end;
    }
    private double _stemEnd = double.NaN;

    /// <summary>The part of a theme's picture with the face, for the top of a pop-up.</summary>
    public static System.Windows.Media.Brush? Face(Shape shape, double width, double sharpness)
    {
        if (!Looks.TryGetValue(shape, out var look)) return null;
        var scale = width / Design;
        if (Themes.Art(shape, Pixels(look, Size.Short, scale * sharpness)) is not { } art) return null;
        var place = look.Short;
        var brush = new ImageBrush(art) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new(place.Left * scale, place.Top * scale, place.Width * scale, place.Width * scale / look.Tall) };
        brush.Freeze();
        return brush;
    }

    private static void Put(
Canvas on, UIElement part, double left, double top)
    {
        Canvas.SetLeft(part, left);
        Canvas.SetTop(part, top);
        on.Children.Add(part);
    }

    private static int Pixels(Look look, Size size, double sharpness) =>
        // In steps, so that resizing a window doesn't read the picture again and again. Never more than it has.
        size == Size.None ? 0 : Math.Min(look.Pixels, (int)Math.Ceiling((size == Size.Full ? look.Full : look.Short).Width * sharpness / 200) * 200);

    private Rectangle Picture(Look look, Size size, double height, double sharpness)
    {
        var place = size == Size.Full ? look.Full : look.Short;
        var picture = new Rectangle { Width = Design, Height = height, IsHitTestVisible = false };
        if (Themes.Art(Shape, Pixels(look, size, sharpness)) is { } art)
        {
            var brush = new ImageBrush(art) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new(place.Left, place.Top, place.Width, place.Width / look.Tall) };
            brush.Freeze();
            picture.Fill = brush;
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        }
        var fade = new LinearGradientBrush { EndPoint = new(0, 1), GradientStops = { new(Colors.Black, size == Size.Full ? look.Solid : 0.6), new(Colors.Transparent, 1) } };
        fade.Freeze();
        picture.OpacityMask = fade;
        return picture;
    }

    /// <summary>It gets dark towards the staircase, so the messages can be read.</summary>
    private static Rectangle Dusk(double height)
    {
        const double from = 300;
        var fade = new LinearGradientBrush { EndPoint = new(0, 1), GradientStops = { new(Colors.Transparent, 0), new(Color.FromArgb(204, 0, 0, 0), 1 / 3d), new(Colors.Black, 0.85), new(Colors.Transparent, 1) } };
        fade.Freeze();
        var dusk = new Rectangle { Width = Design, Height = height - from, OpacityMask = fade, IsHitTestVisible = false };
        dusk.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "PanelBack");
        Canvas.SetTop(dusk, from);
        return dusk;
    }
}
