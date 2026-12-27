using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Makes the pictures for README.md, off-screen and only with made-up messages. See readme-pictures.sh.</summary>
internal static class ReadmePictures
{
    private const double Sharpness = 2;

    public static async Task MakeAsync(AppHost host, string folder)
    {
        // The panel with its widgets, beside a drawn Start menu.
        host.Settings.ThemeId = "default";
        host.Apply();
        const double tall = 800;
        var panel = await PanelAsync(host, Theme.BuiltIn[0], tall, widgets: true);
        var beside = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(70, 50, 70, 0), Children = { StartMenu(tall - 24), Shadowed(panel) } };
        var bar = TaskBar();
        DockPanel.SetDock(bar, Dock.Bottom);
        Save(new DockPanel { Children = { bar, beside } }, Path.Combine(folder, "panel.png"), edge: 0);

        var themes = new WrapPanel { Width = 3 * 432 };
        foreach (var theme in Theme.BuiltIn.Where(t => !Theme.HasPicture(t.Shape)))
            themes.Children.Add(Named(theme.Name, Shadowed(await PanelAsync(host, theme, 560, widgets: false)), new(16, 12, 16, 12)));
        Save(themes, Path.Combine(folder, "themes.png"));

        // The four with a picture, tall enough to show all of it.
        var pictured = Themes.Offered.Where(t => Theme.HasPicture(t.Shape)).ToList();
        if (pictured.Count > 0)
        {
            var row = new WrapPanel { Width = pictured.Count * 432 };
            foreach (var theme in pictured)
                row.Children.Add(Named(theme.Name, Shadowed(await PanelAsync(host, theme, 1040, widgets: false)), new(16, 12, 16, 12)));
            Save(row, Path.Combine(folder, "picture-themes.png"));
        }

        var styles = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } }, RowDefinitions = { new(), new() } };
        var n = 0;
        foreach (var (style, name) in new[] { (PopUpStyle.Banners, "Banners"), (PopUpStyle.KillFeed, "Kill feed"), (PopUpStyle.Pill, "Drop pill"), (PopUpStyle.Dock, "Chat dock") })
        {
            var part = Named(name, Shadowed(await PopUpAsync(host, style)), new(24));
            Grid.SetRow(part, n / 2);
            Grid.SetColumn(part, n++ % 2);
            styles.Children.Add(part);
        }
        Save(styles, Path.Combine(folder, "pop-ups.png"));

        var guide = new WelcomeWindow(host);
        Native.ShowQuietly(guide);
        await Task.Delay(300);
        // All steps in one picture, taller than Windows lets a window be.
        var steps = (FrameworkElement)guide.Content;
        guide.Content = null;
        var all = new Border { Width = 604, Child = steps };
        all.SetResourceReference(Border.BackgroundProperty, "WindowBack");
        all.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "AppFont");
        all.Measure(new(604, double.PositiveInfinity));
        all.Arrange(new(all.DesiredSize));
        all.UpdateLayout();
        Save(Shadowed(Draw(all)), Path.Combine(folder, "setup.png"));
        guide.Close();
    }

    private static async Task<BitmapSource> PanelAsync(AppHost host, Theme theme, double height, bool widgets)
    {
        AppIcons.Use(theme.Icons, host.IconFolder);
        var sample = new SamplePanel(host);
        sample.Calm();
        if (widgets)
        {
            sample.Vm.Weather = new(new("⛅", "Partly cloudy", 23, 16, 26, 20, "°C"), "London, England, United Kingdom");
            sample.Vm.ShowAgenda([new("Tomorrow", "Dinner with Mum")], "");
            sample.Vm.ShowMusic([new MusicVm("This PC", _ => Task.CompletedTask) { Title = "A Made-Up Song", Artist = "The Examples", Playing = true, Cover = AppIcons.For("Music") }]);
            sample.Vm.ShowHealth(PcHealth.Describe(new(23, 4200, 41, 59, 11.2e9, 17e9, 412e9, 1000e9)));
        }
        Themes.ApplyTo(sample.View, theme);
        var frame = new Border { Child = sample.View, Width = 400, Height = height };
        var window = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = frame };
        Native.ShowQuietly(window);
        sample.Calm();
        await Task.Delay(400);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        var picture = Draw(frame);
        window.Close();
        AppIcons.Use(Themes.Now.Icons, host.IconFolder);
        return picture;
    }

    private static async Task<BitmapSource> PopUpAsync(AppHost host, PopUpStyle style)
    {
        host.Settings.PopUpStyle = style;
        host.Apply();
        void Pop(string app, string title, string text) =>
            host.Banners.Pop(new() { Key = Guid.NewGuid().ToString("N"), SourceApp = "Phone Link", App = app, Title = title, Text = text, Time = DateTimeOffset.Now, IsDemo = true });
        Pop("Gmail", "Your parcel is on its way", "Estimated delivery: tomorrow");
        Pop("Discord", "Eli", "anyone on tonight? need one more 🎮");
        Pop("Instagram", "Weekend plans with Negative Dogs", "Anish: who's driving on Saturday?");
        (host.Banners as PillWindow)?.TestPoint(true);
        (host.Banners as DockWindow)?.Open("Weekend plans with Negative Dogs");
        await Task.Delay(500);
        var picture = Trim(Draw((FrameworkElement)VisualTreeHelper.GetChild(host.Banners, 0)));
        host.Banners.Clear();
        return picture;
    }

    private static BitmapSource Draw(FrameworkElement part)
    {
        var picture = new RenderTargetBitmap((int)(part.ActualWidth * Sharpness), (int)(part.ActualHeight * Sharpness), 96 * Sharpness, 96 * Sharpness, PixelFormats.Pbgra32);
        picture.Render(part);
        picture.Freeze();
        return picture;
    }

    /// <summary>Cuts away the see-through edges.</summary>
    private static BitmapSource Trim(BitmapSource picture)
    {
        var (w, h) = (picture.PixelWidth, picture.PixelHeight);
        var pixels = new byte[w * h * 4];
        picture.CopyPixels(pixels, w * 4, 0);
        var (left, top, right, bottom) = (w, h, -1, -1);
        for (var i = 0; i < w * h; i++)
        {
            if (pixels[i * 4 + 3] < 40) continue;
            (left, right) = (Math.Min(left, i % w), Math.Max(right, i % w));
            (top, bottom) = (Math.Min(top, i / w), Math.Max(bottom, i / w));
        }
        return right < 0 ? picture : new CroppedBitmap(picture, new(left, top, right - left + 1, bottom - top + 1));
    }

    private static Image Shadowed(BitmapSource picture) => new()
    {
        Source = picture, Width = picture.PixelWidth / Sharpness, Height = picture.PixelHeight / Sharpness, VerticalAlignment = VerticalAlignment.Center,
        Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.35 }
    };

    // A drawing in the style of the Start menu. The apps are made up: the real one would show what is on somebody's PC.
    private static readonly FontFamily Words = new("Segoe UI Variable Text, Segoe UI"), Signs = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static SolidColorBrush Paint(string colour) => new((Color)ColorConverter.ConvertFromString(colour));

    private static TextBlock Say(string text, double size, string colour, bool bold = false) => new()
    {
        Text = text, FontFamily = Words, FontSize = size, Foreground = Paint(colour), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Sign(string glyph, double size, string colour = "#FFFFFF") => new()
    {
        Text = glyph, FontFamily = Signs, FontSize = size, Foreground = Paint(colour), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Tile(string glyph, string colour, double size) => new() { Width = size, Height = size, CornerRadius = new(size / 5), Background = Paint(colour), Child = Sign(glyph, size * 0.55) };

    private static readonly (string Name, string Glyph, string Colour)[] MadeUpApps =
    [
        ("Browser", "\uE774", "#2F7FD8"), ("Files", "\uE8B7", "#D99A2B"), ("Mail", "\uE715", "#3C6FD1"), ("Calendar", "\uE787", "#C8504B"), ("Photos", "\uE8B9", "#7A5BD0"), ("Music", "\uE8D6", "#C2478A"),
        ("Notes", "\uE70B", "#C9A227"), ("Camera", "\uE722", "#4F6D7A"), ("Games", "\uE7FC", "#3D9A5F"), ("Maps", "\uE707", "#2E9C94"), ("Calculator", "\uE8EF", "#596275"), ("Settings", "\uE713", "#6B7280"),
        ("Clock", "\uE823", "#3F7CAC"), ("Videos", "\uE714", "#A64B8C"), ("Books", "\uE82D", "#8A6A4F"), ("Contacts", "\uE77B", "#4C8C6B"), ("Drawing", "\uE790", "#CC6B49"), ("Shop", "\uE719", "#5A6ACF")
    ];

    private static Border StartMenu(double height)
    {
        var apps = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new(0, 14, 0, 0) };
        foreach (var (name, glyph, colour) in MadeUpApps)
        {
            var label = Say(name, 12, "#FFFFFF");
            (label.HorizontalAlignment, label.Margin) = (HorizontalAlignment.Center, new(0, 8, 0, 0));
            apps.Children.Add(new StackPanel { Margin = new(0, 12, 0, 12), Children = { Tile(glyph, colour, 34), label } });
        }
        var recent = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(0, 10, 0, 0) };
        foreach (var (name, when, glyph, colour) in new[] { ("Holiday plans", "Yesterday", "\uE8A5", "#3C6FD1"), ("Shopping list", "2 days ago", "\uE70B", "#C9A227"), ("Beach photo", "Monday", "\uE8B9", "#7A5BD0"), ("Budget", "Last week", "\uE8A5", "#3D9A5F"), ("Playlist", "Last week", "\uE8D6", "#C2478A"), ("Route home", "2 weeks ago", "\uE707", "#2E9C94") })
        {
            var words = new StackPanel { Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Say(name, 13, "#FFFFFF"), Say(when, 12, "#A0A0A0") } };
            recent.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8, 12, 0, 12), Children = { Tile(glyph, colour, 34), words } });
        }
        var search = new Border
        {
            Height = 38, CornerRadius = new(19), Background = Paint("#1B1B1B"), BorderBrush = Paint("#404040"), BorderThickness = new(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(14, 0, 0, 0), Children = { Sign("\uE721", 14, "#A0A0A0"), new Border { Width = 10 }, Say("Search for apps, settings and documents", 13, "#A0A0A0") } }
        };
        var power = Sign("\uE7E8", 16);
        power.HorizontalAlignment = HorizontalAlignment.Right;
        var person = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = Paint("#4A4A4A"), Child = Sign("\uE77B", 15) }, new Border { Width = 12 }, Say("You", 13, "#FFFFFF") } };
        var foot = new Border { Height = 64, Background = Paint("#1C1C1C"), CornerRadius = new(0, 0, 8, 8), Padding = new(48, 0, 48, 0), Child = new Grid { Children = { person, power } } };
        var (pinned, recommended) = (Say("Pinned", 14, "#FFFFFF", bold: true), Say("Recommended", 14, "#FFFFFF", bold: true));
        (pinned.Margin, recommended.Margin) = (new(8, 28, 0, 0), new(8, 44, 0, 0));
        DockPanel.SetDock(foot, Dock.Bottom);
        return new()
        {
            Width = 640, Height = height, CornerRadius = new(8), Background = Paint("#242424"), BorderBrush = Paint("#3A3A3A"), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.35 },
            Child = new DockPanel { Children = { foot, new StackPanel { Margin = new(40, 30, 40, 0), Children = { search, pinned, apps, recommended, recent } } } }
        };
    }

    private static Border TaskBar()
    {
        var middle = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        middle.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new(5), Background = Paint("#383838"), Margin = new(3, 0, 3, 0), Child = Sign("\uE80A", 20, "#62B5F5") });
        foreach (var (_, glyph, colour) in MadeUpApps.Take(5)) middle.Children.Add(new Border { Width = 40, Height = 40, Margin = new(3, 0, 3, 0), Child = Tile(glyph, colour, 26) });
        var (time, day) = (Say(DateTime.Now.ToShortTimeString(), 12, "#FFFFFF"), Say(DateTime.Now.ToShortDateString(), 12, "#FFFFFF"));
        time.HorizontalAlignment = day.HorizontalAlignment = HorizontalAlignment.Right;
        var clock = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 18, 0), Children = { time, day } };
        return new() { Height = 48, Background = Paint("#1C1C1C"), Margin = new(0, 14, 0, 0), Child = new Grid { Children = { middle, clock } } };
    }

    private static DockPanel Named(string name, Image picture, Thickness margin)
    {
        var label = new TextBlock { Text = name, FontFamily = new("Segoe UI Variable Text, Segoe UI"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 14, 0, 0) };
        DockPanel.SetDock(label, Dock.Bottom);
        return new() { Margin = margin, Children = { label, picture } };
    }

    private static void Save(FrameworkElement content, string path, double edge = 40)
    {
        var page = new Border { Background = SamplePanel.Backdrop, Padding = new(edge), Child = content };
        page.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        page.Arrange(new(page.DesiredSize));
        page.UpdateLayout();
        using var file = File.Create(path);
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(Draw(page)) } }.Save(file);
    }
}
