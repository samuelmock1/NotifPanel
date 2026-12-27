using Microsoft.Win32;

namespace NotifPanel;

/// <summary>Adds or removes this app from the current user's "start with Windows" list. Needs no admin rights.</summary>
public static class Autostart
{
    public const string Option = "--startup";
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "NotifPanel";

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Path);
        // Written again on every start, so it still works if the folder has been moved.
        if (on) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {Option}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
