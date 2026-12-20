using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace BatLedBlinky.Core;

/// <summary>The hook script and default config that are embedded in the app.</summary>
public static class HookResources
{
    public static string Script => Read("ledblinky-hook.ps1");
    public static string DefaultConfigJson => Read("ledblinky-hook.json");

    /// <summary>The fast hook program (ledblinky-hook.exe), or null when this build doesn't include it.</summary>
    public static byte[]? HookExe
    {
        get
        {
            using var stream = typeof(HookResources).Assembly.GetManifestResourceStream("ledblinky-hook.exe");
            if (stream == null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
    }

    static string Read(string name)
    {
        var asm = typeof(HookResources).Assembly;
        using var stream = asm.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException("Embedded resource missing: " + name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

/// <summary>Mirrors ledblinky-hook.json, the file the PowerShell hook reads.</summary>
public sealed class HookConfig
{
    public string LEDBlinkyExe { get; set; } = @"C:\LEDBlinky\LEDBlinky.exe";
    public string RomsFolderName { get; set; } = "roms";
    public Dictionary<string, string> SystemToEmulator { get; set; } = new();
    public bool PassSystemAsEmulator { get; set; } = true;
    public string FallbackEmulator { get; set; } = "";
    public string FallbackRom { get; set; } = "";
    public Dictionary<string, bool> Events { get; set; } = new();
    public bool Log { get; set; } = true;
    public int LogMaxKB { get; set; } = 512;

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static HookConfig Parse(string json) =>
        JsonSerializer.Deserialize<HookConfig>(json, Options) ?? new HookConfig();

    public static HookConfig Load(string path) => Parse(File.ReadAllText(path));

    public static HookConfig Default() => Parse(HookResources.DefaultConfigJson);

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>
    /// Writes UTF-8 without a BOM and with Windows line endings. The default JSON encoder escapes anything
    /// that is not plain ASCII, which keeps the file safe for Windows PowerShell 5.1 to read.
    /// </summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var text = ToJson().Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n";
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
