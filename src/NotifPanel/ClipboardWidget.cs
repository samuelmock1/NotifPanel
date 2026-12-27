using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>
/// Remembers the last few texts copied, while switched on. Nothing is saved, and whatever a password manager marks as private is skipped.
/// </summary>
public sealed class ClipboardWidget : IDisposable
{
    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(nint window);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(nint window);
    private const int Updated = 0x031D;

    private readonly HwndSource _window = new(new HwndSourceParameters("NotifPanel clipboard") { ParentWindow = -3 });
    private readonly CopiedTexts _copied = new();
    private readonly PanelVm _panel;

    public ClipboardWidget(PanelVm panel)
    {
        _panel = panel;
        _window.AddHook(OnMessage);
        AddClipboardFormatListener(_window.Handle);
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == Updated) _window.Dispatcher.BeginInvoke(ReadAsync);
        return 0;
    }

    private async Task ReadAsync()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (Clipboard.GetDataObject() is { } data && !IsPrivate(data) && data.GetDataPresent(DataFormats.UnicodeText) && _copied.Add(data.GetData(DataFormats.UnicodeText) as string)) Show();
                return;
            }
            catch (Exception e) when (e is COMException or OutOfMemoryException) { await Task.Delay(100); } // Another program is using it.
        }
    }

    internal static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || data.GetDataPresent("Clipboard Viewer Ignore")) return true;
        if (!data.GetDataPresent("CanIncludeInClipboardHistory")) return false;
        return data.GetData("CanIncludeInClipboardHistory") is not MemoryStream { Length: >= 4 } allowed || BitConverter.ToInt32(allowed.ToArray(), 0) == 0;
    }

    private void Show() => _panel.ShowCopied(_copied.Texts);

    public static void Copy(string text)
    {
        try { Clipboard.SetDataObject(text, copy: true); } catch (COMException) { } // Another program is using it.
    }

    public void Clear() { _copied.Clear(); Show(); }

    public void Dispose()
    {
        RemoveClipboardFormatListener(_window.Handle);
        _window.Dispose();
        Clear();
    }
}
