using System;
using System.Linq;

namespace IpacLed.Core;

/// <summary>
/// Works out the system and ROM name from whatever arguments EmulationStation passed.
/// The exact argument order differs between events and versions, so this looks for a ROM file path
/// (the part after "roms\" gives the system) instead of relying on positions.
/// </summary>
public static class EventArgsParser
{
    static readonly char[] Seps = { '\\', '/' };

    public static (string System, string? Rom) Parse(string[] args)
    {
        string? path = args.FirstOrDefault(a => a.IndexOfAny(Seps) >= 0 && System.IO.Path.HasExtension(a.Trim('"')));
        path ??= args.FirstOrDefault(a =>
            a.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            a.EndsWith(".7z", StringComparison.OrdinalIgnoreCase));
        path = path?.Trim('"');

        string? rom = path == null ? null : System.IO.Path.GetFileNameWithoutExtension(path);

        string system = "";
        if (path != null)
        {
            var parts = path.Split(Seps, StringSplitOptions.RemoveEmptyEntries);
            int i = Array.FindIndex(parts, p => p.Equals("roms", StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && i + 1 < parts.Length - 1) system = parts[i + 1];
        }

        if (system.Length == 0 && args.Length > 0 && args[0].IndexOfAny(new[] { '\\', '/', '.' }) < 0)
            system = args[0];

        return (system.ToLowerInvariant(), rom);
    }
}
