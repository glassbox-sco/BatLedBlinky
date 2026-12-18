using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using IpacLed.Core;
using IpacLed.Views;
using Forms = System.Windows.Forms;

namespace IpacLed;

/// <summary>Owns the device, config, tray icon, event pipe and main window.</summary>
public sealed class AppHost
{
    public AppConfig Config { get; }
    public LedDevice Device { get; } = new();
    public MameInfo Mame { get; } = new();
    public ProfileEngine Engine { get; }

    public event Action<string>? Log;

    readonly bool _startMinimized;
    readonly CancellationTokenSource _cts = new();
    readonly object _logLock = new();
    Forms.NotifyIcon? _tray;
    MainWindow? _window;

    static string LogFile => Path.Combine(AppConfig.Dir, "events.log");

    public AppHost(bool startMinimized)
    {
        _startMinimized = startMinimized;
        Config = AppConfig.Load();
        Mame.LoadCache();
        Engine = new ProfileEngine(Config, Mame);
    }

    public void Start()
    {
        Device.Connect(Config.DllPath);
        ApplyIdle();

        _window = new MainWindow(this);

        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "IPAC LED Bridge",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        _tray.ContextMenuStrip.Items.Add("Open settings", null, (_, _) => ShowWindow());
        _tray.ContextMenuStrip.Items.Add("All LEDs off", null, (_, _) => Device.AllOff());
        _tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Exit());
        _tray.DoubleClick += (_, _) => ShowWindow();

        _ = Task.Run(() => Ipc.ServeAsync(HandleEventAsync, _cts.Token));

        Write("Started. Waiting for RetroBat events.");
        if (!_startMinimized) ShowWindow();
    }

    public void ShowWindow()
    {
        if (_window == null) return;
        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void SaveConfig()
    {
        try { Config.Save(); }
        catch (Exception e) { Write("Could not save settings: " + e.Message); }
    }

    public void Write(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {message}";
        try
        {
            lock (_logLock)
            {
                Directory.CreateDirectory(AppConfig.Dir);
                if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 1_000_000)
                    File.Delete(LogFile);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
        Log?.Invoke(line);
    }

    public bool Apply(IReadOnlyDictionary<string, string> colors) => Device.Send(Engine.Render(colors));

    public bool ApplyIdle() => Apply(Engine.Idle());

    Task HandleEventAsync(string[] args)
    {
        var ev = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        // The raw arguments are logged so you can see exactly what RetroBat sends.
        Write($"EVENT {ev}  args: [{string.Join(" | ", rest)}]");

        switch (ev)
        {
            case "game-start":
            case "game-selected":
            case "game-select":
            {
                if (ev != "game-start" && !Config.PreviewOnSelect)
                {
                    ApplyIdle();
                    break;
                }

                var (system, rom) = EventArgsParser.Parse(rest);
                if (rom != null && Engine.IsArcade(system))
                {
                    var (players, buttons, source) = Engine.Describe(rom);
                    Write($"  -> arcade game '{rom}' on '{system}': {players} player(s), {buttons} button(s) [{source}]");
                    Apply(Engine.ForGame(rom));
                }
                else
                {
                    Write($"  -> not an arcade game (system '{system}', rom '{rom ?? "none"}'): idle lighting");
                    ApplyIdle();
                }
                break;
            }

            case "game-end":
            case "system-select":
            case "system-selected":
            case "system-browsing":
                ApplyIdle();
                break;

            case "show":
                Application.Current.Dispatcher.InvokeAsync(() => ShowWindow());
                break;

            case "quit":
            case "shutdown":
            case "reboot":
                Device.AllOff();
                break;

            default:
                Write("  -> event ignored");
                break;
        }
        return Task.CompletedTask;
    }

    public void Exit()
    {
        _cts.Cancel();
        SaveConfig();
        if (Config.OffOnExit) Device.AllOff();
        Device.Dispose();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_window != null)
            {
                _window.AllowClose = true;
                _window.Close();
            }
            Application.Current.Shutdown();
        });
    }
}
