using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Nightshift.Core.Tray;

/// <summary>
/// Windows 11 stores per-application tray icon settings under
/// <c>HKCU\Control Panel\NotifyIconSettings</c>. New icons default to the hidden overflow area
/// unless their entry has <c>IsPromoted=1</c>. This helper promotes the icon for the current
/// executable so it is visible directly in the notification area after startup.
/// </summary>
[SupportedOSPlatform("windows")]
public static class TrayVisibility
{
    internal const string NotifyIconSettingsSubKey = @"Control Panel\NotifyIconSettings";
    internal const string PromotedValueName = "IsPromoted";

    /// <summary>
    /// Ensures the <c>NotifyIconSettings</c> entry for <paramref name="executablePath"/> is promoted
    /// into the visible notification area. Returns true when a matching entry was found and promoted
    /// (or was already promoted), false when no matching entry exists or the registry is unavailable.
    /// </summary>
    public static bool EnsurePromoted(string? executablePath)
        => EnsurePromoted(Registry.CurrentUser, NotifyIconSettingsSubKey, executablePath);

    internal static bool EnsurePromoted(RegistryKey root, string settingsSubKeyPath, string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath))
        {
            return false;
        }

        try
        {
            using var settings = root.OpenSubKey(settingsSubKeyPath, writable: true);
            if (settings is null)
            {
                return false;
            }

            foreach (var subKeyName in settings.GetSubKeyNames())
            {
                using var entry = settings.OpenSubKey(subKeyName, writable: true);
                if (entry is null)
                {
                    continue;
                }

                var registeredPath = entry.GetValue("ExecutablePath") as string;
                if (!string.Equals(registeredPath, executablePath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.GetValue(PromotedValueName) is int promoted && promoted == 1)
                {
                    return true;
                }

                entry.SetValue(PromotedValueName, 1, RegistryValueKind.DWord);
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Tray visibility is best-effort; failing to edit settings must never block startup.
            return false;
        }

        return false;
    }
}
