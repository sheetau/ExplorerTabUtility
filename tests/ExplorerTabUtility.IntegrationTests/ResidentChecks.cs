using System;
using Microsoft.Win32;
using ExplorerTabUtility.Hooks;
using ExplorerTabUtility.Managers;

internal static class ResidentChecks
{
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    public static int Run()
    {
        var sandbox = @"Software\ETU-startup-test-" + Guid.NewGuid().ToString("N");
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(sandbox);
            const string executable = @"C:\portable apps\ExplorerTabUtility.exe";
            var startup = new StartupRegistration(root, executable);
            Check(!startup.IsEnabled, "Empty startup registration");
            startup.SetEnabled(true);
            using var run = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)!;
            Check((string?)run.GetValue("ExplorerTabUtility") == $"\"{executable}\" --startup", "Expected a quoted background command");
            using var approval = root.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            approval.SetValue("ExplorerTabUtility", new byte[] { 3, 0, 0, 0 });
            Check(!startup.IsEnabled, "Windows-disabled registration");
            startup.SetEnabled(true);
            Check(startup.IsEnabled, "Explicit re-enable");
            run.SetValue("ExplorerTabUtility", $"\"{executable}\"");
            Check(startup.IsEnabled, "Legacy registration");
            run.SetValue("ExplorerTabUtility", @"C:\old\ExplorerTabUtility.exe");
            Check(!startup.IsEnabled, "Stale path");
            startup.SetEnabled(true);
            startup.SetEnabled(false);
            Check(run.GetValue("ExplorerTabUtility") == null, "Startup entry was not removed");
            Console.WriteLine("PASS isolated startup registration, quoting, Windows disable, re-enable, legacy path and removal");

            Check(!ExplorerWatcher.TryReadSelection(null, out var paths) && paths == null, "Missing Shell view");
            Check(!ExplorerWatcher.TryReadSelection(new object(), out paths) && paths == null, "Non-folder document");
            Console.WriteLine("PASS selection notifications with missing and non-folder views");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Registry.CurrentUser.DeleteSubKeyTree(sandbox, false); }
    }
}
