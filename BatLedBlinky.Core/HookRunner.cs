using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BatLedBlinky.Core;

public sealed record RunResult(int ExitCode, string Output, bool TimedOut);

/// <summary>Runs the real hook, the same way RetroBat's .bat files do, for the Test tab.</summary>
public static class HookRunner
{
    public static string PowerShellExe => OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh";

    static string Quote(string value) => "\"" + value.Replace("\"", "").TrimEnd('\\') + "\"";

    public static string BuildArguments(string scriptPath, string eventName, bool dryRun, IEnumerable<string> hookArgs)
    {
        var sb = new StringBuilder();
        sb.Append("-NoProfile -ExecutionPolicy Bypass -File ").Append(Quote(scriptPath));
        sb.Append(" -EventName ").Append(eventName);
        if (dryRun) sb.Append(" -DryRun");
        foreach (var a in hookArgs) sb.Append(' ').Append(Quote(a));
        return sb.ToString();
    }

    /// <summary>Arguments for the fast hook program: the event, --dry-run if asked, then the hook's arguments.</summary>
    public static string BuildExeArguments(string eventName, bool dryRun, IEnumerable<string> hookArgs)
    {
        var sb = new StringBuilder(eventName);
        if (dryRun) sb.Append(" --dry-run");
        foreach (var a in hookArgs) sb.Append(' ').Append(Quote(a));
        return sb.ToString();
    }

    /// <summary>Runs the installed hook: ledblinky-hook.exe if it's a .exe, otherwise the PowerShell script.</summary>
    public static RunResult RunHook(string hookPath, string eventName, bool dryRun, IEnumerable<string> hookArgs,
                                    int timeoutMs = 20000)
    {
        bool exe = hookPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        var psi = new ProcessStartInfo(exe ? hookPath : PowerShellExe,
            exe ? BuildExeArguments(eventName, dryRun, hookArgs) : BuildArguments(hookPath, eventName, dryRun, hookArgs))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(hookPath) ?? Environment.CurrentDirectory
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start the hook.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(true); } catch { /* already gone */ }
            return new RunResult(-1, "Timed out waiting for the hook script.", true);
        }

        process.WaitForExit();
        var text = (stdout.Result + stderr.Result).Trim();
        return new RunResult(process.ExitCode, text, false);
    }
}
