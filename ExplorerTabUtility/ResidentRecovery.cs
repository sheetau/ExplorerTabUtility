using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ExplorerTabUtility.Helpers;

namespace ExplorerTabUtility;

// The monitor runs before XAML initialization. Its stdin is a private pipe owned
// by the resident. A clean shutdown sends a byte. A crash closes the pipe.
internal static class ResidentRecovery
{
    internal const int MaxRestarts = 3;
    private static Process? _monitor;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--monitor", var pid, var ticks, var attempts] &&
            int.TryParse(pid, out var parentId) && long.TryParse(ticks, out var startTicks) &&
            int.TryParse(attempts, out var count) && count is >= 0 and <= MaxRestarts)
        {
            try { MonitorResident(parentId, startTicks, count); }
            catch (Exception ex) { ResidentLog.Write($"Recovery monitor failed: {ex}"); }
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => ResidentLog.Write($"Unhandled exception: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => ResidentLog.Write($"Background task failed: {e.Exception}");
        XamlGeneratedProgram.XamlGeneratedMain();
    }

    private static ProcessStartInfo LaunchInfo() => new(Environment.ProcessPath!)
    {
        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory
    };

    public static void Start(int previousRestarts)
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            var start = LaunchInfo();
            start.RedirectStandardInput = true;
            start.ArgumentList.Add("--monitor");
            start.ArgumentList.Add(self.Id.ToString());
            start.ArgumentList.Add(self.StartTime.ToUniversalTime().Ticks.ToString());
            start.ArgumentList.Add(previousRestarts.ToString());
            _monitor = Process.Start(start);
        }
        catch (Exception ex) { ResidentLog.Write($"Could not start recovery monitor: {ex}"); }
    }

    public static void Stop()
    {
        using var monitor = _monitor;
        _monitor = null;
        if (monitor == null) return;
        try
        {
            monitor.StandardInput.BaseStream.WriteByte(1);
            monitor.StandardInput.Close();
            if (!monitor.WaitForExit(5000)) monitor.Kill();
        }
        catch (Exception ex) { ResidentLog.Write($"Could not stop recovery monitor: {ex}"); }
    }

    private static void MonitorResident(int parentId, long startTicks, int previousRestarts)
    {
        using var input = Console.OpenStandardInput();
        if (input.ReadByte() >= 0 || GetSystemMetrics(0x2000) != 0) return; // SM_SHUTTINGDOWN
        try
        {
            using var parent = Process.GetProcessById(parentId);
            if (parent.StartTime.ToUniversalTime().Ticks == startTicks) parent.WaitForExit();
        }
        catch (ArgumentException) { } // Already exited.
        catch (InvalidOperationException) { }
        if (DateTime.UtcNow - new DateTime(startTicks, DateTimeKind.Utc) >= TimeSpan.FromMinutes(5))
            previousRestarts = 0;
        if (previousRestarts >= MaxRestarts)
        {
            ResidentLog.Write("Automatic recovery stopped after three rapid restarts.");
            return;
        }
        ResidentLog.Write($"Resident {parentId} ended unexpectedly. Restart attempt {previousRestarts + 1}.");
        Thread.Sleep(1000 << previousRestarts);
        if (GetSystemMetrics(0x2000) != 0) return;
        var start = LaunchInfo();
        start.ArgumentList.Add("--recover");
        start.ArgumentList.Add((previousRestarts + 1).ToString());
        using var restarted = Process.Start(start);
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
