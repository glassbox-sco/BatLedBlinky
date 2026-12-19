using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BatLedBlinky.Core;

/// <summary>The app's own remembered choices (not the hook's config).</summary>
public sealed class AppSettings
{
    public string RetroBatPath { get; set; } = "";
    public string LedBlinkyExe { get; set; } = "";
    public bool Experimental { get; set; }
    public bool CheckForUpdates { get; set; } = true;

    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatLedBlinky");

    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load(string? path = null)
    {
        try
        {
            path ??= FilePath;
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
        }
        catch { /* a broken settings file just means "start fresh" */ }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        try
        {
            path ??= FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* not being able to remember a path must never crash the app */ }
    }
}

public static class HookLog
{
    /// <summary>Last lines of the hook's log. Safe to call while the hook is writing to it.</summary>
    public static string Tail(string path, int maxLines = 400)
    {
        if (!File.Exists(path)) return "";

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long start = Math.Max(0, fs.Length - 256 * 1024);
        fs.Seek(start, SeekOrigin.Begin);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        var lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        if (start > 0 && lines.Count > 0) lines.RemoveAt(0);          // first line is probably cut in half
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Count - maxLines)));
    }

    public static void Clear(string path)
    {
        if (!File.Exists(path)) return;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }
}
