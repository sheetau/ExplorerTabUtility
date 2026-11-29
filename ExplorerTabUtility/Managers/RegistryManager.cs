using System;
using Microsoft.Win32;
using System.IO;
using System.Security;
using ExplorerTabUtility.Helpers;

namespace ExplorerTabUtility.Managers;

public static class RegistryManager
{
    private const string ExplorerAdvancedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private static readonly StartupRegistration Startup = new(Registry.CurrentUser, Environment.ProcessPath!);
    public static bool IsStartupEnabled
    {
        get
        {
            try { return Startup.IsEnabled; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                ResidentLog.Write($"Could not read startup registration: {ex.Message}");
                return false;
            }
        }
    }

    public static void SetStartup(bool enabled) => Startup.SetEnabled(enabled);

    public static int GetDefaultExplorerLaunchId()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ExplorerAdvancedKeyPath, false);
        if (key == null) return 1;
        return key.GetValue("LaunchTo") as int? ?? 1;
    }
}

internal sealed class StartupRegistration(RegistryKey root, string executable)
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approval = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private string Command => $"\"{executable}\" --startup";

    public bool IsEnabled
    {
        get
        {
            using var run = root.OpenSubKey(Run);
            var command = (run?.GetValue(Constants.AppName) as string)?.Trim();
            if (!string.Equals(command, Command, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(command?.Trim('"'), executable, StringComparison.OrdinalIgnoreCase)) return false;
            using var approval = root.OpenSubKey(Approval);
            return !IsDisabled(approval);
        }
    }

    private static bool IsDisabled(RegistryKey? approval) =>
        approval?.GetValue(Constants.AppName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var run = root.CreateSubKey(Run);
            run.SetValue(Constants.AppName, Command, RegistryValueKind.String);
            // A missing approval entry is enabled. Only override a Windows
            // disable when the user explicitly turns startup back on.
            using var approval = root.OpenSubKey(Approval);
            if (IsDisabled(approval))
            {
                using var writable = root.OpenSubKey(Approval, true);
                writable?.DeleteValue(Constants.AppName, false);
            }
        }
        else
        {
            using var run = root.OpenSubKey(Run, true);
            run?.DeleteValue(Constants.AppName, false);
        }
        if (IsEnabled != enabled) throw new IOException("Windows did not apply the startup setting.");
    }
}
