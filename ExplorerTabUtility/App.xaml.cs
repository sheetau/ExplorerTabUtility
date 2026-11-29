using System;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Interop;
using ExplorerTabUtility.Managers;

namespace ExplorerTabUtility;

public partial class App : Application
{
    private Mutex? _mutex;
    private AppController? _controller;
    public App()
    {
        var diagnosticPath = Environment.GetEnvironmentVariable("EXPLORER_TAB_UTILITY_DIAGNOSTICS");
        if (!string.IsNullOrEmpty(diagnosticPath))
        {
            System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(diagnosticPath));
            System.Diagnostics.Trace.AutoFlush = true;
        }
        UnhandledException += (_, args) =>
        {
            ResidentLog.Write($"Unhandled XAML exception: {args.Exception}");
            System.Diagnostics.Trace.WriteLine(args.Message);
            System.Diagnostics.Trace.WriteLine(args.Exception);
        };
        InitializeComponent();
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var arguments = Environment.GetCommandLineArgs();
        var applyIndex = Array.IndexOf(arguments, "--apply-update");
        if (applyIndex >= 0)
        {
            _ = RunUpdateHelper(arguments.ElementAtOrDefault(applyIndex + 1));
            return;
        }
        var recoveryIndex = Array.IndexOf(arguments, "--recover");
        var background = recoveryIndex >= 0 || arguments.Contains("--startup");
        _mutex = new Mutex(true, Constants.MutexId, out var firstInstance);
        if (!firstInstance)
        {
            if (!background || arguments.Contains("--exit")) NativeTrayIcon.SendInstanceCommand(arguments.Contains("--exit") ? TrayCommand.Exit : TrayCommand.Settings);
            _mutex.Dispose();
            Exit();
            return;
        }
        if (arguments.Contains("--exit")) { _mutex.Dispose(); Exit(); return; }
        var updatedIndex = Array.IndexOf(arguments, "--updated");
        var previousRestarts = recoveryIndex >= 0 && int.TryParse(arguments.ElementAtOrDefault(recoveryIndex + 1), out var count)
            ? Math.Clamp(count, 0, ResidentRecovery.MaxRestarts) : 0;
        ResidentLog.Write($"Starting {UpdateManager.CurrentVersion} ({(background ? "background" : "interactive")}).");
        if (updatedIndex < 0) ResidentRecovery.Start(previousRestarts);
        UiDispatcher.Initialize(DispatcherQueue.GetForCurrentThread());
        _controller = new AppController(() =>
        {
            ResidentLog.Write("Shutting down by request.");
            ResidentRecovery.Stop();
            try { _controller?.Dispose(); }
            finally { _mutex?.Dispose(); Exit(); }
        });
        if (updatedIndex >= 0 && arguments.ElementAtOrDefault(updatedIndex + 1) is { } updatedWork)
        {
            _ = CompleteUpdate(updatedWork);
        }
        var errorIndex = Array.IndexOf(arguments, "--update-error");
        if (errorIndex >= 0 && arguments.ElementAtOrDefault(errorIndex + 1) is { } errorWork)
            _controller.ShowUpdateResult(UpdateInstaller.ReadError(errorWork));
        if ((!background && SettingsManager.IsFirstRun) || arguments.Contains("--settings"))
        {
            Managers.SettingsManager.IsFirstRun = false;
            _controller.ShowSettings();
        }
    }
    private async System.Threading.Tasks.Task CompleteUpdate(string work)
    {
        await _controller!.CompleteUpdate(work);
        // Until acknowledgement the staged updater owns crash recovery/rollback.
        ResidentRecovery.Start(0);
    }
    private async System.Threading.Tasks.Task RunUpdateHelper(string? request)
    {
        try { if (request != null) await UpdateInstaller.RunHelperAsync(request); }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
        finally { Exit(); }
    }
}
