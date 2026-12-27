namespace NotifPanel.Core;

/// <summary>Decides whether a program is a game, from where it is installed and Windows' own list of games.</summary>
public static class Games
{
    private static readonly string[] Folders =
    [
        @"\steamapps\common\", @"\Riot Games\", @"\Epic Games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\GOG Games\",
        @"\EA Games\", @"\Ubisoft Game Launcher\games\", @"\Rockstar Games\"
    ];
    private static readonly string[] NeverGames =
    [
        "explorer", "chrome", "msedge", "firefox", "opera", "brave", "vlc", "spotify", "discord", "obs64", "NotifPanel",
        "wallpaper32", "wallpaper64", "EpicGamesLauncher", "steam", "steamwebhelper"
    ];

    /// <param name="known">Full paths of programs Windows has recognised as games.</param>
    public static bool IsGame(string path, IEnumerable<string> known) =>
        !NeverGames.Contains(Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase) &&
        (Array.Exists(Folders, f => path.Contains(f, StringComparison.OrdinalIgnoreCase)) ||
         known.Contains(path, StringComparer.OrdinalIgnoreCase));
}

/// <summary>Switches to Gaming mode while a game is open, then back to the mode used before.</summary>
public sealed class AutoGaming(AppSettings settings)
{
    public const string ModeId = "gaming";
    private bool _wasPlaying;

    /// <returns>Whether the mode was changed.</returns>
    public bool Update(bool playing)
    {
        playing &= settings.AutoGaming;
        var started = playing && !_wasPlaying;
        _wasPlaying = playing;
        if (started && settings.ActiveModeId is not (ModeId or FocusMode.DoNotDisturbId) && settings.Modes.Exists(m => m.Id == ModeId))
        {
            settings.ModeBeforeGame = settings.ActiveModeId;
            settings.ActiveModeId = ModeId;
            return true;
        }
        if (playing || settings.ModeBeforeGame is not { } before) return false;
        settings.ModeBeforeGame = null;
        if (settings.ActiveModeId != ModeId) return false;
        settings.ActiveModeId = before;
        return true;
    }
}
