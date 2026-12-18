using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace IpacLed.Core;

/// <summary>Installs small .bat files into RetroBat's EmulationStation script folders.</summary>
public static class RetroBatHooks
{
    /// <summary>
    /// game-start and game-end are the documented RetroBat script folders. The rest use Batocera
    /// EmulationStation event names and are best-effort: if your RetroBat ignores them, nothing breaks.
    /// </summary>
    public static readonly string[] Events =
    {
        "game-start", "game-end", "game-selected", "system-select", "quit"
    };

    const string FileName = "IpacLed.bat";

    public static string ScriptsDir(string retroBat) =>
        Path.Combine(retroBat, "emulationstation", ".emulationstation", "scripts");

    public static bool LooksLikeRetroBat(string path) =>
        Directory.Exists(path) &&
        (File.Exists(Path.Combine(path, "retrobat.exe")) || Directory.Exists(Path.Combine(path, "emulationstation")));

    public static string Install(string retroBat, string exePath)
    {
        var sb = new StringBuilder();
        foreach (var ev in Events)
        {
            var dir = Path.Combine(ScriptsDir(retroBat), ev);
            Directory.CreateDirectory(dir);
            var bat = $"@echo off\r\n\"{exePath}\" --event {ev} %*\r\n";
            File.WriteAllText(Path.Combine(dir, FileName), bat);
            sb.AppendLine($"Installed: {ev}\\{FileName}");
        }
        return sb.ToString();
    }

    public static string Uninstall(string retroBat)
    {
        var sb = new StringBuilder();
        foreach (var ev in Events)
        {
            var file = Path.Combine(ScriptsDir(retroBat), ev, FileName);
            if (File.Exists(file))
            {
                File.Delete(file);
                sb.AppendLine($"Removed: {ev}\\{FileName}");
            }
        }
        return sb.Length == 0 ? "Nothing to remove." : sb.ToString();
    }
}
