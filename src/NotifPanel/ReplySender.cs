using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Copies a reply and opens the chat. Pasting and sending is always left to the user.</summary>
public static class ReplySender
{
    /// <returns>What happened, in plain words, and whether the reply was copied.</returns>
    public static (bool Copied, string Note) Send(string text, Notice notice, AppSettings settings)
    {
        if (!Copy(text)) return (false, "Another program is using the clipboard. Please press Send again.");

        var target = Replies.WhatToOpen(notice, settings);
        if (target == null) return (true, $"Copied. Open {notice.App}, then press Ctrl+V and Enter.");
        try
        {
            if (!PcApps.OpenLink(target)) return (true, "Copied, but the chat couldn't be opened. Open it yourself, then press Ctrl+V and Enter.");
            return (true, "Copied. In the chat, press Ctrl+V and then Enter.");
        }
        catch (Exception e)
        {
            return (true, $"Copied, but the chat couldn't be opened ({e.Message}). Open it yourself, then press Ctrl+V and Enter.");
        }
    }

    public static bool Copy(string text)
    {
        try
        {
            var data = new DataObject(DataFormats.UnicodeText, text);
            // Asks Windows not to upload this to its cloud clipboard (0 = no).
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
