using System.Diagnostics;
using System.Runtime.InteropServices;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Opens the program on this PC that a notification belongs to.</summary>
public static class PcApps
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, nint context, out nint item, uint wanted, out uint got);
    [DllImport("ole32.dll")] private static extern void CoTaskMemFree(nint memory);

    private static volatile Dictionary<string, string> _byName = [];

    /// <summary>Read the names in the Start menu's list of apps, so an iPhone message can open the same app here. Takes about a third of a second.</summary>
    public static void Learn()
    {
        var thread = new Thread(() =>
        {
            try
            {
                var found = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (var app in shell.NameSpace("shell:AppsFolder").Items()) found.TryAdd((string)app.Name, (string)app.Path);
                _byName = found;
            }
            catch (Exception e) when (e is COMException or ArgumentException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static string? Find(Notice n) => AppChoice.Find(n, _byName);

    /// <summary>Open a chat's web address, in the Discord program if it is a Discord chat and that is installed.</summary>
    public static bool OpenLink(string url)
    {
        if (Replies.DiscordAddress(url) is { } inDiscord && Start(inDiscord)) return true;
        return Start(url);
    }

    private static bool Start(string address)
    {
        if (address.StartsWith("discord:", StringComparison.Ordinal))
        {
            using var known = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"discord\shell\open\command");
            if (known == null) return false;
        }
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <returns>False if Windows doesn't know the app any more.</returns>
    public static bool Open(string id)
    {
        var address = @"shell:AppsFolder\" + id;
        if (SHParseDisplayName(address, 0, out var item, 0, out _) != 0) return false;
        CoTaskMemFree(item);
        return Start(address);
    }
}
