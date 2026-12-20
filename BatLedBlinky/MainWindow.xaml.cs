using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BatLedBlinky.Core;
using Microsoft.Win32;

namespace BatLedBlinky;

public sealed class HookRow
{
    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public Brush StateBrush { get; set; } = Brushes.Gray;
}

public sealed class MapRow
{
    public string SystemName { get; set; } = "";
    public string EmulatorName { get; set; } = "";
}

public partial class MainWindow : Window
{
    const string AppTitle = "BatLedBlinky";

    static readonly Brush Good = MakeBrush("#4ADE80");
    static readonly Brush Bad = MakeBrush("#F87171");
    static readonly Brush Warn = MakeBrush("#FBBF24");
    static readonly Brush Muted = MakeBrush("#8B93A7");

    readonly AppSettings _settings = AppSettings.Load();
    readonly ObservableCollection<HookRow> _hookRows = new();
    readonly ObservableCollection<MapRow> _mapRows = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    bool _loading = true;
    string? _configShownFor;

    static Brush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    string RetroBatPath => RetroBatBox.Text.Trim().Trim('"');
    string LedBlinkyExe => Detector.ResolveLedBlinkyExe(LedBlinkyBox.Text);

    public MainWindow()
    {
        InitializeComponent();
        InitAbout();

        HooksList.ItemsSource = _hookRows;
        MapGrid.ItemsSource = _mapRows;

        RetroBatBox.Text = _settings.RetroBatPath;
        LedBlinkyBox.Text = _settings.LedBlinkyExe;
        TestSystemBox.Text = "mame";
        TestRomBox.Text = "sf2.zip";

        if (string.IsNullOrWhiteSpace(RetroBatBox.Text))
            RetroBatBox.Text = Detector.FindRetroBat() ?? "";
        if (string.IsNullOrWhiteSpace(LedBlinkyBox.Text))
            LedBlinkyBox.Text = Detector.FindLedBlinky() ?? "";

        _timer.Tick += (_, _) =>
        {
            if (AutoRefreshBox.IsChecked == true && ReferenceEquals(Tabs.SelectedItem, LogTab)) RefreshLog();
        };
        _timer.Start();

        Closing += (_, _) => SaveSettings();

        UpdateCheckBox.IsChecked = _settings.CheckForUpdates;
        if (_settings.CheckForUpdates) _ = RunUpdateCheck(manual: false);

        _loading = false;
        RefreshState(forceReloadConfig: true);
        RefreshLog();
    }

    // ------------------------------------------------------------------ state

    void SaveSettings()
    {
        _settings.RetroBatPath = RetroBatPath;
        _settings.LedBlinkyExe = LedBlinkyBox.Text.Trim().Trim('"');
        _settings.Save();
    }

    static void SetStatus(TextBlock target, string text, Brush brush)
    {
        target.Text = text;
        target.Foreground = brush;
    }

    void RefreshState(bool forceReloadConfig = false)
    {
        var rb = RetroBatPath;
        bool rbOk = HookInstaller.LooksLikeRetroBat(rb);

        if (rbOk) SetStatus(RetroBatStatus, "\u2713  Found RetroBat", Good);
        else if (rb.Length == 0) SetStatus(RetroBatStatus, "Choose your RetroBat folder, or press Find it.", Muted);
        else SetStatus(RetroBatStatus, "\u2717  That doesn't look like RetroBat (no 'emulationstation' folder inside).", Bad);

        var exe = LedBlinkyExe;
        if (exe.Length == 0) SetStatus(LedBlinkyStatus, "Choose LEDBlinky.exe, or press Find it.", Muted);
        else if (File.Exists(exe)) SetStatus(LedBlinkyStatus, "\u2713  Found LEDBlinky", Good);
        else SetStatus(LedBlinkyStatus, "\u2717  No file at that path.", Bad);

        var state = HookInstaller.GetState(rbOk ? rb : null);
        _hookRows.Clear();
        foreach (var ev in HookPaths.AllEvents)
        {
            bool on = state.Events[ev];
            _hookRows.Add(new HookRow
            {
                Name = ev,
                State = on ? "installed" : "not installed",
                StateBrush = on ? Good : Muted
            });
        }

        InstallButton.IsEnabled = rbOk;
        RemoveButton.IsEnabled = state.AnyHook;

        if (state.AnyHook)
        {
            StatusPillText.Text = "Hooks installed";
            StatusPillText.Foreground = Good;
        }
        else if (rbOk)
        {
            StatusPillText.Text = "Ready to install";
            StatusPillText.Foreground = Warn;
        }
        else
        {
            StatusPillText.Text = "Setup needed";
            StatusPillText.Foreground = Bad;
        }

        FooterText.Text = rbOk
            ? "Hooks live in: " + HookPaths.SharedDir(rb)
            : "Pick your RetroBat folder to get started.";

        // Load the settings into the Systems tab when the file they come from changes (not on every keystroke).
        var cfgFile = rbOk ? HookPaths.ConfigFile(rb) : "";
        var key = (cfgFile.Length > 0 && File.Exists(cfgFile)) ? cfgFile : "defaults";
        if (forceReloadConfig || key != _configShownFor)
        {
            LoadConfigIntoUi(key == "defaults" ? null : cfgFile);
            _configShownFor = key;
        }
    }

    void LoadConfigIntoUi(string? cfgFile)
    {
        HookConfig cfg;
        try { cfg = cfgFile != null ? HookConfig.Load(cfgFile) : HookConfig.Default(); }
        catch { cfg = HookConfig.Default(); }

        _mapRows.Clear();
        foreach (var pair in cfg.SystemToEmulator)
            _mapRows.Add(new MapRow { SystemName = pair.Key, EmulatorName = pair.Value });

        PassSystemBox.IsChecked = cfg.PassSystemAsEmulator;
        FallbackEmuBox.Text = cfg.FallbackEmulator;
        FallbackRomBox.Text = cfg.FallbackRom;
        SaveMapResult.Text = "";
    }

    static void Info(string text) =>
        MessageBox.Show(text, AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);

    // ------------------------------------------------------------------ setup tab

    void PathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        RefreshState();
    }

    void BrowseRetroBat_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Select your RetroBat folder" };
        if (dialog.ShowDialog() == true) RetroBatBox.Text = dialog.FolderName;
    }

    void DetectRetroBat_Click(object sender, RoutedEventArgs e)
    {
        var found = Detector.FindRetroBat();
        if (found != null) RetroBatBox.Text = found;
        else Info("Couldn't find RetroBat in the usual places. Press Browse and pick the folder yourself.");
    }

    void BrowseLedBlinky_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select LEDBlinky.exe",
            Filter = "LEDBlinky|LEDBlinky.exe|Programs (*.exe)|*.exe"
        };
        if (dialog.ShowDialog() == true) LedBlinkyBox.Text = dialog.FileName;
    }

    void DetectLedBlinky_Click(object sender, RoutedEventArgs e)
    {
        var found = Detector.FindLedBlinky();
        if (found != null) LedBlinkyBox.Text = found;
        else Info("Couldn't find LEDBlinky in the usual places. Press Browse and pick LEDBlinky.exe yourself.");
    }

    void Install_Click(object sender, RoutedEventArgs e)
    {
        var rb = RetroBatPath;
        var exe = LedBlinkyExe;

        if (!HookInstaller.LooksLikeRetroBat(rb))
        {
            Info("Choose your RetroBat folder first.");
            return;
        }

        if (!File.Exists(exe))
        {
            var answer = MessageBox.Show(
                "LEDBlinky.exe wasn't found at:\n\n" + (exe.Length == 0 ? "(no path entered)" : exe) +
                "\n\nInstall the hooks anyway? You can fix the path later and press Install again.",
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
        }

        try
        {
            var done = HookInstaller.Install(rb, exe);
            SetStatus(ResultText, string.Join(Environment.NewLine, done) +
                Environment.NewLine + Environment.NewLine + "Restart RetroBat for the hooks to take effect.", Good);
            SaveSettings();
            RefreshState(forceReloadConfig: true);
            RefreshLog();
        }
        catch (Exception ex)
        {
            SetStatus(ResultText, "Couldn't install: " + ex.Message, Bad);
        }
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Remove the LEDBlinky hooks from RetroBat?\n\nYour settings and log are kept.",
            AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        try
        {
            var done = HookInstaller.Uninstall(RetroBatPath);
            SetStatus(ResultText, string.Join(Environment.NewLine, done), Muted);
            RefreshState();
        }
        catch (Exception ex)
        {
            SetStatus(ResultText, "Couldn't remove: " + ex.Message, Bad);
        }
    }

    // ------------------------------------------------------------------ systems tab

    void SaveMap_Click(object sender, RoutedEventArgs e)
    {
        var rb = RetroBatPath;
        if (!HookInstaller.LooksLikeRetroBat(rb) || !File.Exists(HookPaths.ConfigFile(rb)))
        {
            Info("Install the hooks first (Setup tab). They create the settings file that this tab edits.");
            return;
        }

        try
        {
            MapGrid.CommitEdit(DataGridEditingUnit.Row, true);

            var cfg = HookConfig.Load(HookPaths.ConfigFile(rb));
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in _mapRows)
            {
                var system = (row.SystemName ?? "").Trim().ToLowerInvariant();
                var emulator = (row.EmulatorName ?? "").Trim();
                if (system.Length == 0 || emulator.Length == 0) continue;
                map[system] = emulator;
            }

            cfg.SystemToEmulator = new Dictionary<string, string>(map);
            cfg.PassSystemAsEmulator = PassSystemBox.IsChecked == true;
            cfg.FallbackEmulator = FallbackEmuBox.Text.Trim();
            cfg.FallbackRom = FallbackRomBox.Text.Trim();

            var exe = LedBlinkyExe;
            if (exe.Length > 0) cfg.LEDBlinkyExe = exe;

            cfg.Save(HookPaths.ConfigFile(rb));

            // Show the list as saved (blank rows dropped, names lower-cased).
            _mapRows.Clear();
            foreach (var pair in map) _mapRows.Add(new MapRow { SystemName = pair.Key, EmulatorName = pair.Value });

            SetStatus(SaveMapResult, "\u2713  Saved. Takes effect the next time a game starts.", Good);
        }
        catch (Exception ex)
        {
            SetStatus(SaveMapResult, "Couldn't save: " + ex.Message, Bad);
        }
    }

    void ResetMap_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Put the system list and fallback options back to their defaults?\n\nNothing is saved until you press Save changes.",
            AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        LoadConfigIntoUi(null);
        SetStatus(SaveMapResult, "Defaults loaded. Press Save changes to keep them.", Muted);
    }

    // ------------------------------------------------------------------ test tab

    void Preview_Click(object sender, RoutedEventArgs e) => _ = RunTestAsync(dryRun: true, stop: false);
    void SendStart_Click(object sender, RoutedEventArgs e) => _ = RunTestAsync(dryRun: false, stop: false);
    void SendStop_Click(object sender, RoutedEventArgs e) => _ = RunTestAsync(dryRun: false, stop: true);

    async Task RunTestAsync(bool dryRun, bool stop)
    {
        var rb = RetroBatPath;
        // The same hook RetroBat runs: the fast program when installed, otherwise the PowerShell script.
        var script = !HookInstaller.LooksLikeRetroBat(rb) ? ""
            : File.Exists(HookPaths.ExeFile(rb)) ? HookPaths.ExeFile(rb) : HookPaths.ScriptFile(rb);
        if (script.Length == 0 || !File.Exists(script))
        {
            TestOutput.Text = "Install the hooks first (Setup tab).";
            return;
        }

        var system = TestSystemBox.Text.Trim();
        var rom = TestRomBox.Text.Trim();
        if (!stop && (system.Length == 0 || rom.Length == 0))
        {
            TestOutput.Text = "Enter a system and a ROM file name.";
            return;
        }

        var romPath = rom.IndexOfAny(new[] { '\\', '/' }) >= 0 ? rom : Path.Combine(rb, "roms", system, rom);
        var eventName = stop ? "game-end" : "game-start";
        var hookArgs = stop ? Array.Empty<string>() : new[] { system, romPath };

        PreviewButton.IsEnabled = StartButton.IsEnabled = StopButton.IsEnabled = false;
        TestOutput.Text = "Running...";
        try
        {
            var result = await Task.Run(() => HookRunner.RunHook(script, eventName, dryRun, hookArgs));
            var header = dryRun ? $"Preview of {eventName} (nothing was sent)" : $"Sent {eventName} to LEDBlinky";
            var body = result.Output.Length > 0 ? result.Output : "(the hook printed nothing)";
            var footer = result.TimedOut
                ? "The hook took too long and was stopped."
                : dryRun ? "" : "Done. See the Log tab for what the hook decided.";
            TestOutput.Text = string.Join(Environment.NewLine,
                new[] { header, new string('-', header.Length), body, "", footer }.Where(s => s != null));
        }
        catch (Exception ex)
        {
            TestOutput.Text = "Couldn't run the hook: " + ex.Message;
        }
        finally
        {
            PreviewButton.IsEnabled = StartButton.IsEnabled = StopButton.IsEnabled = true;
        }

        if (!dryRun) RefreshLog();
    }

    // ------------------------------------------------------------------ log tab

    string? LogPath => HookInstaller.LooksLikeRetroBat(RetroBatPath) ? HookPaths.LogFile(RetroBatPath) : null;

    void RefreshLog()
    {
        var path = LogPath;
        if (path == null)
        {
            LogBox.Text = "";
            return;
        }

        try
        {
            var text = HookLog.Tail(path);
            if (text.Length == 0) text = "(the log is empty. It fills up as RetroBat starts and stops games.)";
            if (text != LogBox.Text)
            {
                LogBox.Text = text;
                LogBox.ScrollToEnd();
            }
        }
        catch (Exception ex)
        {
            LogBox.Text = "Couldn't read the log: " + ex.Message;
        }
    }

    void RefreshLog_Click(object sender, RoutedEventArgs e) => RefreshLog();

    void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        var path = LogPath;
        if (path == null || !File.Exists(path))
        {
            Info("There is no log file yet. It appears after RetroBat starts or stops a game.");
            return;
        }

        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Info("Couldn't open the log: " + ex.Message); }
    }

    void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        var path = LogPath;
        if (path == null || !File.Exists(path)) return;

        try
        {
            HookLog.Clear(path);
            RefreshLog();
        }
        catch (Exception ex) { Info("Couldn't clear the log: " + ex.Message); }
    }

    // ------------------------------------------------------------------ about tab

    void InitAbout()
    {
        AboutName.Text = AppInfo.Name;
        AboutVersion.Text = "Version " + AppInfo.Version + " (" + AppInfo.Stage + ")";
        AboutMadeBy.Text = $"Made in {AppInfo.YearMade} by {AppInfo.Author}. {AppInfo.BuiltWith}.";
        AboutDescription.Text = AppInfo.Description;
        AboutVersionValue.Text = AppInfo.Version + " (" + AppInfo.Stage + ")";
        AboutYearValue.Text = AppInfo.YearMade.ToString();
        AboutAuthorValue.Text = AppInfo.Author + ", built with Claude";
        AboutFolderValue.Text = AppSettings.Dir;
        AboutGitHubButton.Tag = AppInfo.RepositoryUrl;
        AboutWebsiteButton.Tag = AppInfo.WebsiteUrl;
        AboutIssuesButton.Tag = AppInfo.IssuesUrl;
        FooterVersion.Text = "v" + AppInfo.Version + " " + AppInfo.Stage;
    }

    async Task RunUpdateCheck(bool manual)
    {
        if (manual) UpdateStatus.Text = "Checking...";
        var result = await UpdateChecker.CheckAsync(AppInfo.Version);

        if (result.Checked && result.IsNewer)
        {
            UpdateText.Text = $"Version {result.LatestVersion} is available. You have {AppInfo.Version}.";
            UpdateButton.Tag = result.Url;
            UpdateBanner.Visibility = Visibility.Visible;
            UpdateStatus.Text = $"Version {result.LatestVersion} is available.";
        }
        else if (manual)
        {
            UpdateStatus.Text = !result.Checked ? result.Problem
                : result.LatestVersion.Length == 0 ? "No releases have been published yet."
                : $"You're up to date (version {AppInfo.Version}).";
        }
        else
        {
            UpdateStatus.Text = "";
        }
    }

    void CheckNow_Click(object sender, RoutedEventArgs e) => _ = RunUpdateCheck(manual: true);

    void UpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.CheckForUpdates = UpdateCheckBox.IsChecked == true;
        SaveSettings();
    }

    static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Info("Couldn't open " + target + ":\n\n" + ex.Message); }
    }

    void OpenLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url }) OpenShell(url);
    }

    void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(AppSettings.Dir); } catch { /* opening will report the problem */ }
        OpenShell(AppSettings.Dir);
    }
}
