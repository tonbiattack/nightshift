using System.Runtime.Versioning;
using Microsoft.Win32;
using Nightshift.Core.Tray;

namespace Nightshift.Core.Tests;

[SupportedOSPlatform("windows")]
public sealed class TrayVisibilityTests
{
    private const string SettingsPath = @"Control Panel\NotifyIconSettings";
    private const string ExecutablePath = @"C:\Users\test\AppData\Local\Programs\Nightshift\Nightshift.exe";

    private static string CreateTestRoot(out RegistryKey root)
    {
        var name = $@"Software\NightshiftTests\{Guid.NewGuid():N}";
        root = Registry.CurrentUser.CreateSubKey(name);
        return name;
    }

    private static void DeleteTestRoot(string name)
    {
        Registry.CurrentUser.DeleteSubKeyTree(name, throwOnMissingSubKey: false);
    }

    private static void CreateEntry(RegistryKey root, string id, string executablePath, int? isPromoted = null)
    {
        using var entry = root.CreateSubKey($@"{SettingsPath}\{id}");
        entry.SetValue("ExecutablePath", executablePath);
        if (isPromoted is not null)
        {
            entry.SetValue("IsPromoted", isPromoted.Value, RegistryValueKind.DWord);
        }
    }

    [Fact]
    public void EnsurePromoted_PromotesMatchingEntry()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                CreateEntry(root, "111", ExecutablePath);

                Assert.True(TrayVisibility.EnsurePromoted(root, SettingsPath, ExecutablePath));

                using var entry = root.OpenSubKey($@"{SettingsPath}\111");
                Assert.Equal(1, entry!.GetValue("IsPromoted"));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }

    [Fact]
    public void EnsurePromoted_MatchesPathCaseInsensitively()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                CreateEntry(root, "111", ExecutablePath);

                Assert.True(TrayVisibility.EnsurePromoted(root, SettingsPath, ExecutablePath.ToUpperInvariant()));

                using var entry = root.OpenSubKey($@"{SettingsPath}\111");
                Assert.Equal(1, entry!.GetValue("IsPromoted"));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }

    [Fact]
    public void EnsurePromoted_LeavesOtherEntriesAlone()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                CreateEntry(root, "111", ExecutablePath);
                CreateEntry(root, "222", @"C:\Other\App.exe");

                Assert.True(TrayVisibility.EnsurePromoted(root, SettingsPath, ExecutablePath));

                using var other = root.OpenSubKey($@"{SettingsPath}\222");
                Assert.Null(other!.GetValue("IsPromoted"));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }

    [Fact]
    public void EnsurePromoted_ReturnsFalse_WhenNoEntryMatches()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                CreateEntry(root, "111", @"C:\Other\App.exe");

                Assert.False(TrayVisibility.EnsurePromoted(root, SettingsPath, ExecutablePath));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }

    [Fact]
    public void EnsurePromoted_ReturnsFalse_WhenSettingsKeyMissing()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                Assert.False(TrayVisibility.EnsurePromoted(root, SettingsPath, ExecutablePath));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }

    [Fact]
    public void EnsurePromoted_ReturnsFalse_ForEmptyPath()
    {
        var rootName = CreateTestRoot(out var root);
        using (root)
        {
            try
            {
                CreateEntry(root, "111", ExecutablePath);

                Assert.False(TrayVisibility.EnsurePromoted(root, SettingsPath, ""));
                Assert.False(TrayVisibility.EnsurePromoted(root, SettingsPath, null));

                using var entry = root.OpenSubKey($@"{SettingsPath}\111");
                Assert.Null(entry!.GetValue("IsPromoted"));
            }
            finally
            {
                DeleteTestRoot(rootName);
            }
        }
    }
}
