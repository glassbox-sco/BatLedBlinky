using System;
using System.Collections.Generic;
using System.Linq;

namespace IpacLed.Core;

/// <summary>Decides which buttons should be lit in which colour, and turns that into an LED frame.</summary>
public sealed class ProfileEngine
{
    readonly AppConfig _c;
    readonly MameInfo _mame;

    public ProfileEngine(AppConfig config, MameInfo mame)
    {
        _c = config;
        _mame = mame;
    }

    public bool IsArcade(string? system) =>
        !string.IsNullOrEmpty(system) && _c.ArcadeSystems.Contains(system, StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Idle() => new(_c.IdleColors);

    public (int Players, int Buttons, string Source) Describe(string rom, GameProfile? gp = null)
    {
        gp ??= _c.GameProfiles.GetValueOrDefault(rom.ToLowerInvariant());

        int players, buttons;
        string source;
        if (_mame.TryGet(rom, out var e))
        {
            players = e.Players;
            buttons = e.Buttons;
            source = "MAME data";
        }
        else
        {
            players = _c.FallbackPlayers;
            buttons = _c.FallbackButtons;
            source = "fallback (game not in MAME data)";
        }

        if (gp?.Players != null) { players = gp.Players.Value; source += " + override"; }
        if (gp?.Buttons != null) { buttons = gp.Buttons.Value; if (!source.Contains("override")) source += " + override"; }

        // Only 2 players and 6 buttons exist on this panel.
        players = Math.Clamp(players, 1, 2);
        buttons = Math.Clamp(buttons, 0, 6);
        return (players, buttons, source);
    }

    public Dictionary<string, string> ForGame(string rom, GameProfile? profileOverride = null)
    {
        var gp = profileOverride ?? _c.GameProfiles.GetValueOrDefault(rom.ToLowerInvariant());
        var (players, buttons, _) = Describe(rom, gp);
        var colors = new Dictionary<string, string>();

        for (int p = 1; p <= players; p++)
        {
            for (int b = 1; b <= buttons; b++)
                colors[$"P{p}_B{b}"] = _c.ActionPalette.GetValueOrDefault($"B{b}", "#FFFFFF");
            colors[$"P{p}_START"] = _c.StartColor;
            colors[$"P{p}_COIN"] = _c.CoinColor;
        }

        for (int m = 1; m <= 4; m++)
            colors[$"MENU{m}"] = _c.GameMenuColor;

        if (gp != null)
            foreach (var (id, color) in gp.Colors)
                colors[id] = color;

        return colors;
    }

    /// <summary>Converts button colours to a 96-byte frame using the wiring table and master brightness.</summary>
    public byte[] Render(IReadOnlyDictionary<string, string> colors)
    {
        var frame = new byte[LedDevice.Channels];
        double k = Math.Clamp(_c.Brightness, 0, 100) / 100.0;

        foreach (var (id, text) in colors)
        {
            if (!ColorUtil.TryParse(text, out var r, out var g, out var b)) continue;
            if (!_c.Wiring.TryGetValue(id, out var w)) continue;
            Put(frame, w.R, r, k);
            Put(frame, w.G, g, k);
            Put(frame, w.B, b, k);
        }
        return frame;
    }

    static void Put(byte[] frame, int channel, byte value, double k)
    {
        if (channel >= 1 && channel <= frame.Length)
            frame[channel - 1] = (byte)Math.Round(value * k);
    }
}
