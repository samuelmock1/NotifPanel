using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotifPanel.Core;
using Windows.Media.Control;

namespace NotifPanel;

/// <summary>What the iPhone is playing.</summary>
public sealed record PhoneMusic(string Title, string Artist, bool Playing);

public enum MusicButton { PlayPause, Next, Previous }

/// <summary>One player in the music widget: something on the PC, or the iPhone.</summary>
public sealed class MusicVm(string from, Func<MusicButton, Task> press) : Observable
{
    private string _title = "", _artist = "";
    private bool _playing;
    private ImageSource? _cover;
    public string From { get; } = from;
    public string Title { get => _title; set => Set(ref _title, value); }
    public string Artist { get => _artist; set { Set(ref _artist, value); Raise(nameof(Line)); } }
    public string Line => Artist.Length > 0 ? $"{Artist}  ·  {From}" : From;
    public bool Playing { get => _playing; set { Set(ref _playing, value); Raise(nameof(PlayIcon)); } }
    public string PlayIcon => Playing ? "\uE769" : "\uE768";
    public ImageSource? Cover { get => _cover; set { Set(ref _cover, value); Raise(nameof(HasCover)); } }
    public bool HasCover => Cover != null;
    public Task Press(MusicButton button) => press(button);
}

/// <summary>
/// Shows and controls what's playing on this PC (as Windows' own volume pop-up does) and on the iPhone. Kept in memory
/// only. A paused player stays for ten minutes, so it can be started again.
/// </summary>
public sealed class MusicWidget
{
    private const long KeepPaused = 10 * 60_000;
    private readonly AppHost _host;
    private readonly SameSong _same = new();
    private readonly MusicVm _pc, _phone;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string _lastPlayer = "", _coverOf = "";
    private long _pcPlayed = -KeepPaused, _phonePlayed = -KeepPaused;
    private bool _busy;

    public PhoneMusic? Phone { get; set; }

    public MusicWidget(AppHost host)
    {
        _host = host;
        _pc = new("This PC", async b =>
        {
            if (_session is not { } s) return;
            _ = b switch { MusicButton.Next => await s.TrySkipNextAsync(), MusicButton.Previous => await s.TrySkipPreviousAsync(), _ => await s.TryTogglePlayPauseAsync() };
        });
        _phone = new("iPhone", b => host.PressOnPhone(b));
    }

    /// <summary>Call about once a second while the panel is open.</summary>
    public async Task RefreshAsync()
    {
        if (_busy || _host.IsTest) return;
        if (!_host.Settings.Music) { _host.PanelVm.ShowMusic([]); return; }
        _busy = true;
        try
        {
            var shown = new List<MusicVm>();
            var pc = await ReadPcAsync();
            if (pc) shown.Add(_pc);
            if (Phone is { Title.Length: > 0 } p)
            {
                if (p.Playing) _phonePlayed = Environment.TickCount64;
                (_phone.Title, _phone.Artist, _phone.Playing) = (p.Title, p.Artist, p.Playing);
                var phone = Environment.TickCount64 - _phonePlayed < KeepPaused;
                if (phone) shown.Add(_phone);
                var matches = pc && SameSong.Matches(_pc.Title, _pc.Artist, p.Title, p.Artist);
                _phone.Cover = matches ? _pc.Cover : null; // The iPhone doesn't send covers.
                if (pc && phone)
                {
                    var (showPc, showPhone) = _same.Choose(matches, _pc.Playing, p.Playing);
                    if (!showPc) shown.Remove(_pc);
                    if (!showPhone) shown.Remove(_phone);
                }
            }
            _host.PanelVm.ShowMusic(shown);
        }
        finally { _busy = false; }
    }

    /// <summary>For tests on a real PC: what was found, without any names.</summary>
    internal async Task<string> TestAsync() =>
        $"PC music found {await ReadPcAsync()}, playing {_pc.Playing}, artist {_pc.Artist.Length > 0}, cover {_pc.HasCover}; iPhone answered {Phone != null}, song {Phone?.Title.Length > 0}, playing {Phone?.Playing}";

    private async Task<bool> ReadPcAsync()
    {
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            static bool Plays(GlobalSystemMediaTransportControlsSession s) => s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var all = _manager.GetSessions();
            var playing = all.Where(Plays).ToList();
            _session = playing.Find(s => s.SourceAppUserModelId == _lastPlayer) ?? playing.FirstOrDefault()
                ?? (Environment.TickCount64 - _pcPlayed < KeepPaused ? all.FirstOrDefault(s => s.SourceAppUserModelId == _lastPlayer) : null);
            if (_session == null) return false;
            _lastPlayer = _session.SourceAppUserModelId;
            if (playing.Count > 0) _pcPlayed = Environment.TickCount64;
            var now = await _session.TryGetMediaPropertiesAsync();
            if (string.IsNullOrEmpty(now.Title)) return false;
            (_pc.Title, _pc.Artist, _pc.Playing) = (now.Title, now.Artist ?? "", playing.Count > 0);
            var song = $"{_lastPlayer}\n{now.Title}\n{now.Artist}";
            if (song != _coverOf || _pc.Cover == null)
            {
                // The picture often arrives a little after the title, so keep trying until there is one.
                _pc.Cover = await CoverAsync(now.Thumbnail);
                _coverOf = song;
            }
            return true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or InvalidOperationException) { return false; } // The player just closed.
    }

    private static async Task<ImageSource?> CoverAsync(Windows.Storage.Streams.IRandomAccessStreamReference? picture)
    {
        if (picture == null) return null;
        try
        {
            using var opened = await picture.OpenReadAsync();
            using var copy = new MemoryStream();
            await opened.AsStreamForRead().CopyToAsync(copy);
            if (copy.Length == 0) return null;
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            (image.CacheOption, image.DecodePixelHeight, image.StreamSource) = (BitmapCacheOption.OnLoad, 96, copy);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or System.Runtime.InteropServices.COMException) { return null; }
    }
}
