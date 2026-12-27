using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Shows one Instagram chat with a reply already typed in, on another monitor and without taking the keyboard.
/// It never sends: the user presses Enter in the chat, and the window then closes itself.
/// </summary>
public partial class ChatWindow : Window
{
    /// <summary>For tests: this page is shown instead of Instagram, which is then never contacted.</summary>
    internal static string? TestPage { get; set; }

    private readonly AppHost _host;
    private readonly Notice _notice;
    private readonly string _reply;
    private readonly List<string> _chats; // Everyone remembered under this name.
    private readonly Stopwatch _clock = new();
    private int _next;
    private string? _trying; // The remembered chat being checked now.
    private bool _arrived;
    private readonly nint _backTo;
    private readonly CancellationTokenSource _stop = new();
    private string? _filledChat; // The chat the reply was put into.
    private bool _filling;

    public bool Sent { get; private set; }
    /// <summary>The built-in browser didn't start.</summary>
    public bool Failed { get; set; }
    internal string? Address => Web.CoreWebView2?.Source;
    internal string StatusText => Status.Text;

    /// <param name="backTo">The window (e.g. a game) that gets the keyboard back after sending.</param>
    public ChatWindow(AppHost host, Notice notice, string reply, nint backTo)
    {
        (_host, _notice, _reply, _backTo) = (host, notice, reply, backTo);
        _chats = Replies.InstagramChats(notice, host.Settings);
        InitializeComponent();
        var group = notice.Subtitle.Length > 0 ? $" in {notice.Subtitle}" : "";
        Heading.Text = $"Reply to {notice.Title}{group}";
        UseChat.Content = "This is the right chat. Put my reply here";
        SourceInitialized += (_, _) => Native.MatchTitleBar(this);
        Activated += (_, _) => Web.Focus(); // So Enter works straight after clicking anywhere in the window.
        Closed += (_, _) => { _stop.Cancel(); Web.Dispose(); };
    }

    public static string ProfileFolder(AppHost host) => Path.Combine(host.DataFolder, "instagram");

    public async Task StartAsync()
    {
        var monitor = Monitors.AwayFrom(_backTo, _host.Settings.MonitorId);
        int width = Math.Min((int)(480 * monitor.Scale), monitor.Work.Right - monitor.Work.Left);
        int height = Math.Min((int)(780 * monitor.Scale), monitor.Work.Bottom - monitor.Work.Top);
        Native.Place(this, _host.Quiet ? Native.FarAway : monitor.Work.Right - width, monitor.Work.Bottom - height, width, height);
        if (_host.Quiet)
        {
            // Keep test windows out of Alt+Tab and the taskbar, so nobody lands on one by accident.
            ShowInTaskbar = false;
            Native.MakeToolWindow(this, neverFocus: true);
        }
        Show();

        var environment = await CoreWebView2Environment.CreateAsync(null, ProfileFolder(_host));
        await Web.EnsureCoreWebView2Async(environment);
        var core = Web.CoreWebView2;
        core.IsMuted = true;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny; // No camera, microphone or pop-ups.
        core.NavigationStarting += (_, e) => e.Cancel = !IsHttps(e.Uri);
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (IsHttps(e.Uri) && !_host.IsTest) Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
        };
        if (_host.IsTest)
        {
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = environment.CreateWebResourceResponse(
                new MemoryStream(Encoding.UTF8.GetBytes(TestPage ?? "")), 200, "OK", "Content-Type: text/html; charset=utf-8");
        }
        // Lets the message box accept text while another window has the real keyboard.
        await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", """{"enabled":true}""");
        TryNext();
        _ = WatchAsync();
    }

    /// <summary>Open the next chat remembered for this name, or the inbox if there are none.</summary>
    private void TryNext()
    {
        _trying = _next < _chats.Count ? _chats[_next++] : null;
        _arrived = false;
        GoToChat();
    }

    private void GoToChat()
    {
        _clock.Restart();
        Web.CoreWebView2.Navigate(_trying is { } chat ? Replies.InstagramChat(chat) : Replies.InstagramInbox);
    }

    private static bool IsHttps(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private sealed record PageState(bool Login, bool Box, string Text, bool Sent);

    // Runs in the page. Only looks at the message box, and notes when a real Enter or click empties it.
    private const string Look = """
        (() => {
          const box = () => [...document.querySelectorAll('[contenteditable="true"][role="textbox"]')].filter(b => b.offsetParent).pop();
          const text = () => (box()?.innerText ?? '').trim();
          if (!window.__notifPanel) {
            const s = window.__notifPanel = { at: 0, path: '' };
            const note = e => { if (e.isTrusted && text()) { s.at = Date.now(); s.path = location.pathname; } };
            document.addEventListener('keydown', e => { if (e.key === 'Enter' && !e.shiftKey && !e.isComposing && box()?.contains(e.target)) note(e); }, true);
            document.addEventListener('click', e => { if (!box()?.contains(e.target)) note(e); }, true);
          }
          const s = window.__notifPanel;
          return { Login: !!document.querySelector('input[type="password"]'), Box: !!box(), Text: text(),
                   Sent: !!box() && !text() && Date.now() - s.at < 1500 && s.path === location.pathname };
        })()
        """;

    private const string FocusBox = """
        (() => {
          const box = [...document.querySelectorAll('[contenteditable="true"][role="textbox"]')].filter(b => b.offsetParent).pop();
          if (!box) return;
          box.focus();
          const range = document.createRange(); range.selectNodeContents(box); range.collapse(false);
          const selection = getSelection(); selection.removeAllRanges(); selection.addRange(range);
        })()
        """;

    private async Task<PageState?> LookAsync() =>
        JsonSerializer.Deserialize<PageState?>(await Web.CoreWebView2.ExecuteScriptAsync(Look));


    /// <summary>Whether the message being answered is in the open chat. This tells apart people, and unnamed groups, with the same name.</summary>
    private async Task<bool> SeesMessageAsync()
    {
        var forms = Replies.MessageForms(_notice);
        // A short message such as "ok" could be in any chat, so with several to choose from it proves nothing.
        if (_chats.Count > 1) forms.RemoveAll(f => f.Length < 6);
        if (forms.Count == 0) return false;
        // Things left of the message box are the list of other chats, which also shows messages.
        return await Web.CoreWebView2.ExecuteScriptAsync($$"""
            (() => {
              const forms = {{JsonSerializer.Serialize(forms)}};
              const box = [...document.querySelectorAll('[contenteditable="true"][role="textbox"]')].filter(b => b.offsetParent).pop();
              if (!box) return false;
              const left = box.getBoundingClientRect().left, longest = Math.max(...forms.map(f => f.length));
              return [...document.querySelectorAll('div,span,p')].some(e => {
                if (box.contains(e) || e.textContent.length > longest * 3 + 200) return false;
                const text = e.textContent.replace(/\s/g, '').replace(/[….]+$/, '');
                return text && forms.some(f => text === f || (f.length >= 40 && text.startsWith(f))) && e.getBoundingClientRect().right > left;
              });
            })()
            """) == "true";
    }

    private string? CurrentChat => Replies.InstagramChatId(Web.CoreWebView2.Source);

    private async Task WatchAsync()
    {
        var sawLogin = false;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                await Task.Delay(300, _stop.Token);
                if (_filling) continue;
                var uri = new Uri(Web.CoreWebView2.Source);
                if (!Replies.IsInstagramSite(uri)) continue; // e.g. logging in through Facebook
                if (await LookAsync() is not { } page || _filling) continue;

                if (_filledChat != null)
                {
                    if (!page.Sent || CurrentChat != _filledChat) continue;
                    // Give the message a moment to leave, and make sure it wasn't just a switch to another chat.
                    await Task.Delay(1200, _stop.Token);
                    if (CurrentChat != _filledChat || await LookAsync() is not { Box: true, Text: "" }) continue;
                    await FinishAsync();
                    return;
                }
                if (page.Login)
                {
                    sawLogin = true;
                    _clock.Restart();
                    Say("Log in to Instagram here. You only need to do this once.");
                    continue;
                }
                if (sawLogin && uri.AbsolutePath == "/")
                {
                    sawLogin = false;
                    GoToChat();
                    continue;
                }
                var inChat = page.Box && CurrentChat != null;
                if (_trying != null)
                {
                    if (inChat && CurrentChat == _trying)
                    {
                        if (!_arrived) { _arrived = true; _clock.Restart(); }
                        if (await SeesMessageAsync()) { await FillAsync(); continue; }
                        Say("Checking that this is the right chat…");
                        if (_clock.Elapsed < TimeSpan.FromSeconds(4)) continue; // Messages may still be loading.
                        if (_next < _chats.Count) { TryNext(); continue; }
                        _trying = null;
                    }
                    else if (_arrived) _trying = null; // The user went somewhere else.
                    else if (_clock.Elapsed < TimeSpan.FromSeconds(20)) continue;
                    else if (_next < _chats.Count) { TryNext(); continue; }
                    else _trying = null;
                }
                UseChat.Visibility = inChat ? Visibility.Visible : Visibility.Collapsed;
                Say((inChat, _chats.Count > 0) switch
                {
                    (true, true) => $"I can't tell if this is the right {_notice.Title}. If it is, press the button. If not, open the right chat.",
                    (true, false) => "Is this the right chat? If so, press the button.",
                    (false, true) => $"Open the right chat with {_notice.Title}.",
                    _ => $"Open the chat with {_notice.Title}. It will be remembered for next time."
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (_stop.IsCancellationRequested) { } // Closed in the middle of a question to the page.
        catch (Exception)
        {
            Say("Something went wrong on this page. Close this window and your reply will be back on its card.");
        }
    }

    private async void UseThisChat(object sender, RoutedEventArgs e)
    {
        if (_filling || _filledChat != null || CurrentChat is not { } chat) return;
        Replies.Link(_notice, Replies.InstagramChat(chat), _host.Settings);
        _host.Apply();
        try { await FillAsync(); }
        catch (Exception) when (_stop.IsCancellationRequested) { }
    }

    private async Task FillAsync()
    {
        _filling = true;
        try
        {
            var chat = CurrentChat;
            if (await LookAsync() is not { Box: true } before || chat == null) return;
            UseChat.Visibility = Visibility.Collapsed;
            _filledChat = chat;
            if (before.Text.Length > 0)
            {
                GiveUp("There's already a draft in this chat.");
                return;
            }
            var core = Web.CoreWebView2;
            await core.ExecuteScriptAsync(FocusBox);
            await Task.Delay(200, _stop.Token);
            if (CurrentChat != chat) { _filledChat = null; return; }
            // A paste keeps line breaks. If the page ignores it, type the text instead.
            await core.ExecuteScriptAsync($$"""
                (() => {
                  const data = new DataTransfer(); data.setData('text/plain', {{JsonSerializer.Serialize(_reply)}});
                  document.activeElement.dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
                })()
                """);
            await Task.Delay(500, _stop.Token);
            if (CurrentChat == chat && await LookAsync() is { Box: true, Text: "" })
            {
                await core.CallDevToolsProtocolMethodAsync("Input.insertText", JsonSerializer.Serialize(new { text = _reply }));
                await Task.Delay(300, _stop.Token);
            }
            if (await LookAsync() is { } after && Plain(after.Text) == Plain(_reply))
                Say("Your reply is ready. Click the chat and press Enter to send it.");
            else GiveUp("Your reply couldn't be put in properly.");
        }
        finally { _filling = false; }
    }

    private static string Plain(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '\u200b'));

    private void GiveUp(string why) => Say(ReplySender.Copy(_reply)
        ? $"{why} It's copied: click the message box, press Ctrl+V, check it, then press Enter."
        : $"{why} Close this window and your reply will be back on its card.");

    private void Say(string text) { if (Status.Text != text) Status.Text = text; }

    private async Task FinishAsync()
    {
        Sent = true;
        var hadKeyboard = IsActive;
        Hide();
        if (hadKeyboard && _backTo != 0 && !_host.Quiet) Native.SetForegroundWindow(_backTo);
        // Out of sight, but let Instagram finish sending.
        await Task.Delay(8000, _stop.Token);
        Close();
    }

    /// <summary>For tests: a real key press inside the page only.</summary>
    internal async Task PressEnterAsync()
    {
        foreach (var type in new[] { "keyDown", "keyUp" })
            await Web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                $$"""{"type":"{{type}}","key":"Enter","code":"Enter","windowsVirtualKeyCode":13}""");
    }

    /// <summary>For tests: open a chat by hand, then press the button.</summary>
    internal async Task ChooseChatAsync(string id)
    {
        Web.CoreWebView2.Navigate(Replies.InstagramChat(id));
        for (var i = 0; i < 80 && !UseChat.IsVisible; i++) await Task.Delay(100);
        UseThisChat(this, new RoutedEventArgs());
    }

    internal nint Handle => new WindowInteropHelper(this).Handle;
}
