using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>One colour in the studio's list.</summary>
public sealed class ColourVm(string key, string words) : Observable
{
    private Color _colour;
    public string Key { get; } = key;
    public string Words { get; } = words;
    public Color Colour { get => _colour; set { Set(ref _colour, value); Raise(nameof(Brush)); } }
    public Brush Brush => new SolidColorBrush(_colour);
}

public sealed record IconVm(string App, ImageSource Picture, bool IsChanged);

/// <summary>Make a theme of your own: start from any other, change it, and see it on a real panel with made-up messages.</summary>
public partial class StudioWindow : Window
{
    private readonly AppHost _host;
    private readonly SamplePanel _sample;
    private readonly List<ColourVm> _colours = Theme.ColourNames.Select(c => new ColourVm(c.Key, c.Words)).ToList();
    private Theme _draft = Theme.Default;
    private bool _ready, _changed;

    public StudioWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        _sample = new SamplePanel(host);
        PreviewFrame.Child = _sample.View;
        Colours.ItemsSource = _colours;
        var layouts = new Dictionary<Shape, string>
        {
            [Shape.Default] = "Cards", [Shape.Rail] = "Rail: a timeline", [Shape.Islands] = "Islands: floating pieces",
            [Shape.Bubbles] = "Bubbles: like a chat", [Shape.Hud] = "HUD: like a game", [Shape.Binder] = "Binder: tabs down the side"
        };
        foreach (var t in Themes.Offered) layouts.TryAdd(t.Shape, $"{t.Name}: with its picture");
        Layout.ItemsSource = layouts;
        HeadFont.ItemsSource = BodyFont.ItemsSource = LabelFont.ItemsSource = Theme.Fonts;
        ListThemes(host.Settings.ThemeId);
        Closing += (_, e) =>
        {
            if (!_changed || host.Quiet) return;
            var answer = MessageBox.Show(this, "Save your theme before closing?", "Theme studio", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Keep(asNew: !IsOwn))) e.Cancel = true;
        };
        Closed += (_, _) => AppIcons.Use(Themes.Now.Icons, host.IconFolder);
    }

    private bool IsOwn => _host.Settings.OwnThemes.Exists(t => t.Id == _draft.Id);

    private void ListThemes(string choose)
    {
        From.ItemsSource = Themes.Offered.Concat(_host.Settings.OwnThemes).ToList();
        From.SelectedValue = Theme.Find(choose, _host.Settings.OwnThemes).Id;
    }

    private void FromChanged(object sender, RoutedEventArgs e) { if (From.SelectedItem is Theme) Start(); }
    private void Undo(object sender, RoutedEventArgs e) => Start();

    private void Start()
    {
        var from = (Theme)From.SelectedItem;
        var own = _host.Settings.OwnThemes.Contains(from);
        _draft = from.Copy(from.Id, own ? from.Name : $"My {from.Name}");
        _ready = false;
        ThemeName.Text = _draft.Name;
        foreach (var c in _colours) c.Colour = Themes.ToColour(_draft.Colour(c.Key));
        (LightBoxes.IsChecked, Layout.SelectedValue, PanelRound.Value, CardRound.Value) = (_draft.Light, _draft.Shape, _draft.PanelCorner, _draft.CardCorner);
        (HeadFont.SelectedItem, BodyFont.SelectedItem, LabelFont.SelectedItem) = (_draft.HeadFont, _draft.BodyFont, _draft.LabelFont);
        if (Colours.SelectedItem == null) Colours.SelectedIndex = 3;
        ShowColour();
        DeleteButton.Visibility = SaveButton.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        SaveNew.Content = own ? "Save as a new theme" : "Save and use";
        Strong.Value = _draft.PictureStrength * 100;
        ShowPicture();
        ListIcons();
        _ready = true;
        _changed = false;
        Show(_draft);
    }

    private void Show(Theme theme)
    {
        Themes.ApplyTo(_sample.View, theme);
        var hard = theme.HardToRead();
        Warnings.Text = hard.Count == 0 ? theme.Picture.Length > 0 && theme.PictureStrength > 0.6 ? "Your picture is strong. Text written straight on it may be hard to read." : "" : $"Hard to read: {string.Join(", ", hard.Take(3)).ToLowerInvariant()}{(hard.Count > 3 ? $" and {hard.Count - 3} more" : "")}.";
    }

    private void Edited(object sender, RoutedEventArgs e) => Take();
    private void Slid2(object sender, RoutedPropertyChangedEventArgs<double> e) => Take();

    /// <summary>Read every control into the theme, and show it.</summary>
    private void Take()
    {
        if (!_ready) return;
        _draft.Name = ThemeName.Text.Trim();
        foreach (var c in _colours) _draft.Colours[c.Key] = c.Colour.ToString();
        (_draft.Light, _draft.Shape, _draft.PanelCorner, _draft.CardCorner) = (LightBoxes.IsChecked == true, (Shape)Layout.SelectedValue, Math.Round(PanelRound.Value), Math.Round(CardRound.Value));
        (_draft.HeadFont, _draft.BodyFont, _draft.LabelFont) = ((string)HeadFont.SelectedItem, (string)BodyFont.SelectedItem, (string)LabelFont.SelectedItem);
        _draft.PictureStrength = Strong.Value / 100;
        _changed = true;
        Show(_draft);
    }

    private void ColourChosen(object sender, SelectionChangedEventArgs e) { if (_ready) ShowColour(); }

    private void ShowColour(bool code = true)
    {
        if (Colours.SelectedItem is not ColourVm c) return;
        var was = _ready;
        _ready = false;
        var (h, s, v) = ToHsv(c.Colour);
        if (s > 0 && v > 0) Hue.Value = h; // Grey has no colour of its own, so leave the slider where it is.
        (Strength.Value, Bright.Value, Solid.Value) = (s * 100, v * 100, c.Colour.A);
        if (code) Code.Text = c.Colour.A == 255 ? $"#{c.Colour.ToString()[3..]}" : c.Colour.ToString();
        _ready = was;
    }

    private void Slid(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || Colours.SelectedItem is not ColourVm c) return;
        c.Colour = FromHsv(Hue.Value, Strength.Value / 100, Bright.Value / 100, (byte)Solid.Value);
        _ready = false;
        Code.Text = c.Colour.A == 255 ? $"#{c.Colour.ToString()[3..]}" : c.Colour.ToString();
        _ready = true;
        Take();
    }

    private void CodeTyped(object sender, TextChangedEventArgs e)
    {
        if (!_ready || Colours.SelectedItem is not ColourVm c || Contrast.Read(Code.Text) == null) return;
        c.Colour = Themes.ToColour(Code.Text);
        ShowColour(code: false);
        Take();
    }

    internal static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, most = Math.Max(r, Math.Max(g, b)), least = Math.Min(r, Math.Min(g, b)), by = most - least;
        var h = by == 0 ? 0 : most == r ? 60 * ((g - b) / by) : most == g ? 60 * ((b - r) / by + 2) : 60 * ((r - g) / by + 4);
        return (h < 0 ? h + 360 : h, most == 0 ? 0 : by / most, most);
    }

    internal static Color FromHsv(double h, double s, double v, byte alpha)
    {
        byte Part(double n)
        {
            var k = (n + h / 60) % 6;
            return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)))));
        }
        return Color.FromArgb(alpha, Part(5), Part(3), Part(1));
    }

    private void ListIcons()
    {
        AppIcons.Use(_draft.Icons, _host.IconFolder);
        var apps = _host.Center.AppsSeen.Concat(["Messages", "Instagram", "WhatsApp", "Discord", "Gmail", "Calendar"]).Concat(_draft.Icons.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order();
        Icons.ItemsSource = apps.Select(a => new IconVm(a, AppIcons.For(a), _draft.Icons.ContainsKey(a))).ToList();
        _sample.Fill();
    }

    private void ChangeIcon(object sender, RoutedEventArgs e)
    {
        var app = ((IconVm)((FrameworkElement)sender).DataContext).App;
        Choose($"A picture for {app}", file => UseIcon(app, file));
    }

    private void Choose(string title, Action<string> use)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico" };
        if (dialog.ShowDialog(this) != true) return;
        try { use(dialog.FileName); }
        catch (Exception problem) when (problem is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException or ArgumentException)
        {
            MessageBox.Show(this, "That picture couldn't be opened. Please try another one.", "Theme studio");
        }
    }

    /// <summary>Keep a small copy, so the original can be moved or deleted.</summary>
    internal void UseIcon(string app, string file)
    {
        _draft.Icons[app] = Import(file, 128, square: true);
        _changed = true;
        ListIcons();
    }

    internal void UsePicture(string file)
    {
        _draft.Picture = Import(file, 1600, square: false);
        ShowPicture();
        Take();
    }

    /// <returns>The name of the copy in the icon folder.</returns>
    private string Import(string file, int most, bool square)
    {
        BitmapSource picture;
        ushort turn = 1;
        using (var stream = File.OpenRead(file))
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth)!;
            picture = frame;
            // Phone photos are often saved sideways, with a note saying which way is up.
            try { if ((frame.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}") is ushort t) turn = t; }
            catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or IOException) { }
        }
        if (square)
        {
            var side = Math.Min(picture.PixelWidth, picture.PixelHeight);
            picture = new CroppedBitmap(picture, new((picture.PixelWidth - side) / 2, (picture.PixelHeight - side) / 2, side, side));
        }
        var scale = Math.Min(1, (double)most / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var change = new TransformGroup { Children = { new ScaleTransform(scale, scale), new RotateTransform(turn switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }) } };
        picture = new TransformedBitmap(picture, change);
        BitmapEncoder save = square ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
        save.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(_host.IconFolder);
        var name = Guid.NewGuid().ToString("N") + (square ? ".png" : ".jpg");
        using (var stream = File.Create(Path.Combine(_host.IconFolder, name))) save.Save(stream);
        return name;
    }

    private void ShowPicture()
    {
        PictureNow.Text = _draft.Picture.Length > 0 ? "Your picture is behind the panel." : "None yet.";
        NoPicture.IsEnabled = Strong.IsEnabled = _draft.Picture.Length > 0;
    }

    private void ChoosePicture(object sender, RoutedEventArgs e) => Choose("A picture for behind the panel", UsePicture);

    private void RemovePicture(object sender, RoutedEventArgs e)
    {
        _draft.Picture = "";
        ShowPicture();
        Take();
    }

    private void OriginalIcon(object sender, RoutedEventArgs e)
    {
        _draft.Icons.Remove(((IconVm)((FrameworkElement)sender).DataContext).App);
        _changed = true;
        ListIcons();
    }

    private void Save(object sender, RoutedEventArgs e) { if (Keep(asNew: false)) Close(); }
    private void SaveAsNew(object sender, RoutedEventArgs e) { if (Keep(asNew: true)) Close(); }

    internal bool Keep(bool asNew)
    {
        var own = _host.Settings.OwnThemes;
        var name = _draft.Name.Length > 0 ? _draft.Name : "My theme";
        // Two themes with one name would be hard to tell apart.
        for (var i = 2; Theme.BuiltIn.Concat(own).Any(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase) && (asNew || t.Id != _draft.Id)); i++) name = $"{_draft.Name} {i}";
        var saved = _draft.Copy(asNew ? "own-" + Guid.NewGuid().ToString("N") : _draft.Id, name);
        var at = own.FindIndex(t => t.Id == saved.Id);
        if (at >= 0) own[at] = saved; else own.Add(saved);
        _host.Settings.ThemeId = saved.Id;
        _changed = false;
        Finish();
        return true;
    }

    private void Delete(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Delete “{_draft.Name}”? This can't be undone.", "Theme studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _changed = false;
        _host.DeleteTheme(_draft.Id);
        ListThemes(Theme.Default.Id);
        AppIcons.Use(Themes.Now.Icons, _host.IconFolder);
    }

    private void Finish()
    {
        _host.Apply();
        AppIcons.Use(Themes.Now.Icons, _host.IconFolder);
        _host.PanelVm.NewIcons();
        _host.TidyPictures();
    }

    /// <summary>For tests: change one colour.</summary>
    internal void TestColour(string key, string code)
    {
        Colours.SelectedItem = _colours.Find(c => c.Key == key);
        Code.Text = code;
    }

    internal string TestWarning => Warnings.Text;
    internal void TestStart(string id) => From.SelectedValue = id;
}
