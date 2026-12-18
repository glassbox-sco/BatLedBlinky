using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace IpacLed.Core;

/// <summary>The 20 physical buttons: 2x6 action, start/coin per player, 4 menu.</summary>
public static class ButtonIds
{
    public static readonly string[] All = Build();

    static string[] Build()
    {
        var l = new List<string>();
        for (int p = 1; p <= 2; p++)
            for (int b = 1; b <= 6; b++)
                l.Add($"P{p}_B{b}");
        l.AddRange(new[] { "P1_START", "P2_START", "P1_COIN", "P2_COIN", "MENU1", "MENU2", "MENU3", "MENU4" });
        return l.ToArray();
    }

    public static string Label(string id)
    {
        if (id.StartsWith("MENU", StringComparison.Ordinal)) return "Menu button " + id[4..];
        var player = id[1];
        var rest = id[3..];
        return rest switch
        {
            "START" => $"Player {player} Start",
            "COIN" => $"Player {player} Coin",
            _ => $"Player {player} Button {rest[1..]}"
        };
    }
}

/// <summary>LED channel numbers (1-96) for one RGB button. 0 = not wired.</summary>
public sealed class ButtonCfg
{
    public int R { get; set; }
    public int G { get; set; }
    public int B { get; set; }
}

/// <summary>Per-game override. Colors map button id to "#RRGGBB" or "off".</summary>
public sealed class GameProfile
{
    public int? Players { get; set; }
    public int? Buttons { get; set; }
    public Dictionary<string, string> Colors { get; set; } = new();
}

public static class ColorUtil
{
    /// <summary>Parses "#RRGGBB". Returns false for "off", empty or invalid input.</summary>
    public static bool TryParse(string? s, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        if (s.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length != 6) return false;
        return byte.TryParse(s[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && byte.TryParse(s[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }
}

public sealed class AppConfig
{
    // --- device / paths ---
    public string DllPath { get; set; } = "";
    public int Brightness { get; set; } = 100;
    public bool OffOnExit { get; set; } = true;
    public string RetroBatPath { get; set; } = "";
    public string MamePath { get; set; } = "";

    // --- behaviour ---
    /// <summary>Show a game's controls while it is highlighted in the menu (needs the game-selected event).</summary>
    public bool PreviewOnSelect { get; set; } = true;
    public List<string> ArcadeSystems { get; set; } = new()
    {
        "mame", "fbneo", "neogeo", "cps1", "cps2", "cps3", "atomiswave", "naomi", "model2", "model3"
    };
    /// <summary>Used when an arcade game is not found in the MAME data.</summary>
    public int FallbackPlayers { get; set; } = 2;
    public int FallbackButtons { get; set; } = 6;

    // --- wiring: button id -> R/G/B channel numbers ---
    public Dictionary<string, ButtonCfg> Wiring { get; set; } = new();

    // --- colours ---
    public Dictionary<string, string> ActionPalette { get; set; } = new()
    {
        ["B1"] = "#FF0000", ["B2"] = "#FFFF00", ["B3"] = "#00FF00",
        ["B4"] = "#00FFFF", ["B5"] = "#0050FF", ["B6"] = "#FF00FF"
    };
    public string StartColor { get; set; } = "#FFFFFF";
    public string CoinColor { get; set; } = "#FFB000";
    /// <summary>Colour of the 4 menu buttons while a game runs ("off" = dark).</summary>
    public string GameMenuColor { get; set; } = "off";
    /// <summary>Colours while browsing the frontend. Missing button = off.</summary>
    public Dictionary<string, string> IdleColors { get; set; } = new()
    {
        ["MENU1"] = "#0080FF", ["MENU2"] = "#0080FF", ["MENU3"] = "#0080FF", ["MENU4"] = "#0080FF",
        ["P1_START"] = "#FFFFFF", ["P2_START"] = "#FFFFFF",
        ["P1_COIN"] = "#FFB000", ["P2_COIN"] = "#FFB000"
    };

    /// <summary>Per-game overrides keyed by lower-case ROM name (e.g. "sf2").</summary>
    public Dictionary<string, GameProfile> GameProfiles { get; set; } = new();

    // --- persistence ---
    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IpacLed");
    public static string FilePath => Path.Combine(Dir, "config.json");

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Opt);
                if (cfg != null) return cfg;
            }
        }
        catch
        {
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { /* ignore */ }
        }
        return new AppConfig();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opt));
        File.Move(tmp, FilePath, true);
    }
}
