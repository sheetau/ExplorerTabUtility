using System;
using System.Diagnostics;
using System.IO;

namespace ExplorerTabUtility.Helpers;

internal static class ResidentLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                var directory = Environment.GetEnvironmentVariable("EXPLORER_TAB_UTILITY_DATA_DIR")
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Constants.AppName);
                Directory.CreateDirectory(directory);
                var file = new FileInfo(Path.Combine(directory, "resident.log"));
                if (file.Exists && file.Length >= 1024 * 1024)
                    File.Move(file.FullName, file.FullName + ".1", true);
                File.AppendAllText(file.FullName, $"{DateTimeOffset.Now:O} [{Environment.ProcessId}] {message}{Environment.NewLine}");
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
    }
}
