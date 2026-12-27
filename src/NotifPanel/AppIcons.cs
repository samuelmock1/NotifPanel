using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotifPanel;

/// <summary>Finds an app's icon without going online: built in, supplied by Windows, or a coloured tile with its first letter.</summary>
public static class AppIcons
{
    private static readonly Dictionary<string, string> OtherNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["imessage"] = "messages", ["microsoft teams"] = "teams", ["microsoft outlook"] = "outlook", ["twitter"] = "x",
        ["maps"] = "google-maps", ["find my iphone"] = "find-my"
    };
    private static readonly ConcurrentDictionary<string, ImageSource> Known = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, ImageSource> FromWindows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Pictures chosen in the studio.</summary>
    private static Dictionary<string, ImageSource> _chosen = [];

    public static void Use(Dictionary<string, string> icons, string folder)
    {
        var chosen = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var (app, file) in icons)
        {
            try
            {
                using var stream = File.OpenRead(Path.Combine(folder, Path.GetFileName(file)));
                chosen[app] = Load(stream);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException) { } // Gone or damaged: the usual icon.
        }
        _chosen = chosen;
    }

    public static ImageSource For(string app) =>
        _chosen.TryGetValue(app, out var mine) ? mine : FromWindows.TryGetValue(app, out var own) ? own : Known.GetOrAdd(app, a => BuiltIn(a) ?? Letter(a));

    internal static int FromWindowsCount => FromWindows.Count;

    /// <summary>Remember the icon of a program on this PC. Can be called from any thread.</summary>
    public static void Learn(string app, Stream picture) => FromWindows[app] = Load(picture);

    private static BitmapImage Load(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    internal static ImageSource? BuiltIn(string app)
    {
        var name = OtherNames.GetValueOrDefault(app.Trim(), app.Trim().ToLowerInvariant().Replace(' ', '-'));
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return null;
        try
        {
            using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Icons/{name}.png"))?.Stream;
            return stream == null ? null : Load(stream);
        }
        catch (IOException) { return null; } // Not one of the built-in icons.
    }

    private static DrawingImage Letter(string app)
    {
        // The same app always gets the same colour.
        var number = app.ToLowerInvariant().Aggregate(17, (sum, c) => unchecked(sum * 31 + c)) & int.MaxValue;
        var colours = (Color[])Application.Current.FindResource("TileColours");
        var first = app.Trim().Length > 0 ? StringInfo.GetNextTextElement(app.Trim()).ToUpperInvariant() : "?";
        var text = new FormattedText(first, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface((FontFamily)Application.Current.FindResource("AppFont"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 60, Brushes.White, 1);
        var group = new DrawingGroup();
        using (var draw = group.Open())
        {
            draw.DrawRectangle(new SolidColorBrush(colours[number % colours.Length]), null, new Rect(0, 0, 100, 100));
            draw.DrawText(text, new Point(50 - text.Width / 2, 50 - text.Height / 2));
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
