using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BatLedBlinky.Core;

// The RetroBat -> LEDBlinky hook, as a small program instead of a PowerShell script. PowerShell takes a noticeable
// moment to start for every event (and RetroBat sends one for every game you scroll past); a native exe starts
// almost instantly. It does exactly what ledblinky-hook.ps1 does, reads the same ledblinky-hook.json and writes the
// same log.
//
// This file is compiled into two places: BatLedBlinky.Core (so the self-test can check it) and the tiny
// ledblinky-hook.exe (published ahead-of-time compiled). So it uses nothing outside .NET itself, and no
// reflection-based JSON.

/// <summary>ledblinky-hook.json, read without reflection so the hook can be compiled ahead of time.</summary>
public sealed class HookSettings
{
    public string LEDBlinkyExe { get; set; } = "";
    public string RomsFolderName { get; set; } = "roms";
    public Dictionary<string, string> SystemToEmulator { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool PassSystemAsEmulator { get; set; } = true;
    public string FallbackEmulator { get; set; } = "";
    public string FallbackRom { get; set; } = "";
    public Dictionary<string, bool> Events { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Log { get; set; } = true;
    public int LogMaxKB { get; set; } = 512;

    public static HookSettings Parse(string json)
    {
        var s = new HookSettings();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            var v = p.Value;
            switch (p.Name.ToLowerInvariant())
            {
                case "ledblinkyexe": s.LEDBlinkyExe = Str(v); break;
                case "romsfoldername": s.RomsFolderName = Str(v); break;
                case "passsystemasemulator": s.PassSystemAsEmulator = Bool(v, true); break;
                case "fallbackemulator": s.FallbackEmulator = Str(v); break;
                case "fallbackrom": s.FallbackRom = Str(v); break;
                case "log": s.Log = Bool(v, true); break;
                case "logmaxkb": s.LogMaxKB = v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var kb) ? kb : 512; break;
                case "systemtoemulator":
                    if (v.ValueKind == JsonValueKind.Object)
                        foreach (var m in v.EnumerateObject()) s.SystemToEmulator[m.Name] = Str(m.Value);
                    break;
                case "events":
                    if (v.ValueKind == JsonValueKind.Object)
                        foreach (var m in v.EnumerateObject()) s.Events[m.Name] = Bool(m.Value, true);
                    break;
            }
        }
        return s;
    }

    static string Str(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString();

    static bool Bool(JsonElement v, bool fallback) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => !string.Equals(v.GetString(), "false", StringComparison.OrdinalIgnoreCase),
        _ => fallback,
    };
}

public sealed record HookGameInfo(string? Path, string? Rom, string? System);

/// <summary>What the hook decided: the LEDBlinky.exe arguments to send (null for none) and lines for the log.</summary>
public sealed record HookPlan(string? LedBlinkyArgs, IReadOnlyList<string> Notes);

public static class HookLogic
{
    static readonly string[] NotRoms = { ".exe", ".bat", ".cmd", ".dll", ".ini", ".cfg", ".xml", ".json", ".lnk", ".ps1" };

    static string[] SplitPath(string p) => p.Split('\\', '/');

    static string Extension(string p)
    {
        var name = SplitPath(p)[^1];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[dot..] : "";
    }

    static string NameWithoutExtension(string p)
    {
        var name = SplitPath(p)[^1];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    static string Clean(string? raw) => (raw ?? "").Trim().Trim('"');

    /// <summary>
    /// Finds the ROM path, ROM name and system in whatever arguments EmulationStation sent. It doesn't depend on
    /// argument positions, because RetroBat doesn't document them: a path that sits under ...\roms\&lt;system&gt;\
    /// is preferred, then the last path-like argument, then an argument that is a known system.
    /// </summary>
    public static HookGameInfo GetGameInfo(IReadOnlyList<string> arguments, HookSettings cfg)
    {
        var romsName = string.IsNullOrEmpty(cfg.RomsFolderName) ? "roms" : cfg.RomsFolderName;

        var candidates = arguments.Select(Clean)
            .Where(t => t.Length > 0 && t.IndexOfAny(new[] { '\\', '/' }) >= 0 && Extension(t).Length > 0 &&
                        !NotRoms.Contains(Extension(t).ToLowerInvariant()))
            .ToList();

        string? path = candidates.FirstOrDefault(c =>
        {
            var parts = SplitPath(c);
            for (int i = 0; i < parts.Length - 2; i++)
                if (parts[i].Equals(romsName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }) ?? candidates.LastOrDefault();

        string? rom = null, system = null;
        if (path != null)
        {
            rom = NameWithoutExtension(path);
            var parts = SplitPath(path);
            for (int i = 0; i < parts.Length - 2; i++)
                if (parts[i].Equals(romsName, StringComparison.OrdinalIgnoreCase)) { system = parts[i + 1]; break; }
            if (system == null && parts.Length >= 2) system = parts[^2];
        }

        if (string.IsNullOrEmpty(system))
            system = arguments.Select(Clean).FirstOrDefault(t => t.Length > 0 &&
                         cfg.SystemToEmulator.TryGetValue(t, out var m) && !string.IsNullOrEmpty(m));

        return new HookGameInfo(path, string.IsNullOrEmpty(rom) ? null : rom, string.IsNullOrEmpty(system) ? null : system);
    }

    public static string EmulatorName(string? system, HookSettings cfg)
    {
        if (!string.IsNullOrEmpty(system) && cfg.SystemToEmulator.TryGetValue(system, out var mapped) && !string.IsNullOrEmpty(mapped))
            return mapped;
        if (!string.IsNullOrEmpty(system) && cfg.PassSystemAsEmulator) return system;
        return cfg.FallbackEmulator ?? "";
    }

    public static string Quote(string value) => "\"" + value.Replace("\"", "") + "\"";

    /// <summary>Works out what to send to LEDBlinky for one event, the same way ledblinky-hook.ps1 does.</summary>
    public static HookPlan Plan(string eventName, IReadOnlyList<string> args, HookSettings cfg)
    {
        var notes = new List<string>();
        if (cfg.Events.TryGetValue(eventName, out var on) && !on)
        {
            notes.Add("  -> event disabled in config, ignored");
            return new HookPlan(null, notes);
        }

        string? Game(bool start)
        {
            var g = GetGameInfo(args, cfg);
            var emu = EmulatorName(g.System, cfg);
            notes.Add(start
                ? $"  parsed: system='{g.System}' rom='{g.Rom}' emulator='{emu}' path='{g.Path}'"
                : $"  parsed: system='{g.System}' rom='{g.Rom}' emulator='{emu}'");
            var rom = g.Rom;
            if (rom == null && start && !string.IsNullOrEmpty(cfg.FallbackRom))
            {
                rom = cfg.FallbackRom;
                notes.Add($"  no ROM found in the arguments, using FallbackRom '{rom}'");
            }
            if (rom == null)
            {
                notes.Add("  no ROM found, nothing sent to LEDBlinky");
                return null;
            }
            var line = (start ? "" : "9 ") + Quote(rom);
            return emu.Length > 0 ? line + " " + Quote(emu) : line;
        }

        switch (eventName.ToLowerInvariant())
        {
            case "game-start": return new HookPlan(Game(start: true), notes);
            case "game-selected": return new HookPlan(Game(start: false), notes);
            case "game-end": return new HookPlan("4", notes);
            case "system-selected":
            {
                var g = GetGameInfo(args, cfg);
                var emu = EmulatorName(g.System, cfg);
                notes.Add($"  parsed: system='{g.System}' emulator='{emu}'");
                return new HookPlan(emu.Length > 0 ? "8 " + Quote(emu) : "8", notes);
            }
            case "startup": return new HookPlan("1", notes);
            case "quit": return new HookPlan("2", notes);
            default:
                notes.Add("  -> unknown event, ignored");
                return new HookPlan(null, notes);
        }
    }
}

/// <summary>
/// The whole hook program: reads the settings next to it, logs, and starts LEDBlinky.exe without waiting for it.
/// Never fails: every problem is logged and it returns 0, so a game launch is never held up.
/// </summary>
public static class HookProgram
{
    public const string ConfigName = "ledblinky-hook.json";
    public const string LogName = "ledblinky-hook.log";

    /// <param name="argv">"game-start args...", or the script's form "-EventName game-start args...";
    /// "--dry-run" or "-DryRun" anywhere means print what would be sent instead of sending it.</param>
    /// <param name="launch">Starts LEDBlinky.exe with the given arguments; replaced in tests.</param>
    public static int Run(string[] argv, string folder, Action<string, string>? launch = null, TextWriter? output = null)
    {
        var args = argv.ToList();
        bool dryRun = args.RemoveAll(a => a.Equals("--dry-run", StringComparison.OrdinalIgnoreCase) ||
                                          a.Equals("-DryRun", StringComparison.OrdinalIgnoreCase)) > 0;
        int named = args.FindIndex(a => a.Equals("-EventName", StringComparison.OrdinalIgnoreCase));
        string eventName = "";
        if (named >= 0 && named + 1 < args.Count) { eventName = args[named + 1]; args.RemoveRange(named, 2); }
        else if (args.Count > 0) { eventName = args[0]; args.RemoveAt(0); }

        var cfgPath = Path.Combine(folder, ConfigName);
        var logPath = Path.Combine(folder, LogName);
        bool logOn = true;
        int logMaxKb = 512;

        void Log(string message)
        {
            if (dryRun) output?.WriteLine(message);
            if (!logOn) return;
            try
            {
                if (File.Exists(logPath) && new FileInfo(logPath).Length > logMaxKb * 1024L)
                    File.Move(logPath, logPath + ".old", overwrite: true);
                File.AppendAllText(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}\r\n", new UTF8Encoding(false));
            }
            catch { /* logging must never break anything */ }
        }

        try
        {
            if (!File.Exists(cfgPath)) throw new FileNotFoundException("Config file not found: " + cfgPath);
            var cfg = HookSettings.Parse(File.ReadAllText(cfgPath));
            logOn = cfg.Log;
            logMaxKb = cfg.LogMaxKB;

            Log("EVENT " + eventName + "  args: " + string.Join(" ", args.Select(a => "[" + a + "]")));

            var exe = cfg.LEDBlinkyExe;
            if (!dryRun && !File.Exists(exe))
                throw new FileNotFoundException($"LEDBlinky.exe not found at: {exe} (fix LEDBlinkyExe in {cfgPath})");

            var plan = HookLogic.Plan(eventName, args, cfg);
            foreach (var n in plan.Notes) Log(n);
            if (plan.LedBlinkyArgs != null)
            {
                Log("  -> LEDBlinky.exe " + plan.LedBlinkyArgs);
                if (!dryRun) (launch ?? Start)(exe, plan.LedBlinkyArgs);
            }
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
        }
        return 0;
    }

    static void Start(string exe, string args)
    {
        using var _ = Process.Start(new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        });
    }
}
