using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Marstek.Desktop;

/// <summary>
/// The Windows 11 "Other system tray icons" switch for this app's own icon.
/// Explorer creates the entry when the icon first appears, one per executable path.
/// </summary>
internal static class TrayPin
{
    private const string SettingsKey = @"Control Panel\NotifyIconSettings";

    public static bool IsPinned
    {
        get
        {
            var pinned = false;
            ForOwnEntries(false, entry => pinned |= entry.GetValue("IsPromoted") is 1);
            return pinned;
        }
    }

    /// <summary>Returns false when Windows has no entry for the icon or refuses the change.</summary>
    public static bool TrySet(bool pinned)
    {
        var found = false;
        try
        {
            ForOwnEntries(true, entry =>
            {
                entry.SetValue("IsPromoted", pinned ? 1 : 0, RegistryValueKind.DWord);
                found = true;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException) { return false; }
        return found;
    }

    private static void ForOwnEntries(bool writable, Action<RegistryKey> action)
    {
        using var root = Registry.CurrentUser.OpenSubKey(SettingsKey);
        foreach (var name in root?.GetSubKeyNames() ?? [])
        {
            using (var entry = root!.OpenSubKey(name))
                if (!IsOwn(entry?.GetValue("ExecutablePath") as string)) continue;
            using var own = root.OpenSubKey(name, writable);
            if (own is not null) action(own);
        }
    }

    // Under Program Files and similar folders Windows stores "{known-folder-id}\rest\of\path".
    private static bool IsOwn(string? path)
    {
        if (path is null || Environment.ProcessPath is not { } self) return false;
        return path.StartsWith('{') && path.IndexOf('}') is > 0 and var end
            ? self.EndsWith(path[(end + 1)..], StringComparison.OrdinalIgnoreCase)
            : path.Equals(self, StringComparison.OrdinalIgnoreCase);
    }
}
