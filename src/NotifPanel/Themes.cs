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
        foreach (var (key, _) in Theme.ColourNames)
        {
            var brush = new SolidColorBrush(ToColour(theme.Colour(key)));
            brush.Freeze();
            if (all[key] is not SolidColorBrush old || old.Color != brush.Color) all[key] = brush;
        }
        Put(all, "PanelCorner", new CornerRadius(Math.Clamp(theme.PanelCorner, 0, 40)));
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
