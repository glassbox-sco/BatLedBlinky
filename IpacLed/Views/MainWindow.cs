using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IpacLed.Core;
using Forms = System.Windows.Forms;

namespace IpacLed.Views;

public sealed class MainWindow : Window
{
    readonly AppHost _h;
    AppConfig C => _h.Config;

    public bool AllowClose;

    readonly TextBox _log = new()
    {
        IsReadOnly = true,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontFamily = new FontFamily("Consolas"),
        MinHeight = 170
    };
    readonly TextBlock _devStatus = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    readonly TextBlock _mameState = new() { Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center };

    readonly Dictionary<string, TextBox[]> _wireBoxes = new();
    readonly TextBlock _wireInfo = new() { Margin = new Thickness(4) };

    public MainWindow(AppHost host)
    {
        _h = host;
        Title = "IPAC LED Bridge";
        Width = 1020;
        Height = 780;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var tabs = new TabControl { Margin = new Thickness(6) };
        tabs.Items.Add(new TabItem { Header = "Status & setup", Content = Ui.Scroll(BuildStatus()) });
        tabs.Items.Add(new TabItem { Header = "Wiring", Content = Ui.Scroll(BuildWiring()) });
        tabs.Items.Add(new TabItem { Header = "Colours", Content = Ui.Scroll(BuildColors()) });
        tabs.Items.Add(new TabItem { Header = "Games", Content = Ui.Scroll(BuildGames()) });

        var save = Ui.Btn("Save settings", (_, _) => { _h.SaveConfig(); _h.Write("Settings saved."); }, 120);
        var bottom = Ui.Row(save, Ui.Lbl("Settings also save automatically when you close this window. The app keeps running in the tray."));

        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(tabs);
        Content = root;

        Closing += (_, e) =>
        {
            _h.SaveConfig();
            if (!AllowClose)
            {
                e.Cancel = true;
                Hide();
            }
        };

        _h.Log += line => Dispatcher.InvokeAsync(() =>
        {
            _log.AppendText(line + Environment.NewLine);
            _log.ScrollToEnd();
        });

        RefreshDevice();
        RefreshMame();
        UpdateWireInfo();
    }

    void RefreshDevice() => _devStatus.Text = _h.Device.Status;

    void RefreshMame() =>
        _mameState.Text = _h.Mame.Count > 0
            ? $"{_h.Mame.Count} games in the MAME control data."
            : "No MAME control data yet. Pick mame.exe and build it (takes about a minute).";

    byte[] WhiteAll()
    {
        var all = ButtonIds.All.ToDictionary(id => id, _ => "#FFFFFF");
        return _h.Engine.Render(all);
    }

    // ------------------------------------------------------------------ Status tab

    UIElement BuildStatus()
    {
        var p = new StackPanel { Margin = new Thickness(12) };

        // Device
        var dll = Ui.Tb(C.DllPath, 430);
        dll.LostFocus += (_, _) => C.DllPath = dll.Text.Trim();
        var bright = new Slider { Minimum = 0, Maximum = 100, Width = 220, Value = C.Brightness, VerticalAlignment = VerticalAlignment.Center };
        var brightLbl = Ui.Lbl($"{C.Brightness}%", 40);
        bright.ValueChanged += (_, _) =>
        {
            C.Brightness = (int)bright.Value;
            brightLbl.Text = $"{C.Brightness}%";
        };
        bright.PreviewMouseUp += (_, _) => _h.Device.Send(_h.Engine.Render(_h.Engine.Idle()));

        var offExit = new CheckBox { Content = "Turn LEDs off when the app exits", IsChecked = C.OffOnExit, Margin = new Thickness(4) };
        offExit.Click += (_, _) => C.OffOnExit = offExit.IsChecked == true;

        p.Children.Add(Ui.Group("Device (I-PAC Ultimate I/O)", Ui.Col(
            _devStatus,
            Ui.Row(Ui.Lbl("PacDrive64.dll path (optional):"), dll),
            Ui.Row(
                Ui.Btn("Connect / reconnect", (_, _) => { _h.Device.Connect(C.DllPath); RefreshDevice(); }),
                Ui.Btn("All off", (_, _) => _h.Device.AllOff()),
                Ui.Btn("All white", (_, _) => _h.Device.Send(WhiteAll())),
                Ui.Btn("Show idle colours", (_, _) => _h.ApplyIdle())),
            Ui.Row(Ui.Lbl("Brightness:"), bright, brightLbl),
            offExit)));

        // Behaviour
        var systems = Ui.Tb(string.Join(", ", C.ArcadeSystems), 430);
        systems.LostFocus += (_, _) =>
            C.ArcadeSystems = systems.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var preview = new CheckBox
        {
            Content = "Show a game's controls while it is highlighted in the menu (needs the game-selected event)",
            IsChecked = C.PreviewOnSelect, Margin = new Thickness(4)
        };
        preview.Click += (_, _) => C.PreviewOnSelect = preview.IsChecked == true;
        p.Children.Add(Ui.Group("Arcade lighting", Ui.Col(
            Ui.Row(Ui.Lbl("Arcade system names:"), systems),
            Ui.Lbl("Games on other systems just get the idle colours for now."),
            preview)));

        // RetroBat
        var rb = Ui.Tb(C.RetroBatPath, 430);
        rb.LostFocus += (_, _) => C.RetroBatPath = rb.Text.Trim();
        p.Children.Add(Ui.Group("RetroBat hooks", Ui.Col(
            Ui.Row(Ui.Lbl("RetroBat folder:"), rb, Ui.Btn("Browse...", (_, _) =>
            {
                using var d = new Forms.FolderBrowserDialog { Description = "Select your RetroBat folder" };
                if (d.ShowDialog() == Forms.DialogResult.OK) { rb.Text = d.SelectedPath; C.RetroBatPath = d.SelectedPath; }
            })),
            Ui.Row(
                Ui.Btn("Install hooks", (_, _) =>
                {
                    if (!RetroBatHooks.LooksLikeRetroBat(C.RetroBatPath))
                    {
                        MessageBox.Show("That folder doesn't look like RetroBat (no retrobat.exe or emulationstation folder).");
                        return;
                    }
                    var exe = Environment.ProcessPath ?? "IpacLed.exe";
                    var result = RetroBatHooks.Install(C.RetroBatPath, exe);
                    _h.SaveConfig();
                    MessageBox.Show(result + "\nIf you move IpacLed.exe, install the hooks again.");
                }),
                Ui.Btn("Remove hooks", (_, _) =>
                {
                    if (RetroBatHooks.LooksLikeRetroBat(C.RetroBatPath))
                        MessageBox.Show(RetroBatHooks.Uninstall(C.RetroBatPath));
                })),
            Ui.Lbl("Restart RetroBat after installing. Run a game, then check the log below to see what RetroBat sent.")
        )));

        // MAME
        var mame = Ui.Tb(C.MamePath, 430);
        mame.LostFocus += (_, _) => C.MamePath = mame.Text.Trim();
        var build = Ui.Btn("Build MAME control data", null!);
        build.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(C.MamePath))
            {
                MessageBox.Show("Pick mame.exe first.");
                return;
            }
            build.IsEnabled = false;
            try
            {
                await _h.Mame.BuildAsync(C.MamePath, s => _h.Write(s), CancellationToken.None);
            }
            catch (Exception e)
            {
                _h.Write("MAME data build failed: " + e.Message);
                MessageBox.Show("Could not build the MAME data:\n" + e.Message);
            }
            build.IsEnabled = true;
            RefreshMame();
        };
        p.Children.Add(Ui.Group("MAME control data", Ui.Col(
            Ui.Row(Ui.Lbl("mame.exe:"), mame, Ui.Btn("Browse...", (_, _) =>
            {
                using var d = new Forms.OpenFileDialog { Filter = "MAME (mame*.exe)|mame*.exe|Executables (*.exe)|*.exe" };
                if (d.ShowDialog() == Forms.DialogResult.OK) { mame.Text = d.FileName; C.MamePath = d.FileName; }
            })),
            Ui.Row(build, _mameState),
            Ui.Lbl("Tells the app how many players and buttons each game uses, so only those buttons light up.")
        )));

        p.Children.Add(Ui.Group("Event log (also saved to %AppData%\\IpacLed\\events.log)", _log));
        return p;
    }

    // ------------------------------------------------------------------ Wiring tab

    ButtonCfg Wire(string id)
    {
        if (!C.Wiring.TryGetValue(id, out var w)) C.Wiring[id] = w = new ButtonCfg();
        return w;
    }

    void SyncWireBoxes()
    {
        foreach (var (id, boxes) in _wireBoxes)
        {
            var w = Wire(id);
            boxes[0].Text = w.R == 0 ? "" : w.R.ToString();
            boxes[1].Text = w.G == 0 ? "" : w.G.ToString();
            boxes[2].Text = w.B == 0 ? "" : w.B.ToString();
        }
        UpdateWireInfo();
    }

    void UpdateWireInfo()
    {
        var used = C.Wiring.Values.SelectMany(w => new[] { w.R, w.G, w.B }).Where(c => c > 0).ToList();
        var dupes = used.GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(c => c).ToList();
        _wireInfo.Text = $"{used.Count} of {ButtonIds.All.Length * 3} channels assigned. " +
                         (dupes.Count == 0 ? "No channel is used twice." : "Used more than once: " + string.Join(", ", dupes));
        _wireInfo.Foreground = dupes.Count == 0 ? Brushes.Black : Brushes.Firebrick;
    }

    UIElement BuildWiring()
    {
        var p = new StackPanel { Margin = new Thickness(12) };
        p.Children.Add(Ui.Lbl("Each RGB button needs three LED channels (1-96) on the Ultimate I/O. Fill them in by hand, " +
                              "fill them in order, or use the channel scanner to find them."));

        // Sequential fill
        var start = Ui.Tb("1", 50);
        var order = new ComboBox { Width = 80, Margin = new Thickness(4), ItemsSource = new[] { "RGB", "GRB", "BRG", "RBG", "GBR", "BGR" }, SelectedIndex = 0 };
        p.Children.Add(Ui.Group("Quick fill: 3 consecutive channels per button, in the order listed below", Ui.Row(
            Ui.Lbl("First channel:"), start,
            Ui.Lbl("Wire order:"), order,
            Ui.Btn("Fill", (_, _) =>
            {
                if (!int.TryParse(start.Text, out int ch) || ch < 1) return;
                foreach (var id in ButtonIds.All)
                {
                    var w = Wire(id);
                    for (int i = 0; i < 3; i++)
                    {
                        int channel = ch + i <= LedDevice.Channels ? ch + i : 0;
                        switch (((string)order.SelectedItem)[i])
                        {
                            case 'R': w.R = channel; break;
                            case 'G': w.G = channel; break;
                            default: w.B = channel; break;
                        }
                    }
                    ch += 3;
                }
                SyncWireBoxes();
            }),
            Ui.Btn("Clear all", (_, _) =>
            {
                C.Wiring.Clear();
                SyncWireBoxes();
            }))));

        // Table
        var grid = new StackPanel();
        grid.Children.Add(Ui.Row(Ui.Lbl("Button", 170), Ui.Lbl("Red", 50), Ui.Lbl("Green", 50), Ui.Lbl("Blue", 50)));
        foreach (var id in ButtonIds.All)
        {
            var w = Wire(id);
            var r = Ui.Tb(w.R == 0 ? "" : w.R.ToString(), 46);
            var g = Ui.Tb(w.G == 0 ? "" : w.G.ToString(), 46);
            var b = Ui.Tb(w.B == 0 ? "" : w.B.ToString(), 46);
            _wireBoxes[id] = new[] { r, g, b };
            Hook(r, id, 0);
            Hook(g, id, 1);
            Hook(b, id, 2);
            var flash = Ui.Btn("Flash R-G-B-white", (_, _) => _ = FlashAsync(id));
            grid.Children.Add(Ui.Row(Ui.Lbl(ButtonIds.Label(id), 170), r, g, b, flash));
        }
        p.Children.Add(Ui.Group("Button to channel table", Ui.Col(grid, _wireInfo)));

        // Scanner
        int scan = 1;
        var scanLbl = Ui.Lbl("Channel 1", 90);
        void Light()
        {
            scanLbl.Text = $"Channel {scan}";
            var f = new byte[LedDevice.Channels];
            f[scan - 1] = 255;
            _h.Device.Send(f);
        }

        var target = new ComboBox
        {
            Width = 170, Margin = new Thickness(4),
            ItemsSource = ButtonIds.All.Select(id => ButtonIds.Label(id)).ToList(), SelectedIndex = 0
        };
        var colour = new ComboBox { Width = 70, Margin = new Thickness(4), ItemsSource = new[] { "Red", "Green", "Blue" }, SelectedIndex = 0 };
        CancellationTokenSource? cycle = null;
        var auto = Ui.Btn("Auto-cycle: off", null!, 120);
        auto.Click += (_, _) =>
        {
            if (cycle != null)
            {
                cycle.Cancel();
                cycle = null;
                auto.Content = "Auto-cycle: off";
                return;
            }
            var cts = cycle = new CancellationTokenSource();
            auto.Content = "Auto-cycle: on";
            _ = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        scan = scan % LedDevice.Channels + 1;
                        Light();
                    });
                    try { await Task.Delay(1500, cts.Token); } catch (OperationCanceledException) { }
                }
            });
        };

        p.Children.Add(Ui.Group("Channel scanner: lights one channel at a time so you can see which button and colour it is", Ui.Col(
            Ui.Row(
                Ui.Btn("< Previous", (_, _) => { scan = scan == 1 ? LedDevice.Channels : scan - 1; Light(); }),
                scanLbl,
                Ui.Btn("Next >", (_, _) => { scan = scan % LedDevice.Channels + 1; Light(); }),
                auto,
                Ui.Btn("Stop (all off)", (_, _) => _h.Device.AllOff())),
            Ui.Row(
                Ui.Lbl("The lit channel is the"), colour, Ui.Lbl("LED of"), target,
                Ui.Btn("Assign and go to next", (_, _) =>
                {
                    var id = ButtonIds.All[target.SelectedIndex];
                    var w = Wire(id);
                    switch (colour.SelectedIndex)
                    {
                        case 0: w.R = scan; break;
                        case 1: w.G = scan; break;
                        default: w.B = scan; break;
                    }
                    SyncWireBoxes();
                    scan = scan % LedDevice.Channels + 1;
                    Light();
                })))));

        return p;
    }

    void Hook(TextBox box, string id, int index)
    {
        box.TextChanged += (_, _) =>
        {
            int.TryParse(box.Text, out int v);
            if (v < 0 || v > LedDevice.Channels) v = 0;
            var w = Wire(id);
            if (index == 0) w.R = v; else if (index == 1) w.G = v; else w.B = v;
            UpdateWireInfo();
        };
    }

    async Task FlashAsync(string id)
    {
        foreach (var color in new[] { "#FF0000", "#00FF00", "#0000FF", "#FFFFFF" })
        {
            _h.Device.Send(_h.Engine.Render(new Dictionary<string, string> { [id] = color }));
            await Task.Delay(700);
        }
        _h.ApplyIdle();
    }

    // ------------------------------------------------------------------ Colours tab

    UIElement BuildColors()
    {
        var p = new StackPanel { Margin = new Thickness(12) };

        // In-game colours
        var game = new StackPanel();
        foreach (var key in new[] { "B1", "B2", "B3", "B4", "B5", "B6" })
        {
            var cb = new ColorBox { Value = C.ActionPalette.GetValueOrDefault(key, "off") };
            cb.Changed += () => C.ActionPalette[key] = cb.Value;
            game.Children.Add(Ui.Row(Ui.Lbl($"Action button {key[1]} (both players)", 230), cb));
        }

        var start = new ColorBox { Value = C.StartColor };
        start.Changed += () => C.StartColor = start.Value;
        var coin = new ColorBox { Value = C.CoinColor };
        coin.Changed += () => C.CoinColor = coin.Value;
        var menu = new ColorBox { Value = C.GameMenuColor };
        menu.Changed += () => C.GameMenuColor = menu.Value;
        game.Children.Add(Ui.Row(Ui.Lbl("Start buttons (players in the game)", 230), start));
        game.Children.Add(Ui.Row(Ui.Lbl("Coin buttons (players in the game)", 230), coin));
        game.Children.Add(Ui.Row(Ui.Lbl("Menu buttons while a game runs", 230), menu));

        var rom = Ui.Tb("sf2", 120);
        game.Children.Add(Ui.Row(
            Ui.Lbl("Try it with ROM:"), rom,
            Ui.Btn("Preview game", (_, _) =>
            {
                var name = rom.Text.Trim();
                if (name.Length > 0) _h.Apply(_h.Engine.ForGame(name));
            })));
        p.Children.Add(Ui.Group("Arcade games: colours of the buttons a game uses (type #RRGGBB or off)", game));

        // Idle colours
        var idle = new WrapPanel { MaxWidth = 900 };
        foreach (var id in ButtonIds.All)
        {
            var cb = new ColorBox { Value = C.IdleColors.GetValueOrDefault(id, "off") };
            var buttonId = id;
            cb.Changed += () =>
            {
                if (string.IsNullOrWhiteSpace(cb.Value) || cb.Value.Equals("off", StringComparison.OrdinalIgnoreCase))
                    C.IdleColors.Remove(buttonId);
                else
                    C.IdleColors[buttonId] = cb.Value;
            };
            var cell = Ui.Row(Ui.Lbl(ButtonIds.Label(id), 130), cb);
            cell.Width = 440;
            idle.Children.Add(cell);
        }
        p.Children.Add(Ui.Group("Frontend menus: colours while browsing (empty or off = dark)", Ui.Col(
            idle,
            Ui.Btn("Show idle colours now", (_, _) => _h.ApplyIdle(), 180))));

        return p;
    }

    // ------------------------------------------------------------------ Games tab

    UIElement BuildGames()
    {
        var root = new DockPanel { Margin = new Thickness(12) };

        var list = new ListBox { Width = 200, MinHeight = 400, Margin = new Thickness(0, 0, 12, 0) };
        void Reload()
        {
            list.Items.Clear();
            foreach (var k in C.GameProfiles.Keys.OrderBy(k => k)) list.Items.Add(k);
        }
        Reload();
        DockPanel.SetDock(list, Dock.Left);
        root.Children.Add(list);

        var rom = Ui.Tb("", 140);
        var players = Ui.Tb("", 40);
        var buttons = Ui.Tb("", 40);
        var info = Ui.Lbl("");
        var colorBoxes = ButtonIds.All.ToDictionary(id => id, _ => new ColorBox());

        GameProfile Build()
        {
            var gp = new GameProfile();
            if (int.TryParse(players.Text, out int pl)) gp.Players = pl;
            if (int.TryParse(buttons.Text, out int bt)) gp.Buttons = bt;
            foreach (var (id, cb) in colorBoxes)
                if (!string.IsNullOrWhiteSpace(cb.Value))
                    gp.Colors[id] = cb.Value;
            return gp;
        }

        void Lookup()
        {
            var name = rom.Text.Trim();
            if (name.Length == 0) { info.Text = ""; return; }
            var (pl, bt, source) = _h.Engine.Describe(name, Build());
            info.Text = $"Will light {pl} player(s) x {bt} button(s) [{source}]";
        }

        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not string key || !C.GameProfiles.TryGetValue(key, out var gp)) return;
            rom.Text = key;
            players.Text = gp.Players?.ToString() ?? "";
            buttons.Text = gp.Buttons?.ToString() ?? "";
            foreach (var (id, cb) in colorBoxes) cb.Value = gp.Colors.GetValueOrDefault(id, "");
            Lookup();
        };

        var editor = new StackPanel();
        editor.Children.Add(Ui.Row(Ui.Lbl("ROM name (e.g. sf2, mslug, pacman):", 250), rom,
            Ui.Btn("Look up", (_, _) => Lookup())));
        editor.Children.Add(info);
        editor.Children.Add(Ui.Row(
            Ui.Lbl("Override players:"), players, Ui.Lbl("Override buttons:"), buttons,
            Ui.Lbl("(leave empty to use the MAME data)")));

        var colorGrid = new WrapPanel { MaxWidth = 700 };
        foreach (var (id, cb) in colorBoxes)
        {
            var cell = Ui.Row(Ui.Lbl(ButtonIds.Label(id), 130), cb);
            cell.Width = 340;
            colorGrid.Children.Add(cell);
        }
        editor.Children.Add(Ui.Group("Colour overrides (empty = default, off = dark)", colorGrid));

        editor.Children.Add(Ui.Row(
            Ui.Btn("Preview on panel", (_, _) =>
            {
                var name = rom.Text.Trim();
                if (name.Length > 0) _h.Apply(_h.Engine.ForGame(name, Build()));
            }),
            Ui.Btn("Save game profile", (_, _) =>
            {
                var name = rom.Text.Trim().ToLowerInvariant();
                if (name.Length == 0) return;
                C.GameProfiles[name] = Build();
                _h.SaveConfig();
                Reload();
                list.SelectedItem = name;
            }),
            Ui.Btn("Delete", (_, _) =>
            {
                var name = rom.Text.Trim().ToLowerInvariant();
                if (C.GameProfiles.Remove(name))
                {
                    _h.SaveConfig();
                    Reload();
                }
            })));

        root.Children.Add(editor);
        return root;
    }
}
