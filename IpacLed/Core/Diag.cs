using System;
using System.IO;

namespace IpacLed.Core;

/// <summary>
/// Writes one line to %AppData%\IpacLed\startup.log. Used right before native calls: if the process dies inside
/// the DLL no exception can be caught, so the last line in this file shows which call was running.
/// </summary>
public static class Diag
{
    static readonly object Gate = new();

    public static void Log(string text)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppConfig.Dir);
                File.AppendAllText(
                    Path.Combine(AppConfig.Dir, "startup.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
            }
        }
        catch { /* diagnostics must never stop the app */ }
    }
}
