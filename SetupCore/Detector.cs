using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LedBlinkySetup.Core;

/// <summary>Looks in the usual places for RetroBat and LEDBlinky.</summary>
public static class Detector
{
    static IEnumerable<string> Roots()
    {
        var list = new List<string>();
        foreach (var drive in new[] { "C", "D", "E", "F" }) list.Add(drive + @":\");
        list.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        list.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        list.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        list.Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        return list.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public static string? FindRetroBat()
    {
        foreach (var root in Roots())
        {
            try
            {
                var candidate = Path.Combine(root, "RetroBat");
                if (HookInstaller.LooksLikeRetroBat(candidate)) return candidate;
            }
            catch { /* unreadable drive: skip */ }
        }
        return null;
    }

    public static string? FindLedBlinky()
    {
        foreach (var root in Roots())
        {
            try
            {
                var candidate = Path.Combine(root, "LEDBlinky", "LEDBlinky.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { /* unreadable drive: skip */ }
        }
        return null;
    }

    /// <summary>Accepts either the LEDBlinky folder or the exe itself, and returns the exe path.</summary>
    public static string ResolveLedBlinkyExe(string? input)
    {
        var text = (input ?? "").Trim().Trim('"');
        if (text.Length == 0) return "";
        try
        {
            if (Directory.Exists(text)) return Path.Combine(text, "LEDBlinky.exe");
        }
        catch { /* fall through */ }
        return text;
    }
}
