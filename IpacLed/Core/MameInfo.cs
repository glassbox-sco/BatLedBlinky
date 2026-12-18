using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace IpacLed.Core;

/// <summary>
/// Player and button counts for every MAME game, read once from "mame -listxml" and cached.
/// </summary>
public sealed class MameInfo
{
    public readonly record struct Entry(int Players, int Buttons);

    Dictionary<string, int[]> _db = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _db.Count;

    static string CachePath => Path.Combine(AppConfig.Dir, "mame-controls.json");

    public bool TryGet(string rom, out Entry entry)
    {
        if (_db.TryGetValue(rom, out var v))
        {
            entry = new Entry(v[0], v[1]);
            return true;
        }
        entry = default;
        return false;
    }

    public void LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return;
            var d = JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText(CachePath));
            if (d != null) _db = new Dictionary<string, int[]>(d, StringComparer.OrdinalIgnoreCase);
        }
        catch { /* a bad cache just means "rebuild it" */ }
    }

    static int ParseInt(string? s) => int.TryParse(s, out var v) ? v : 0;

    public Task BuildAsync(string mameExe, Action<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        if (!File.Exists(mameExe)) throw new FileNotFoundException("MAME executable not found.", mameExe);

        var psi = new ProcessStartInfo(mameExe, "-listxml")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(mameExe)!,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Could not start MAME.");
        proc.ErrorDataReceived += (_, _) => { };
        proc.BeginErrorReadLine();

        var db = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreWhitespace = true };
        using var xr = XmlReader.Create(proc.StandardOutput, settings);

        progress("Reading MAME game list (this takes a minute)...");
        xr.MoveToContent();
        int seen = 0;
        while (!xr.EOF)
        {
            ct.ThrowIfCancellationRequested();
            if (xr.NodeType == XmlNodeType.Element && xr.Name == "machine")
            {
                var el = (XElement)XNode.ReadFrom(xr);
                seen++;
                if (seen % 10000 == 0) progress($"...{seen} machines read");

                var name = (string?)el.Attribute("name");
                if (name == null || (string?)el.Attribute("isdevice") == "yes") continue;

                var input = el.Element("input");
                if (input == null) continue;

                int players = ParseInt((string?)input.Attribute("players"));
                int buttons = 0;
                foreach (var c in input.Elements("control"))
                    buttons = Math.Max(buttons, ParseInt((string?)c.Attribute("buttons")));

                db[name] = new[] { players, buttons };
            }
            else
            {
                xr.Read();
            }
        }

        proc.WaitForExit();
        if (db.Count == 0) throw new InvalidOperationException("MAME returned no games. Is this the right executable?");

        _db = db;
        Directory.CreateDirectory(AppConfig.Dir);
        File.WriteAllText(CachePath, JsonSerializer.Serialize(db));
        progress($"MAME control data built: {db.Count} games.");
    }, ct);
}
