using System.IO;
using System.Windows;
using System.Windows.Media;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Changes the look of every open window at once. Theme.xaml holds the default; this puts a theme's colours, fonts and
/// corners over it, and a file from the Shapes folder for themes that also change the layout.
/// </summary>
public static class Themes
{
    private static readonly Dictionary<string, object?> Covered = [];
    private static bool _light;
    private static Shape _shape;

    /// <summary>For the few things that can't follow by themselves, such as title bars.</summary>
    public static event Action? Changed;
    public static Theme Now { get; private set; } = Theme.Default;

    /// <summary>Loaded before any theme is on, because each builds on the default styles.</summary>
    private static readonly Dictionary<Shape, ResourceDictionary> Shapes = [];

    private static void LoadShapes()
    {
        if (Shapes.Count > 0) return;
        foreach (var shape in Enum.GetValues<Shape>().Where(s => s != Shape.Default))
            Shapes[shape] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Shapes/{shape}.xaml") };
    }

    /// <summary>The built-in themes to choose from: all of them, except those whose picture isn't in this build.</summary>
    public static IReadOnlyList<Theme> Offered => _offered ??= Theme.BuiltIn.Where(t => !Theme.HasPicture(t.Shape) || HasArt(t.Shape)).ToList();

    private static IReadOnlyList<Theme>? _offered;
    private static readonly Dictionary<Shape, bool> KnownArt = [];
    private static readonly Dictionary<(Shape, int), WeakReference<System.Windows.Media.Imaging.BitmapSource>> LoadedArt = [];

    private static Stream? OpenArt(Shape shape)
    {
        try { return Application.GetResourceStream(new Uri($"pack://application:,,,/Art/{shape.ToString().ToLowerInvariant()}.jpg"))?.Stream; }
        catch (IOException) { return null; } // Not in this build.
    }

    /// <summary>Whether this build has a theme's picture.</summary>
    public static bool HasArt(Shape shape)
    {
        if (!Theme.HasPicture(shape)) return false;
        if (KnownArt.TryGetValue(shape, out var known)) return known;
        using var stream = OpenArt(shape);
        return KnownArt[shape] = stream != null;
    }

    /// <summary>A theme's picture, only as big as it is shown. Shared, and forgotten once nothing shows it.</summary>
    public static System.Windows.Media.Imaging.BitmapSource? Art(Shape shape, int width)
    {
        if (LoadedArt.TryGetValue((shape, width), out var kept) && kept.TryGetTarget(out var there)) return there;
        using var stream = OpenArt(shape);
        if (stream == null) return null;
        var picture = new System.Windows.Media.Imaging.BitmapImage();
        picture.BeginInit();
        (picture.CacheOption, picture.DecodePixelWidth, picture.StreamSource) = (System.Windows.Media.Imaging.BitmapCacheOption.OnLoad, width, stream);
        picture.EndInit();
        picture.Freeze();
        LoadedArt[(shape, width)] = new(picture);
        return picture;
    }

    private static ResourceDictionary Fluent(bool light) =>
        new() { Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{(light ? "Light" : "Dark")}.xaml") };

    /// <summary>Show a theme in one part of a window only, whatever theme the app has.</summary>
    public static void ApplyTo(FrameworkElement part, Theme theme)
    {
        LoadShapes();
        var here = part.Resources;
        var before = part.Tag as (bool Light, Shape Shape)?;
        if (before?.Light != theme.Light)
        {
            here.MergedDictionaries.Clear();
            here.MergedDictionaries.Add(Fluent(theme.Light));
        }
        if (before?.Shape != theme.Shape)
        {
            if (before is { Shape: not Shape.Default } b) foreach (var key in Shapes[b.Shape].Keys) here.Remove(key);
            foreach (var (key, was) in Covered) if (was != null) here[key] = was;
            if (theme.Shape != Shape.Default) foreach (string key in Shapes[theme.Shape].Keys) here[key] = Shapes[theme.Shape][key];
        }
        SetLooks(here, theme);
        part.SetValue(LocalShapeProperty, theme.Shape);
        part.Tag = (theme.Light, theme.Shape);
        if (before != null && before?.Light != theme.Light && part is System.Windows.Controls.Panel { Children: [var child] } panel)
        {
            panel.Children.Clear();
            panel.Children.Add(child);
        }
    }

    /// <summary>Set on part of a window that has its own theme.</summary>
    public static readonly DependencyProperty LocalShapeProperty = DependencyProperty.RegisterAttached("LocalShape", typeof(Shape?), typeof(Themes),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, (d, _) => (d as CardView)?.ShowLook()));

    /// <summary>Set on a panel that is too narrow for shapes that need room.</summary>
    public static readonly DependencyProperty NarrowProperty = DependencyProperty.RegisterAttached("Narrow", typeof(bool), typeof(Themes),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetNarrow(DependencyObject on) => (bool)on.GetValue(NarrowProperty);
    public static void SetNarrow(DependencyObject on, bool value) => on.SetValue(NarrowProperty, value);

    /// <summary>Where pictures chosen in the studio are kept.</summary>
    public static string PictureFolder { get; set; } = "";
    private static (string File, System.Windows.Media.Imaging.BitmapSource? Picture) _lastPicture = ("", null);

    private static Brush PictureBrush(Theme theme)
    {
        if (theme.Picture.Length == 0) return Brushes.Transparent;
        var file = Path.Combine(PictureFolder, Path.GetFileName(theme.Picture));
        if (_lastPicture.File != file)
        {
            try
            {
                using var stream = File.OpenRead(file);
                var picture = System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                picture.Freeze();
                _lastPicture = (file, picture);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException) { return Brushes.Transparent; } // Gone or damaged.
        }
        var brush = new ImageBrush(_lastPicture.Picture) { Stretch = Stretch.UniformToFill, Opacity = Math.Clamp(theme.PictureStrength, 0, 1) };
        brush.Freeze();
        return brush;
    }

    private static void SetLooks(ResourceDictionary all, Theme theme)
    {
        Put(all, "PanelPicture", PictureBrush(theme));
        Put(all, "PanelShape", theme.Shape);
        // Under words on a theme's picture: light plates with dark words on a light theme, the other way round on dark ones.
        Put(all, "PlateBack", Plate(theme.Light ? "#E6FFFFFF" : "#C7080A10"));
        Put(all, "PlateText", Plate(theme.Light ? theme.Colour("TextMain") : "#F4F5FA"));
        foreach (var (key, _) in Theme.ColourNames)
        {
            var brush = new SolidColorBrush(ToColour(theme.Colour(key)));
            brush.Freeze();
            if (all[key] is not SolidColorBrush old || old.Color != brush.Color) all[key] = brush;
        }
        // In the picture themes "Line" is gold, which would look like the filled part of a bar.
        Put(all, "BarBack", Plate(theme.Colour(Theme.HasPicture(theme.Shape) ? "CardBorder" : "Line")));
        var corner = Math.Clamp(theme.PanelCorner, 0, 40);
        Put(all, "PanelCorner", theme.Shape == Shape.Wisteria ? new CornerRadius(Math.Min(6, corner), Math.Min(6, corner), corner * 5, corner) : new CornerRadius(corner));
        Put(all, "CardCorner", new CornerRadius(Math.Clamp(theme.CardCorner, 0, 40)));
        PutFont(all, "HeadFont", theme.HeadFont);
        PutFont(all, "AppFont", theme.BodyFont);
        PutFont(all, "LabelFont", theme.LabelFont);
    }

    public static void Apply(Theme theme)
    {
        LoadShapes();
        var all = Application.Current.Resources;
        var lightChanged = theme.Light != _light;
        if (lightChanged)
        {
            // Microsoft's own look for ordinary buttons, boxes and menus.
            all.MergedDictionaries[0] = Fluent(theme.Light);
            _light = theme.Light;
        }
        SetLooks(all, theme);
        if (theme.Shape != _shape)
        {
            foreach (var (key, was) in Covered) if (was == null) all.Remove(key); else all[key] = was;
            Covered.Clear();
            if (theme.Shape != Shape.Default)
            {
                var shape = Shapes[theme.Shape];
                foreach (string key in shape.Keys)
                {
                    Covered[key] = all.Contains(key) ? all[key] : null;
                    all[key] = shape[key];
                }
            }
            _shape = theme.Shape;
        }
        (Now, Looks.Now.Shape) = (theme, theme.Shape);
        if (lightChanged)
        {
            // Boxes and buttons already on screen would keep their old text colour, so put them in afresh.
            foreach (Window window in Application.Current.Windows)
                if (window.Content is UIElement content) { window.Content = null; window.Content = content; }
        }
        Changed?.Invoke();
    }

    public static Color ToColour(string text) => Contrast.Read(text) is { } c ? Color.FromArgb(c.A, c.R, c.G, c.B) : Colors.Magenta;

    public static FontFamily Font(string name) => new(new Uri("pack://application:,,,/"), $"./Fonts/#{name}, {name}, Segoe UI");

    private static SolidColorBrush Plate(string colour)
    {
        var brush = new SolidColorBrush(ToColour(colour));
        brush.Freeze();
        return brush;
    }

    private static void Put(ResourceDictionary all, string key, object value) { if (!Equals(all[key], value)) all[key] = value; }

    private static void PutFont(ResourceDictionary all, string key, string name)
    {
        var font = name == Theme.Windows ? new FontFamily("Segoe UI Variable Text, Segoe UI") : Font(Theme.Fonts.Contains(name) ? name : Theme.Windows);
        if ((all[key] as FontFamily)?.Source != font.Source) all[key] = font;
    }
}

/// <summary>Shows a font's name in that font.</summary>
public sealed class ToFont : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) => Themes.Font(value as string ?? Theme.Windows);
    public object ConvertBack(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Turns words into capitals.</summary>
public sealed class ToCapitals : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) => value?.ToString()?.ToUpper(culture) ?? "";
    public object ConvertBack(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
