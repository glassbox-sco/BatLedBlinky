using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BatLedBlinky.Core;

public static class HookPaths
{
    public const string WrapperName = "ledblinky-nowait.bat";
    public const string SharedFolder = "_ledblinky";
    public const string ScriptName = "ledblinky-hook.ps1";
    public const string ExeName = "ledblinky-hook.exe";
    public const string ConfigName = "ledblinky-hook.json";
    public const string LogName = "ledblinky-hook.log";

    /// <summary>
    /// The RetroBat script events the hooks are installed for: a game starting and ending,
    /// a game or system being selected while browsing, and RetroBat starting and quitting.
    /// </summary>
    public static readonly string[] AllEvents =
        { "game-start", "game-end", "game-selected", "system-selected", "startup", "quit" };

    public static string ScriptsDir(string retroBat) =>
        Path.Combine(retroBat, "emulationstation", ".emulationstation", "scripts");

    public static string SharedDir(string retroBat) => Path.Combine(ScriptsDir(retroBat), SharedFolder);
    public static string ScriptFile(string retroBat) => Path.Combine(SharedDir(retroBat), ScriptName);
    public static string ExeFile(string retroBat) => Path.Combine(SharedDir(retroBat), ExeName);
    public static string ConfigFile(string retroBat) => Path.Combine(SharedDir(retroBat), ConfigName);
    public static string LogFile(string retroBat) => Path.Combine(SharedDir(retroBat), LogName);
    public static string WrapperFile(string retroBat, string eventName) =>
        Path.Combine(ScriptsDir(retroBat), eventName, WrapperName);
}

public sealed record InstallState(bool RetroBatFound, bool ScriptInstalled, IReadOnlyDictionary<string, bool> Events)
{
    public bool AnyHook => Events.Values.Any(v => v);
}

public static class HookInstaller
{
    public static bool LooksLikeRetroBat(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Directory.Exists(Path.Combine(path, "emulationstation"));

    public static InstallState GetState(string? retroBat)
    {
        var events = HookPaths.AllEvents.ToDictionary(e => e, _ => false);
        if (!LooksLikeRetroBat(retroBat)) return new InstallState(false, false, events);

        foreach (var e in HookPaths.AllEvents)
            events[e] = File.Exists(HookPaths.WrapperFile(retroBat!, e));

        return new InstallState(true,
            File.Exists(HookPaths.ScriptFile(retroBat!)) || File.Exists(HookPaths.ExeFile(retroBat!)), events);
    }

    /// <summary>
    /// Contents of the little .bat that RetroBat runs for an event. With <paramref name="useExe"/> it calls the fast
    /// hook program, which starts in milliseconds; otherwise the PowerShell script, which takes a moment to start.
    /// </summary>
    public static string WrapperContent(string eventName, bool useExe = false) => string.Join("\r\n", new[]
    {
        "@echo off",
        "rem Calls the shared LEDBlinky hook. Never blocks or fails the game launch.",
        useExe
            ? "\"%~dp0..\\" + HookPaths.SharedFolder + "\\" + HookPaths.ExeName + "\" " + eventName + " %*"
            : "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"%~dp0..\\" +
              HookPaths.SharedFolder + "\\" + HookPaths.ScriptName + "\" -EventName " + eventName + " %*",
        "exit /b 0",
        ""
    });

    /// <summary>Installs or updates the hooks. Returns a human-readable list of what was done.</summary>
    public static IReadOnlyList<string> Install(string retroBat, string ledBlinkyExe) =>
        Install(retroBat, ledBlinkyExe, HookResources.HookExe);

    /// <summary>
    /// Installs or updates the hooks. <paramref name="hookExe"/> is the fast hook program; when it is null (a build
    /// without it) the hooks use the PowerShell script instead. The script is installed either way.
    /// </summary>
    public static IReadOnlyList<string> Install(string retroBat, string ledBlinkyExe, byte[]? hookExe)
    {
        if (!LooksLikeRetroBat(retroBat))
            throw new InvalidOperationException(
                "That folder doesn't look like RetroBat (there is no 'emulationstation' folder inside it).");

        var done = new List<string>();
        var shared = HookPaths.SharedDir(retroBat);
        Directory.CreateDirectory(shared);

        // Plain ASCII/UTF-8 without a BOM: Windows PowerShell 5.1 reads BOM-less files as ANSI, so the script stays ASCII.
        File.WriteAllText(HookPaths.ScriptFile(retroBat), HookResources.Script, new UTF8Encoding(false));
        done.Add("Installed the hook script.");

        bool useExe = false;
        if (hookExe != null)
        {
            try
            {
                WriteWithRetry(HookPaths.ExeFile(retroBat), hookExe);
                useExe = true;
                done.Add("Installed the fast hook program (ledblinky-hook.exe).");
            }
            catch (Exception ex)
            {
                done.Add("Couldn't install the fast hook program, so the PowerShell hook is used: " + ex.Message);
            }
        }

        var cfgFile = HookPaths.ConfigFile(retroBat);
        HookConfig? cfg = null;
        if (File.Exists(cfgFile))
        {
            try { cfg = HookConfig.Load(cfgFile); }
            catch
            {
                File.Copy(cfgFile, cfgFile + ".bad", true);
                done.Add("The old config could not be read. It was kept as ledblinky-hook.json.bad and replaced with defaults.");
            }
        }

        if (cfg == null)
        {
            cfg = HookConfig.Default();
            if (!string.IsNullOrWhiteSpace(ledBlinkyExe)) cfg.LEDBlinkyExe = ledBlinkyExe;
            cfg.Save(cfgFile);
            done.Add("Created the settings file.");
        }
        else if (!string.IsNullOrWhiteSpace(ledBlinkyExe) &&
                 !string.Equals(cfg.LEDBlinkyExe, ledBlinkyExe, StringComparison.OrdinalIgnoreCase))
        {
            cfg.LEDBlinkyExe = ledBlinkyExe;
            cfg.Save(cfgFile);
            done.Add("Kept your settings and updated the LEDBlinky path.");
        }
        else
        {
            done.Add("Kept your existing settings.");
        }

        foreach (var e in HookPaths.AllEvents)
        {
            var file = HookPaths.WrapperFile(retroBat, e);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, WrapperContent(e, useExe), Encoding.ASCII);
            done.Add($"Installed hook for {e}.");
        }

        return done;
    }

    /// <summary>RetroBat may be running the hook at that very moment; it only takes milliseconds, so try again.</summary>
    static void WriteWithRetry(string path, byte[] bytes)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
                File.WriteAllBytes(path, bytes);
                return;
            }
            catch (IOException) when (attempt < 10)
            {
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    /// <summary>Removes the per-event hooks. The shared folder (settings and log) is left in place.</summary>
    public static IReadOnlyList<string> Uninstall(string retroBat)
    {
        var done = new List<string>();
        if (!LooksLikeRetroBat(retroBat)) return done;

        foreach (var e in HookPaths.AllEvents)
        {
            var file = HookPaths.WrapperFile(retroBat, e);
            if (File.Exists(file))
            {
                File.Delete(file);
                done.Add($"Removed the hook for {e}.");
            }
        }

        if (done.Count == 0) done.Add("There were no hooks to remove.");
        else done.Add("Your settings and log were left in place.");
        return done;
    }
}
