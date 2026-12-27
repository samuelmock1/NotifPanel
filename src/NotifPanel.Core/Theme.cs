using System.Globalization;

namespace NotifPanel.Core;

/// <summary>How the panel is built, not just coloured.</summary>
public enum Shape { Default, Rail, Islands, Bubbles, Hud, Binder, Clocktower, Lotus, Wisteria, Sakura }

/// <summary>A look for the whole app. Built-in ones are below; ones made in the studio are saved in the settings.</summary>
public sealed class Theme
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Shape Shape { get; set; }
    /// <summary>Decides the style of text boxes, menus and ticks.</summary>
    public bool Light { get; set; }
    /// <summary>Colours by name, as #AARRGGBB or #RRGGBB.</summary>
    public Dictionary<string, string> Colours { get; set; } = [];
    public double PanelCorner { get; set; } = 8;
    public double CardCorner { get; set; } = 6;
    /// <summary>For names and headings, for messages, and for times and labels.</summary>
    public string HeadFont { get; set; } = Windows;
    public string BodyFont { get; set; } = Windows;
    public string LabelFont { get; set; } = Windows;
    /// <summary>Pictures chosen in the studio: app name, and the file's name in the app's "icons" folder.</summary>
    public Dictionary<string, string> Icons { get; set; } = [];

    /// <summary>A picture behind the panel, also in the "icons" folder, and how strongly it shows (0 to 1).</summary>
    public string Picture { get; set; } = "";
    public double PictureStrength { get; set; } = 0.4;

    public const string Windows = "Segoe UI Variable Text";
    /// <summary>Fonts that come with the app or with Windows 11.</summary>
    public static readonly string[] Fonts =
        [Windows, "Alegreya Sans", "Atkinson Hyperlegible", "Bahnschrift", "Chakra Petch", "Cinzel", "Consolas", "Cormorant Garamond", "Georgia", "IBM Plex Sans", "Inter", "JetBrains Mono", "Manrope",
            "Marcellus", "Nunito", "Shippori Mincho B1", "Space Grotesk"];

    /// <summary>Every colour that can be changed, with words for the studio.</summary>
    public static readonly (string Key, string Words)[] ColourNames =
    [
        ("PanelBack", "Panel background"), ("PanelBorder", "Panel edge"), ("WindowBack", "Settings background"),
        ("CardBack", "Cards"), ("CardHover", "Cards under the mouse"), ("CardBorder", "Card edges"), ("ButtonHover", "Buttons under the mouse"),
        ("TextMain", "Names and headings"), ("TextSoft", "Messages"), ("TextFaint", "App names and times"),
        ("Accent", "Highlights"), ("Warning", "Warnings"), ("BatteryGood", "Battery"), ("BatteryLow", "Battery when low"),
        ("Line", "Lines and tabs"), ("Own", "Your reply"), ("OwnText", "Text on your reply")
    ];

    public Theme Copy(string id, string name) => new()
    {
        Id = id, Name = name, Shape = Shape, Light = Light, Colours = new(Colours), PanelCorner = PanelCorner, CardCorner = CardCorner,
        HeadFont = HeadFont, BodyFont = BodyFont, LabelFont = LabelFont, Icons = new(Icons), Picture = Picture, PictureStrength = PictureStrength
    };

    public string Colour(string key) => Colours.GetValueOrDefault(key) is { } c && Contrast.Read(c) != null ? c : Default.Colours[key];

    /// <summary>Text that would be hard to read (WCAG asks for 4.5 to 1).</summary>
    public List<string> HardToRead()
    {
        var found = new List<string>();
        var panel = Shape == Shape.Islands ? "CardBack" : "PanelBack"; // Nothing is written straight on an island's gaps.
        foreach (var text in new[] { "TextMain", "TextSoft", "TextFaint", "Accent", "Warning", "BatteryGood", "BatteryLow" })
            foreach (var back in new[] { "CardBack", "CardHover", panel, "WindowBack" }.Distinct())
                if ((!text.StartsWith("Battery") || back == panel) && Contrast.Ratio(Colour(text), Colour(back)) < 4.5)
                    found.Add($"{Words(text)} on {Words(back).ToLowerInvariant()}");
        if (Contrast.Ratio(Colour("OwnText"), Colour("Own")) < 4.5) found.Add(Words("OwnText"));
        return found;
    }

    private static string Words(string key) => ColourNames.First(c => c.Key == key).Words;

    private static Dictionary<string, string> Set(string panel, string panelEdge, string window, string card, string hover, string cardEdge, string button,
        string main, string soft, string faint, string accent, string warning, string line, string own, string ownText, string good = "#4CC26A", string low = "#FF7B7B") => new()
    {
        ["PanelBack"] = panel, ["PanelBorder"] = panelEdge, ["WindowBack"] = window, ["CardBack"] = card, ["CardHover"] = hover, ["CardBorder"] = cardEdge,
        ["ButtonHover"] = button, ["TextMain"] = main, ["TextSoft"] = soft, ["TextFaint"] = faint, ["Accent"] = accent, ["Warning"] = warning,
        ["BatteryGood"] = good, ["BatteryLow"] = low, ["Line"] = line, ["Own"] = own, ["OwnText"] = ownText
    };

    public static readonly Theme Default = new()
    {
        Id = "default", Name = "Default",
        Colours = Set("#F5202020", "#3D3D3D", "#202020", "#2D2D2D", "#353535", "#3A3A3A", "#22FFFFFF", "#FFFFFF", "#C5C5C5", "#9A9A9A", "#60CDFF", "#FCE100", "#3D3D3D", "#60CDFF", "#101010", low: "#FF6B6B")
    };

    public static readonly IReadOnlyList<Theme> BuiltIn =
    [
        Default,
        new()
        {
            Id = "rail", Name = "Rail", Shape = Shape.Rail, PanelCorner = 0, CardCorner = 0, HeadFont = "Space Grotesk", BodyFont = "Space Grotesk", LabelFont = "JetBrains Mono",
            Colours = Set("#F2121417", "#2B3038", "#121417", "#1A1D22", "#20242A", "#2B3038", "#1FD4F25A", "#F2F3F5", "#C9CDD3", "#9299A3", "#D4F25A", "#FF9580", "#3A3F47", "#D4F25A", "#121417")
        },
        new()
        {
            Id = "islands", Name = "Islands", Shape = Shape.Islands, PanelCorner = 26, CardCorner = 26, HeadFont = "Manrope", BodyFont = "Manrope", LabelFont = "Manrope",
            Colours = Set("#00000000", "#00000000", "#141517", "#1B1C1F", "#25272B", "#2E3035", "#245EE6C4", "#FFFFFF", "#D3D5D9", "#A2A6AD", "#5EE6C4", "#FFC46B", "#2E3035", "#5EE6C4", "#101214")
        },
        new()
        {
            Id = "bubbles", Name = "Bubbles", Shape = Shape.Bubbles, Light = true, PanelCorner = 24, CardCorner = 18, HeadFont = "Nunito", BodyFont = "Nunito", LabelFont = "Nunito",
            Colours = Set("#FAECEEF4", "#D5D9E3", "#ECEEF4", "#FFFFFF", "#F4F5F9", "#DCDFE7", "#1214161C", "#14161C", "#3A3F4B", "#5B6170", "#2F55D4", "#9A4E00", "#D5D9E3", "#2F55D4", "#FFFFFF", "#1B7638", "#B3261E")
        },
        new()
        {
            Id = "hud", Name = "HUD", Shape = Shape.Hud, PanelCorner = 16, CardCorner = 10, HeadFont = "IBM Plex Sans", BodyFont = "IBM Plex Sans", LabelFont = "Chakra Petch",
            Colours = Set("#ED0D1014", "#2A3540", "#0D1014", "#141A21", "#1B232C", "#2A3540", "#24FF7A33", "#EAF2F7", "#B9C6D0", "#8C9DAC", "#FF7A33", "#FFD84A", "#2A3540", "#FF7A33", "#0D1014")
        },
        new()
        {
            Id = "binder", Name = "Binder", Shape = Shape.Binder, Light = true, PanelCorner = 4, CardCorner = 2, HeadFont = "Atkinson Hyperlegible", BodyFont = "Atkinson Hyperlegible", LabelFont = "Atkinson Hyperlegible",
            Colours = Set("#FAEFEEE9", "#CFCDC4", "#EFEEE9", "#FFFFFF", "#F7F6F2", "#D9D8D1", "#1216171A", "#16171A", "#3D3F45", "#5F626A", "#0E6A61", "#8A5000", "#E2E1DA", "#0E6A61", "#FFFFFF", "#1B7638", "#B3261E")
        },
        // The four picture themes. The app only offers them if their picture is built in.
        new()
        {
            Id = "clocktower", Name = "Midnight Clocktower", Shape = Shape.Clocktower, PanelCorner = 3, CardCorner = 0, HeadFont = "Cinzel", BodyFont = "Alegreya Sans", LabelFont = "Alegreya Sans",
            Colours = Set("#FA0B0D12", "#3A3F50", "#0B0D12", "#1A1D26", "#272B38", "#3A3F50", "#24C9D4FF", "#F4F5FA", "#CDD0DC", "#9EA3B5", "#C9D4FF", "#FFB3A7", "#6E7489", "#C9D4FF", "#10131A")
        },
        new()
        {
            Id = "lotus", Name = "Lotus Court", Shape = Shape.Lotus, PanelCorner = 28, CardCorner = 30, HeadFont = "Cormorant Garamond", BodyFont = "Alegreya Sans", LabelFont = "Alegreya Sans",
            Colours = Set("#FA0B1A20", "#2F5C63", "#0B1A20", "#14303A", "#1B3D48", "#2F5C63", "#24C6E86B", "#F1FAF6", "#C4DDD8", "#93B5B2", "#C6E86B", "#FFB59A", "#E2C274", "#C6E86B", "#10251C")
        },
        new()
        {
            Id = "wisteria", Name = "Wisteria Rain", Shape = Shape.Wisteria, Light = true, PanelCorner = 24, CardCorner = 32, HeadFont = "Marcellus", BodyFont = "Nunito", LabelFont = "Nunito",
            Colours = Set("#FAECE8F7", "#CFC6E8", "#ECE8F7", "#FFFFFF", "#F5F1FF", "#CFC6E8", "#1A5B3FB0", "#1D1838", "#453D6B", "#635A8A", "#5B3FB0", "#A02C58", "#8E74D6", "#5B3FB0", "#FFFFFF", "#1B7638", "#B3261E")
        },
        new()
        {
            Id = "sakura", Name = "Sakura Duel", Shape = Shape.Sakura, PanelCorner = 4, CardCorner = 2, HeadFont = "Shippori Mincho B1", BodyFont = "Manrope", LabelFont = "Manrope",
            Colours = Set("#FA24121F", "#6E3C60", "#24121F", "#3A1D33", "#4A2541", "#6E3C60", "#24FF9CC2", "#FFF3F7", "#EBCBDA", "#C79BB3", "#FF9CC2", "#FFC37A", "#E9C46A", "#FF9CC2", "#2B1322")
        }
    ];

    /// <summary>Whether a shape has its buttons on a picture.</summary>
    public static bool HasPicture(Shape shape) => shape >= Shape.Clocktower;

    /// <summary>The theme with this id, or the default if it's gone.</summary>
    public static Theme Find(string id, IEnumerable<Theme> own) => BuiltIn.Concat(own).FirstOrDefault(t => t.Id == id) ?? Default;
}

/// <summary>How easily one colour can be read on another, from 1 (not at all) to 21.</summary>
public static class Contrast
{
    public static (byte A, byte R, byte G, byte B)? Read(string text)
    {
        text = text.Trim().TrimStart('#');
        if (text.Length == 6) text = "FF" + text;
        return text.Length == 8 && uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)
            ? ((byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;
    }

    public static double Ratio(string text, string back)
    {
        if (Read(text) is not { } t || Read(back) is not { } b) return 1;
        double x = Brightness(t.R, t.G, t.B), y = Brightness(b.R, b.G, b.B);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Brightness(byte r, byte g, byte b)
    {
        static double Part(byte v) { var s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Part(r) + 0.7152 * Part(g) + 0.0722 * Part(b);
    }
}
