using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>The real panel's contents with made-up messages, for showing what a theme looks like.</summary>
public sealed class SamplePanel
{
    private readonly PanelVm _vm = new();
    internal PanelVm Vm => _vm;
    internal HeroView Hero { get; }
    public Grid View { get; } = new() { IsHitTestVisible = false, Focusable = false };

    public SamplePanel(AppHost host)
    {
        var panel = new PanelWindow(host); // Never shown itself; its contents are borrowed.
        Hero = panel.Hero;
        Hero.AlwaysPicture = true;
        var content = (FrameworkElement)panel.Content;
        panel.Content = null;
        View.Resources = panel.Resources;
        View.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "AppFont");
        content.DataContext = _vm;
        View.Children.Add(content);
        _vm.PhoneBattery = 78;
        _vm.ModeText = "Mode: Study";
        _vm.OrderText = Menus.OrderName(PanelOrder.ByApp);
        _vm.MuteText = "Pop-ups are muted, 14:32 left";
        (_vm.MuteLeft, _vm.MuteTime) = (0.73, "14:32 left");
        _vm.MuteBar = Enumerable.Range(0, 15).Select(i => i < 11).ToList();
        _vm.ShowChoices(new AppSettings { ActiveModeId = "study" });
        Fill();
    }

    /// <summary>Without the reply and the mute, for the README.</summary>
    internal void Calm()
    {
        (_vm.ModeText, _vm.MuteText, _vm.MuteBar) = ("Mode: Off", "", []);
        (_vm.MuteLeft, _vm.MuteTime) = (0, "");
        _vm.ShowChoices(new AppSettings());
        if (_vm.Groups[0].Cards[0] is { } first) (first.IsReplying, first.ReplyText) = (false, "");
    }

    /// <summary>Makes the cards again, so changed icons show.</summary>
    public void Fill()
    {
        var now = DateTimeOffset.Now;
        Notice N(string app, string title, string text, int ago) =>
            new() { Key = $"sample-{app}-{ago}", SourceApp = "Phone Link", App = app, Title = title, Text = text, Time = now.AddMinutes(-ago), IsDemo = true };
        _vm.Show([], PanelOrder.ByApp, [], _ => false);
        _vm.Show([N("Messages", "Mum", "Are you coming for dinner on Sunday?", 2), N("Messages", "Karl Ye", "Running 10 min late, sorry!", 9), N("Instagram", "Weekend plans with Negative Dogs", "Anish: who's driving?", 14),
            N("Discord", "Eli", "anyone on tonight? need one more", 21), N("Gmail", "Your parcel is on its way", "Estimated delivery: tomorrow", 40)], PanelOrder.ByApp, [], _ => false);
        if (_vm.Groups[0].Cards[0] is { } first) (first.IsReplying, first.ReplyText) = (true, "On my way!");
        _vm.Seen();
    }

    public static Brush Backdrop { get; } = new LinearGradientBrush(Color.FromRgb(0x4A, 0x6C, 0x8C), Color.FromRgb(0x8C, 0x6A, 0x7A), 45);
}

/// <summary>A theme in the list in Settings, with a picture of the panel at its real size.</summary>
public sealed class ThemeVm(Theme theme) : Observable
{
    // Drawn once per look; changing a theme gives it a new picture.
    private static readonly Dictionary<string, BitmapSource> Drawn = [];
    private BitmapSource? _picture;
    public Theme Theme { get; } = theme;
    public bool IsOwn => Theme.BuiltIn.All(t => t.Id != Theme.Id);
    public string Id => Theme.Id;
    public string Name => Theme.Name;
    public string About => Theme.Id switch
    {
        "default" => "Clean, dark and simple", "rail" => "A timeline down the side", "islands" => "Separate, rounded boxes",
        "bubbles" => "Light, like a chat app", "hud" => "Angular, like a game", "binder" => "Light, with a tab for each app",
        "clocktower" => "The clock is your mute timer, and messages are a staircase", "lotus" => "Leaves on a golden stem, with lily pads for buttons", "wisteria" => "Light, with flowers on vines and messages like raindrops", "sakura" => "Paper slips on a branch, ribbons and a folding fan", _ => "Made by you"
    };
    private bool _isInUse;
    public bool IsInUse { get => _isInUse; set => Set(ref _isInUse, value); }
    public BitmapSource? Picture { get => _picture; private set => Set(ref _picture, value); }

    public static async Task DrawAsync(AppHost host, IReadOnlyList<ThemeVm> themes)
    {
        var missing = new List<(ThemeVm Vm, string Look)>();
        foreach (var t in themes)
        {
            var look = JsonSerializer.Serialize(t.Theme);
            if (Drawn.TryGetValue(look, out var known)) t.Picture = known; else missing.Add((t, look));
        }
        if (missing.Count == 0) return;
        var sample = new SamplePanel(host);
        var frame = new Border { Background = SamplePanel.Backdrop, Child = sample.View, Width = 400, Height = 620 };
        var window = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = frame };
        Native.ShowQuietly(window); // Far off-screen.
        // As sharp as the sharpest monitor.
        var scale = Math.Max(1, Monitors.All().Max(m => m.Scale));
        try
        {
            foreach (var (vm, look) in missing)
            {
                Themes.ApplyTo(sample.View, vm.Theme);
                AppIcons.Use(vm.Theme.Icons, host.IconFolder);
                sample.Fill();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var picture = new RenderTargetBitmap((int)(400 * scale), (int)(620 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                picture.Render(frame);
                picture.Freeze();
                vm.Picture = Drawn[look] = picture;
            }
        }
        finally
        {
            window.Close();
            AppIcons.Use(Themes.Now.Icons, host.IconFolder);
            host.PanelVm.NewIcons();
        }
    }
}
