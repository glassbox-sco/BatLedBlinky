using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LedBlinkySetup.Core;

public sealed record RunResult(int ExitCode, string Output, bool TimedOut);

/// <summary>Runs the real hook script, the same way RetroBat's .bat files do, for the Test tab.</summary>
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

    public static RunResult RunHook(string scriptPath, string eventName, bool dryRun, IEnumerable<string> hookArgs,
                                    int timeoutMs = 20000)
    {
        var psi = new ProcessStartInfo(PowerShellExe, BuildArguments(scriptPath, eventName, dryRun, hookArgs))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(scriptPath) ?? Environment.CurrentDirectory
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start PowerShell.");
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
