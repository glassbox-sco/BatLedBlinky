using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BatLedBlinky.Core;

namespace BatLedBlinky.SelfTest;

public static class Program
{
    static int _passed;
    static int _failed;

    static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  ok    " + name); }
        else { _failed++; Console.WriteLine("  FAIL  " + name); }
    }

    static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ledblinky-setup-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string FakeRetroBat(string root)
    {
        var rb = Path.Combine(root, "RetroBat");
        Directory.CreateDirectory(Path.Combine(rb, "emulationstation"));
        return rb;
    }

    public static int Main()
    {
        var root = NewTempDir();
        try
        {
            Console.WriteLine("Embedded resources");
            var script = HookResources.Script;
            Check(script.Contains("param(") && script.Contains("-EventName") || script.Contains("$EventName"), "hook script is embedded");
            Check(script.Contains("LEDBlinky.exe"), "hook script mentions LEDBlinky.exe");
            Check(script.All(c => c < 128), "hook script is pure ASCII (needed for Windows PowerShell 5.1)");
            Check(HookResources.DefaultConfigJson.All(c => c < 128), "default config is pure ASCII");

            Console.WriteLine("Default config");
            var def = HookConfig.Default();
            Check(def.SystemToEmulator.TryGetValue("mame", out var mame) && mame == "MAME", "mame maps to MAME");
            Check(def.SystemToEmulator.TryGetValue("fbneo", out var fb) && fb == "MAME FBNeo", "fbneo maps to 'MAME FBNeo'");
            Check(def.PassSystemAsEmulator, "systems not in the list are passed through");
            Check(def.Events.TryGetValue("game-start", out var gs) && gs, "game-start enabled by default");
            Check(def.Log && def.LogMaxKB == 512, "logging on by default");

            Console.WriteLine("Config round trip");
            def.SystemToEmulator["snes"] = "Super Nintendo & Friends \u00e9";
            def.FallbackEmulator = "OTHER";
            var cfgPath = Path.Combine(root, "cfg", "ledblinky-hook.json");
            def.Save(cfgPath);
            var bytes = File.ReadAllBytes(cfgPath);
            var text = Encoding.UTF8.GetString(bytes);
            Check(!(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF), "saved without a BOM");
            Check(bytes.All(b => b < 128), "saved as pure ASCII (non-ASCII is escaped)");
            Check(text.Contains("\r\n") && !text.Replace("\r\n", "").Contains('\n'), "saved with Windows line endings only");
            var back = HookConfig.Load(cfgPath);
            Check(back.SystemToEmulator["snes"] == "Super Nintendo & Friends \u00e9", "special characters survive a round trip");
            Check(back.FallbackEmulator == "OTHER", "fallback emulator survives a round trip");
            using (var doc = JsonDocument.Parse(text))
            {
                var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
                foreach (var key in new[] { "LEDBlinkyExe", "RomsFolderName", "SystemToEmulator", "PassSystemAsEmulator",
                                            "FallbackEmulator", "FallbackRom", "Events", "Log", "LogMaxKB" })
                    Check(names.Contains(key), "JSON has the key the hook reads: " + key);
            }

            Console.WriteLine("Recognising RetroBat");
            Check(!HookInstaller.LooksLikeRetroBat(null), "null path is not RetroBat");
            Check(!HookInstaller.LooksLikeRetroBat(""), "empty path is not RetroBat");
            Check(!HookInstaller.LooksLikeRetroBat(Path.Combine(root, "nope")), "missing folder is not RetroBat");
            Check(!HookInstaller.LooksLikeRetroBat(root), "folder without emulationstation is not RetroBat");
            var rb = FakeRetroBat(root);
            Check(HookInstaller.LooksLikeRetroBat(rb), "folder with emulationstation is RetroBat");
            Check(!HookInstaller.GetState(rb).AnyHook, "nothing installed at first");

            Console.WriteLine("Install");
            var exe = Path.Combine(root, "LEDBlinky", "LEDBlinky.exe");
            var log1 = HookInstaller.Install(rb, exe);
            Check(log1.Count > 0, "install reports what it did");
            Check(File.Exists(HookPaths.ScriptFile(rb)), "hook script written");
            Check(File.ReadAllText(HookPaths.ScriptFile(rb)) == script, "hook script matches the embedded copy");
            Check(File.Exists(HookPaths.ConfigFile(rb)), "config written");
            Check(HookConfig.Load(HookPaths.ConfigFile(rb)).LEDBlinkyExe == exe, "config holds the LEDBlinky path");
            Check(HookPaths.AllEvents.Length == 6, "six events are installed");
            foreach (var e in HookPaths.AllEvents)
                Check(File.Exists(HookPaths.WrapperFile(rb, e)), "wrapper installed for " + e);
            var wrapper = File.ReadAllText(HookPaths.WrapperFile(rb, "game-start"));
            Check(wrapper.Contains("-EventName game-start %*"), "wrapper passes the event name and all arguments");
            Check(wrapper.Contains(@"%~dp0..\_ledblinky\ledblinky-hook.ps1"), "wrapper points at the shared script");
            Check(wrapper.Contains("\r\n") && !wrapper.Replace("\r\n", "").Contains('\n'), "wrapper has Windows line endings");
            Check(wrapper.TrimEnd().EndsWith("exit /b 0"), "wrapper always exits 0");
            var st = HookInstaller.GetState(rb);
            Check(st.AnyHook && st.ScriptInstalled && st.Events["game-end"], "state reports the hooks as installed");

            Console.WriteLine("Update keeps user settings");
            var cfg = HookConfig.Load(HookPaths.ConfigFile(rb));
            cfg.SystemToEmulator["mycore"] = "My Emulator";
            cfg.Save(HookPaths.ConfigFile(rb));
            var exe2 = Path.Combine(root, "elsewhere", "LEDBlinky.exe");
            HookInstaller.Install(rb, exe2);
            var cfg2 = HookConfig.Load(HookPaths.ConfigFile(rb));
            Check(cfg2.SystemToEmulator.ContainsKey("mycore"), "custom mapping kept on update");
            Check(cfg2.LEDBlinkyExe == exe2, "LEDBlinky path updated on update");
            foreach (var e in HookPaths.AllEvents)
                Check(File.Exists(HookPaths.WrapperFile(rb, e)), "wrapper still installed after an update for " + e);

            Console.WriteLine("Corrupt config");
            File.WriteAllText(HookPaths.ConfigFile(rb), "{ this is not json");
            var log2 = HookInstaller.Install(rb, exe);
            Check(File.Exists(HookPaths.ConfigFile(rb) + ".bad"), "corrupt config is backed up");
            Check(HookConfig.Load(HookPaths.ConfigFile(rb)).SystemToEmulator.ContainsKey("mame"), "corrupt config replaced by defaults");
            Check(log2.Any(l => l.Contains(".bad")), "user is told about the backup");

            Console.WriteLine("Uninstall");
            var log3 = HookInstaller.Uninstall(rb);
            Check(log3.Count > 0, "uninstall reports what it did");
            Check(!HookInstaller.GetState(rb).AnyHook, "no hooks left");
            Check(File.Exists(HookPaths.ConfigFile(rb)), "settings left in place");
            Check(HookInstaller.Uninstall(rb).Any(l => l.Contains("no hooks")), "uninstalling twice is harmless");
            Check(HookInstaller.Uninstall(Path.Combine(root, "nope")).Count == 0, "uninstall on a bad path does nothing");

            bool threw = false;
            try { HookInstaller.Install(Path.Combine(root, "nope"), exe); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "install into a non-RetroBat folder is refused");

            Console.WriteLine("Hook runner arguments");
            var args = HookRunner.BuildArguments(@"C:\RetroBat\x y\hook.ps1", "game-start", true,
                new[] { "mame", @"C:\RetroBat\roms\mame\sf2.zip", "Game \"quoted\"" });
            Check(args == "-NoProfile -ExecutionPolicy Bypass -File \"C:\\RetroBat\\x y\\hook.ps1\" -EventName game-start -DryRun " +
                          "\"mame\" \"C:\\RetroBat\\roms\\mame\\sf2.zip\" \"Game quoted\"", "arguments are quoted correctly");
            Check(!HookRunner.BuildArguments("a.ps1", "game-end", false, Array.Empty<string>()).Contains("-DryRun"), "no -DryRun when sending for real");
            Check(HookRunner.BuildArguments("a.ps1", "x", false, new[] { @"C:\dir\" }).EndsWith("\"C:\\dir\""), "trailing backslash cannot escape the closing quote");

            Console.WriteLine("Log tail");
            var logPath = Path.Combine(root, "log", "ledblinky-hook.log");
            Check(HookLog.Tail(logPath) == "", "missing log gives empty text");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.WriteAllLines(logPath, Enumerable.Range(1, 1000).Select(i => "line " + i));
            var tail = HookLog.Tail(logPath, 400).Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Check(tail.Length == 400 && tail[0] == "line 601" && tail[^1] == "line 1000", "tail returns the last 400 lines");
            using (var writer = new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                writer.Write(Encoding.UTF8.GetBytes("line 1001\r\n"));
                writer.Flush();
                Check(HookLog.Tail(logPath, 3).EndsWith("line 1001"), "log can be read while another process has it open");
            }
            HookLog.Clear(logPath);
            Check(new FileInfo(logPath).Length == 0, "log can be cleared");

            Console.WriteLine("Settings");
            var sp = Path.Combine(root, "settings", "settings.json");
            new AppSettings { RetroBatPath = @"D:\RB", LedBlinkyExe = @"D:\LB\LEDBlinky.exe" }.Save(sp);
            var s = AppSettings.Load(sp);
            Check(s.RetroBatPath == @"D:\RB" && s.LedBlinkyExe == @"D:\LB\LEDBlinky.exe", "settings round trip");
            File.WriteAllText(sp, "{\"RetroBatPath\":\"D:\\\\RB\",\"Experimental\":true}");
            Check(AppSettings.Load(sp).RetroBatPath == @"D:\RB", "an old settings file with the removed Experimental option still loads");
            File.WriteAllText(sp, "garbage");
            Check(AppSettings.Load(sp).RetroBatPath == "", "broken settings file gives defaults");

            Console.WriteLine("Fast hook program (ledblinky-hook.exe)");
            var hs = HookSettings.Parse(HookResources.DefaultConfigJson);
            Check(hs.SystemToEmulator["FBNEO"] == "MAME FBNeo" && hs.PassSystemAsEmulator && hs.Events["game-start"] && hs.LogMaxKB == 512,
                "reads the same ledblinky-hook.json, without reflection");
            var g = HookLogic.GetGameInfo(new[] { "mame", "mame", @"C:\RetroBat\roms\mame\sf2.zip" }, hs);
            Check(g.Rom == "sf2" && g.System == "mame", "finds the ROM and system in a game-start's arguments");
            g = HookLogic.GetGameInfo(new[] { "snes", "snes9x", "\"C:\\RetroBat\\roms\\snes\\Super Mario World (USA).zip\"" }, hs);
            Check(g.Rom == "Super Mario World (USA)" && g.System == "snes", "handles quotes, spaces and brackets");
            g = HookLogic.GetGameInfo(new[] { @"C:\RetroBat\emulators\retroarch\retroarch.exe", @"D:\Games\psx\Crash.cue", @"C:\RetroBat\roms\psx\ff7.m3u" }, hs);
            Check(g.Rom == "ff7" && g.System == "psx", "prefers the path under roms, ignores the emulator's .exe");
            g = HookLogic.GetGameInfo(new[] { @"D:\Games\psx\Crash.cue" }, hs);
            Check(g.Rom == "Crash" && g.System == "psx", "without a roms folder, the parent folder is the system");
            g = HookLogic.GetGameInfo(new[] { "cps2" }, hs);
            Check(g.Rom == null && g.System == "cps2", "a known system name on its own is recognised");
            Check(HookLogic.EmulatorName("fbneo", hs) == "MAME FBNeo" && HookLogic.EmulatorName("snes", hs) == "snes", "same emulator names as the script");

            var plan = HookLogic.Plan("game-start", new[] { "mame", @"C:\RetroBat\roms\mame\sf2.zip" }, hs);
            Check(plan.LedBlinkyArgs == "\"sf2\" \"MAME\"", "game start: LEDBlinky.exe \"sf2\" \"MAME\"");
            Check(HookLogic.Plan("game-selected", new[] { @"C:\RetroBat\roms\cps2\sfa3.zip" }, hs).LedBlinkyArgs == "9 \"sfa3\" \"MAME CPS2\"", "game selected: 9 rom emulator");
            Check(HookLogic.Plan("system-selected", new[] { "cps2" }, hs).LedBlinkyArgs == "8 \"MAME CPS2\"", "system selected: 8 emulator");
            Check(HookLogic.Plan("game-end", Array.Empty<string>(), hs).LedBlinkyArgs == "4" &&
                  HookLogic.Plan("startup", Array.Empty<string>(), hs).LedBlinkyArgs == "1" &&
                  HookLogic.Plan("quit", Array.Empty<string>(), hs).LedBlinkyArgs == "2", "game end 4, startup 1, quit 2");
            Check(HookLogic.Plan("nonsense", Array.Empty<string>(), hs).LedBlinkyArgs == null, "unknown events send nothing");
            var noRom = HookLogic.Plan("game-start", new[] { "mame" }, hs);
            Check(noRom.LedBlinkyArgs == null && noRom.Notes.Any(n => n.Contains("no ROM found")), "no ROM: nothing sent, and the log says why");
            var hsOff = HookSettings.Parse("{ \"Events\": { \"game-selected\": false }, \"FallbackRom\": \"default\", \"SystemToEmulator\": {} }");
            Check(HookLogic.Plan("game-selected", new[] { @"C:\r\roms\mame\a.zip" }, hsOff).LedBlinkyArgs == null, "a disabled event sends nothing");
            Check(HookLogic.Plan("game-start", Array.Empty<string>(), hsOff).LedBlinkyArgs == "\"default\"", "FallbackRom is used for a game start with no ROM");

            var hookDir = Path.Combine(root, "hookdir");
            Directory.CreateDirectory(hookDir);
            var fakeLb = Path.Combine(root, "LB", "LEDBlinky.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(fakeLb)!);
            File.WriteAllText(fakeLb, "");
            var cfgJson = HookResources.DefaultConfigJson.Replace(@"C:\\LEDBlinky\\LEDBlinky.exe", fakeLb.Replace("\\", "\\\\"));
            File.WriteAllText(Path.Combine(hookDir, HookProgram.ConfigName), cfgJson);
            var launched = new List<(string Exe, string Args)>();
            Check(HookProgram.Run(new[] { "game-selected", "cps2", @"C:\RetroBat\roms\cps2\sfa3.zip" }, hookDir, (e, a) => launched.Add((e, a))) == 0,
                "the program always exits 0");
            Check(launched.Count == 1 && launched[0].Exe == fakeLb && launched[0].Args == "9 \"sfa3\" \"MAME CPS2\"", "it starts LEDBlinky.exe with the right command");
            var hookLog = File.ReadAllText(Path.Combine(hookDir, HookProgram.LogName));
            Check(hookLog.Contains("EVENT game-selected  args: [cps2] [C:\\RetroBat\\roms\\cps2\\sfa3.zip]") &&
                  hookLog.Contains("-> LEDBlinky.exe 9 \"sfa3\" \"MAME CPS2\""), "it writes the same log as the script");
            var printed = new StringWriter();
            launched.Clear();
            HookProgram.Run(new[] { "-EventName", "game-start", "-DryRun", @"C:\RetroBat\roms\mame\sf2.zip" }, hookDir, (e, a) => launched.Add((e, a)), printed);
            Check(launched.Count == 0 && printed.ToString().Contains("-> LEDBlinky.exe \"sf2\" \"MAME\""), "a dry run prints instead of sending (script-style arguments work too)");
            Check(HookProgram.Run(new[] { "game-start" }, Path.Combine(root, "nowhere"), (e, a) => launched.Add((e, a))) == 0 && launched.Count == 0,
                "a missing config never fails the launch");

            Console.WriteLine("Installing the fast hook");
            var rbFast = FakeRetroBat(Path.Combine(root, "fast"));
            var fakeExeBytes = new byte[] { 0x4D, 0x5A, 1, 2, 3 };
            var fastLog = HookInstaller.Install(rbFast, exe, fakeExeBytes);
            Check(File.ReadAllBytes(HookPaths.ExeFile(rbFast)).SequenceEqual(fakeExeBytes) && File.Exists(HookPaths.ScriptFile(rbFast)),
                "installs ledblinky-hook.exe, and keeps the script as a fallback");
            var fastWrapper = File.ReadAllText(HookPaths.WrapperFile(rbFast, "game-selected"));
            Check(fastWrapper.Contains("\"%~dp0..\\_ledblinky\\ledblinky-hook.exe\" game-selected %*") && !fastWrapper.Contains("powershell"),
                "the hooks call the fast program, not PowerShell");
            Check(fastLog.Any(l => l.Contains("fast hook program")), "the user is told");
            HookInstaller.Install(rbFast, exe, null);
            Check(File.ReadAllText(HookPaths.WrapperFile(rbFast, "game-selected")).Contains("powershell.exe"), "a build without the program falls back to PowerShell");
            Check(HookRunner.BuildExeArguments("game-start", true, new[] { "mame", @"C:\x y\sf2.zip" }) == "game-start --dry-run \"mame\" \"C:\\x y\\sf2.zip\"",
                "the Test tab runs the program with the right arguments");

            Console.WriteLine("About info");
            var ver = AppInfo.GetVersion(typeof(AppInfo).Assembly);
            Check(System.Text.RegularExpressions.Regex.IsMatch(ver, @"^\d+\.\d+\.\d+$"), "version looks like 1.2.3 (got " + ver + ")");
            Check(ver == "0.1.9", "version comes from Directory.Build.props (0.1.9)");
            Check(AppInfo.Author == "Calum Roberts" && AppInfo.YearMade == 2026, "author and year are set");
            Check(AppInfo.Copyright == "\u00a9 2026 Calum Roberts", "copyright line");
            Check(AppInfo.Name == "BatLedBlinky", "app name");
            Check(AppInfo.IssuesUrl.EndsWith("/issues") && AppInfo.RepositoryUrl.StartsWith("https://github.com/"), "links look right");

            Console.WriteLine("Update check");
            Check(UpdateChecker.IsNewer("v0.1.8", "0.1.4"), "v0.1.8 is newer than 0.1.4");
            Check(UpdateChecker.IsNewer("0.2.0", "0.1.9"), "0.2.0 is newer than 0.1.9");
            Check(UpdateChecker.IsNewer("v1.0.0", "0.9.9"), "1.0.0 is newer than 0.9.9");
            Check(!UpdateChecker.IsNewer("v0.1.4", "0.1.4"), "same version is not newer");
            Check(!UpdateChecker.IsNewer("v0.1.3", "0.1.4"), "older version is not newer");
            Check(!UpdateChecker.IsNewer("nonsense", "0.1.4"), "a tag that isn't a version is ignored");
            Check(!UpdateChecker.IsNewer(null, "0.1.4"), "null tag is ignored");
            Check(UpdateChecker.IsNewer("v0.1.10", "0.1.9"), "0.1.10 is newer than 0.1.9 (numbers, not text)");
            Check(UpdateChecker.ApiUrl == "https://api.github.com/repos/glassbox-sco/BatLedBlinky/releases?per_page=20", "API address");
            var rel = UpdateChecker.ParseReleases("{\"tag_name\":\"v0.2.0\",\"html_url\":\"https://github.com/glassbox-sco/BatLedBlinky/releases/tag/v0.2.0\"}", "0.1.4");
            Check(rel.Checked && rel.IsNewer && rel.LatestVersion == "0.2.0" && rel.Url.EndsWith("/tag/v0.2.0"), "newer release is reported");
            var same = UpdateChecker.ParseReleases("{\"tag_name\":\"v0.1.4\",\"html_url\":\"https://github.com/x/y\"}", "0.1.4");
            Check(same.Checked && !same.IsNewer, "same release is reported as up to date");
            var evil = UpdateChecker.ParseReleases("{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://evil.example/x\"}", "0.1.4");
            Check(evil.IsNewer && evil.Url.StartsWith("https://github.com/glassbox-sco/"), "a non-GitHub link is replaced with the project's");
            Check(!UpdateChecker.ParseReleases("not json", "0.1.4").Checked, "bad JSON means not checked");
            { var r = UpdateChecker.ParseReleases("{}", "0.1.4"); Check(r.Checked && r.LatestVersion == "" && !r.IsNewer, "an answer with no tag means no release to offer"); }
            var ok = UpdateChecker.CheckAsync("0.1.4", new FakeHttp(System.Net.HttpStatusCode.OK, "{\"tag_name\":\"v0.3.0\"}")).GetAwaiter().GetResult();
            Check(ok.Checked && ok.IsNewer && ok.LatestVersion == "0.3.0", "a successful response is read");
            var nf = UpdateChecker.CheckAsync("0.1.4", new FakeHttp(System.Net.HttpStatusCode.NotFound, "{}")).GetAwaiter().GetResult();
            Check(!nf.Checked, "404 (no releases yet) means not checked");
            var off = UpdateChecker.CheckAsync("0.1.4", new FakeHttp(null, "")).GetAwaiter().GetResult();
            Check(!off.Checked && !off.IsNewer, "no network means not checked, and no crash");
            Check(new AppSettings().CheckForUpdates, "update check is on by default");

            
            var lst = UpdateChecker.ParseReleases("[{\"tag_name\":\"v0.1.4\",\"prerelease\":true,\"html_url\":\"https://github.com/a/b/releases/tag/v0.1.4\"},{\"tag_name\":\"v0.1.9\",\"prerelease\":true,\"html_url\":\"https://github.com/a/b/releases/tag/v0.1.9\"},{\"tag_name\":\"v0.2.0\",\"draft\":true},{\"tag_name\":\"v0.1.2\"}]", "0.1.4");
            Check(lst.Checked && lst.IsNewer && lst.LatestVersion == "0.1.9", "newest pre-release counts, drafts are skipped");
            var none = UpdateChecker.ParseReleases("[]", "0.1.4");
            Check(none.Checked && none.LatestVersion == "" && !none.IsNewer, "no releases yet is a normal answer");
            Check(UpdateChecker.CheckAsync("0.1.4", new FakeHttp(System.Net.HttpStatusCode.NotFound, "{}")).GetAwaiter().GetResult().Problem.Contains("404"), "404 explains itself");
            Check(UpdateChecker.CheckAsync("0.1.4", new FakeHttp(null, "")).GetAwaiter().GetResult().Problem.Contains("offline"), "network error shows the reason");

Console.WriteLine("LEDBlinky path helper");
            var lbDir = Path.Combine(root, "LB");
            Directory.CreateDirectory(lbDir);
            Check(Detector.ResolveLedBlinkyExe(lbDir) == Path.Combine(lbDir, "LEDBlinky.exe"), "folder becomes folder/LEDBlinky.exe");
            Check(Detector.ResolveLedBlinkyExe("  \"C:\\x\\LEDBlinky.exe\"  ") == "C:\\x\\LEDBlinky.exe", "quotes and spaces are trimmed");
            Check(Detector.ResolveLedBlinkyExe(null) == "", "null gives empty");
            _ = Detector.FindRetroBat();
            _ = Detector.FindLedBlinky();
            Check(true, "auto-detection runs without throwing");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  FAIL  unexpected exception: " + ex);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }

        Console.WriteLine();
        Console.WriteLine($"{_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
}

sealed class FakeHttp : System.Net.Http.HttpMessageHandler
{
    readonly System.Net.HttpStatusCode? _status;
    readonly string _body;
    public FakeHttp(System.Net.HttpStatusCode? status, string body) { _status = status; _body = body; }

    protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(
        System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
    {
        if (_status == null) throw new System.Net.Http.HttpRequestException("offline");
        return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(_status.Value)
        {
            Content = new System.Net.Http.StringContent(_body)
        });
    }
}
