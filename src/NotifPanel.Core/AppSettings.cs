using System.Text.Json.Serialization;

namespace NotifPanel.Core;

public enum SourceKind { Demo, Windows }
public enum PanelEdge { Left, Right }
public enum PanelOrder { ByApp, ByTime }
/// <summary>How a card or pop-up is laid out.</summary>
public enum CardLook { Standard, BigIcon, Compact }

/// <summary>Everything saved in settings.json.</summary>
public sealed class AppSettings
{
    public SourceKind Source { get; set; } = SourceKind.Demo;
    /// <summary>With real notifications: read the iPhone over Bluetooth instead of relying on Phone Link.</summary>
    public bool IPhoneDirect { get; set; } = true;
    public int DemoEverySeconds { get; set; } = 20;
    public List<string> PhoneApps { get; set; } = [.. NoticeParser.DefaultPhoneApps];

    public string Hotkey { get; set; } = "F12";
    /// <summary>Windows' own identifier for the monitor. Empty means the main one.</summary>
    public string MonitorId { get; set; } = "";
    public PanelEdge Edge { get; set; } = PanelEdge.Right;
    /// <summary>Cards grouped by app, or one list with the newest first.</summary>
    public PanelOrder Order { get; set; } = PanelOrder.ByApp;
    /// <summary>Apps whose cards are folded away under their heading.</summary>
    public List<string> CollapsedApps { get; set; } = [];
    /// <summary>Instagram group chats get their own heading, which can be folded.</summary>
    public bool FoldGroupChats { get; set; } = true;
    /// <summary>Names of the group chats folded away now.</summary>
    public List<string> CollapsedChats { get; set; } = [];
    public bool CloseOnClickAway { get; set; } = true;
    /// <summary>Dismissing a card here also removes it from Windows' notification centre.</summary>
    public bool AlsoRemoveFromWindows { get; set; }

    public DateTimeOffset? MutedUntil { get; set; }
    /// <summary>People and apps muted for a while.</summary>
    public List<TimedMute> TimedMutes { get; set; } = [];

    public CardLook PanelLook { get; set; } = CardLook.Standard;
    public CardLook PopUpLook { get; set; } = CardLook.Standard;

    public string ThemeId { get; set; } = Theme.Default.Id;
    /// <summary>Themes made in the studio.</summary>
    public List<Theme> OwnThemes { get; set; } = [];

    /// <summary>A small arrow on each card opens the reply box, instead of the box always showing.</summary>
    public bool ReplyArrow { get; set; } = true;

    public bool StartWithWindows { get; set; } = true;

    /// <summary>Small pop-ups from this app for new notifications.</summary>
    public bool Banners { get; set; } = true;
    public int BannerSeconds { get; set; } = 6;
    public PopUpStyle PopUpStyle { get; set; } = PopUpStyle.Banners;
    /// <summary>While Gaming mode is on. Empty means the same as usual.</summary>
    public PopUpStyle? GamingPopUpStyle { get; set; }
    public PopUpSide FeedSide { get; set; } = PopUpSide.Right;
    public PopUpSide PillSide { get; set; } = PopUpSide.Centre;
    /// <summary>How far down the kill feed and the pill start, e.g. to stay below a game's own.</summary>
    public int PopUpTop { get; set; }
    /// <summary>The pill goes away completely while nothing is new.</summary>
    public bool PillHides { get; set; }

    public List<FocusMode> Modes { get; set; } = FocusMode.Defaults();
    public string ActiveModeId { get; set; } = FocusMode.OffId;

    /// <summary>Turn Gaming mode on by itself while a game is open.</summary>
    public bool AutoGaming { get; set; } = true;
    /// <summary>The mode to go back to after a game. Empty unless Gaming mode came on by itself.</summary>
    public string? ModeBeforeGame { get; set; }
    /// <summary>People who get through every focus mode and "mute everything".</summary>
    public List<string> Vips { get; set; } = [];

    /// <summary>List messages that look urgent first.</summary>
    public bool Urgent { get; set; } = true;
    /// <summary>These also get through mutes, quiet hours and focus modes.</summary>
    public List<string> UrgentWords { get; set; } = ["urgent", "asap", "emergency"];

    /// <summary>No pop-ups between these times every day.</summary>
    public bool QuietHours { get; set; }
    public TimeOnly QuietFrom { get; set; } = new(22, 0);
    public TimeOnly QuietTo { get; set; } = new(7, 0);

    /// <summary>Open the panel beside the Start menu, and close it with it.</summary>
    public bool OpenWithStart { get; set; } = true;
    /// <summary>Show how busy the PC is.</summary>
    public bool PcHealth { get; set; } = true;
    /// <summary>Show the last few texts copied. Off at first: people copy passwords.</summary>
    public bool Clipboard { get; set; }
    /// <summary>Move Start sideways while the panel opens with it, so both are in the middle.</summary>
    public bool CentreWithStart { get; set; } = true;
    /// <summary>Clicking the clock, and Windows+N, open the panel instead of Windows' own notifications.</summary>
    public bool ReplaceClock { get; set; } = true;
    /// <summary>Starting the app by hand, or from the taskbar, opens it as a window rather than as the panel at the side.</summary>
    public bool OpensAsWindow { get; set; } = true;
    /// <summary>Where that window was last time.</summary>
    public Box? WindowPlace { get; set; }
    public List<StartPlace> StartPlaces { get; set; } = [];
    /// <summary>Show what is playing.</summary>
    public bool Music { get; set; } = true;
    /// <summary>Go online for the weather. Off unless the user switches it on.</summary>
    public bool Weather { get; set; }
    public Place? WeatherPlace { get; set; }
    /// <summary>Go online for Google Calendar. Off unless the user switches it on.</summary>
    public bool Calendar { get; set; }
    public DateTimeOffset? TimerEnds { get; set; }
    public int TimerMinutes { get; set; }

    /// <summary>Save history on this PC, encrypted.</summary>
    public bool KeepHistory { get; set; } = true;

    public List<FilterRule> Rules { get; set; } = [];
    /// <summary>How many entries the hidden notifications list keeps.</summary>
    public int HiddenLimit { get; set; } = 200;

    public List<LinkedChat> LinkedChats { get; set; } = [];

    /// <summary>The mode in use; "Off" if the chosen one no longer exists.</summary>
    [JsonIgnore]
    public FocusMode ActiveMode => Modes.Find(m => m.Id == ActiveModeId) ?? Off;

    private static readonly FocusMode Off = new() { Id = FocusMode.OffId, Name = "Off" };
}
