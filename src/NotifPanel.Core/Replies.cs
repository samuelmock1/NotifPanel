using System.Text.RegularExpressions;

namespace NotifPanel.Core;

/// <summary>A web address saved for one chat, found again by app and card title.</summary>
public sealed class LinkedChat
{
    public string App { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>The group's name, if it has one, so a group never opens the sender's private chat.</summary>
    public string Subtitle { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>Decides what to open after a reply has been copied. Nothing here contacts any website.</summary>
public static partial class Replies
{
    public const string InstagramInbox = "https://www.instagram.com/direct/inbox/";
    public const string PhoneLink = "ms-phone:";
    private const StringComparison Any = StringComparison.CurrentCultureIgnoreCase;

    public static bool IsInstagram(string app) => app.Contains("Instagram", Any);

    public static bool IsDiscord(string app) => app.Trim().Equals("Discord", Any);

    // "Maya (#general, Game Night)": the link is for the channel, whoever writes in it.
    [GeneratedRegex(@"\(#[^()]+\)\s*$")] private static partial Regex DiscordChannel();
    private static string ChatTitle(string app, string title) =>
        IsDiscord(app) && DiscordChannel().Match(title) is { Success: true } m ? m.Value.Trim() : title.Trim();

    /// <summary>What a link will be used for, in words.</summary>
    public static string ChatName(Notice n) => ChatTitle(n.App, n.Title).Trim('(', ')');

    [GeneratedRegex(@"^/channels/(?:@me|\d+)/\d+")] private static partial Regex DiscordPath();

    /// <summary>A Discord chat's address that opens in the Discord program instead of the browser, or null if it isn't one.</summary>
    public static string? DiscordAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host is "discord.com" or "www.discord.com" or "ptb.discord.com" or "canary.discord.com" && DiscordPath().IsMatch(uri.AbsolutePath)
            ? "discord://-" + DiscordPath().Match(uri.AbsolutePath).Value : null; // Without the message's number, so it opens at the newest.

    private static bool Matches(LinkedChat l, Notice n) => l.App.Equals(n.App, Any)
        && ChatTitle(l.App, l.Title).Equals(ChatTitle(n.App, n.Title), Any) && l.Subtitle.Trim().Equals(n.Subtitle.Trim(), Any);

    public static LinkedChat? FindLink(Notice n, AppSettings settings) => settings.LinkedChats.Find(l => Matches(l, n));

    /// <summary>Every Instagram chat remembered for this name. Different people can have the same one.</summary>
    public static List<string> InstagramChats(Notice n, AppSettings settings) =>
        settings.LinkedChats.Where(l => Matches(l, n)).Select(l => InstagramChatId(l.Url)).OfType<string>().Distinct().ToList();

    /// <summary>The message as it may appear in the chat: whole, or without a "Name: " in front. No spaces, so line breaks don't matter.</summary>
    public static List<string> MessageForms(Notice n)
    {
        static string Plain(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))).TrimEnd('…', '.');
        var forms = new List<string> { Plain(n.Text) };
        var colon = n.Text.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0) forms.Add(Plain(n.Text[(colon + 2)..]));
        forms.RemoveAll(f => f.Length == 0);
        return forms;
    }

    public static bool IsInstagramSite(Uri uri) => uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host == "instagram.com" || uri.Host.EndsWith(".instagram.com", StringComparison.Ordinal));

    /// <summary>The chat's id from an address like instagram.com/direct/t/123, or null if it isn't one chat.</summary>
    public static string? InstagramChatId(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsInstagramSite(uri)
        && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is ["direct", "t", var id, ..] ? id : null;

    public static string InstagramChat(string id) => $"https://www.instagram.com/direct/t/{id}/";

    /// <summary>
    /// The linked chat if there is one, else Instagram's inbox for Instagram and Phone Link for everything
    /// else from the phone. Null means only copy: it came from an ordinary Windows program.
    /// </summary>
    public static string? WhatToOpen(Notice n, AppSettings settings)
    {
        // Checked again here because the settings file can be edited by hand.
        if (FindLink(n, settings) is { } link && UrlProblem(n.App, link.Url) == null) return link.Url;
        if (IsInstagram(n.App)) return InstagramInbox;
        return NoticeParser.IsFromPhone(n.SourceApp) ? PhoneLink : null;
    }

    /// <summary>What's wrong with a pasted address, or null if it can be used.</summary>
    public static string? UrlProblem(string app, string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0)
            return "Please paste the whole web address, starting with https://";
        if (IsInstagram(app) && !IsInstagramSite(uri))
            return "That isn't an instagram.com address.";
        return null;
    }

    public static void Link(Notice n, string url, AppSettings settings)
    {
        // Several people can share a name, so Instagram chats are added. For other apps the new address replaces the old one.
        settings.LinkedChats.RemoveAll(l => Matches(l, n) && (!IsInstagram(n.App) || InstagramChatId(l.Url) is not { } id || id == InstagramChatId(url)));
        settings.LinkedChats.Add(new LinkedChat { App = n.App, Title = n.Title.Trim(), Subtitle = n.Subtitle.Trim(), Url = url.Trim() });
    }
}
