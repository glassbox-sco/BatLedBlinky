using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using IpacLed.Core;

namespace IpacLed;

public static class Program
{
    static void Breadcrumb(string text)
    {
        try
        {
            Directory.CreateDirectory(AppConfig.Dir);
            File.AppendAllText(
                Path.Combine(AppConfig.Dir, "startup.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
        }
        catch { /* diagnostics must never stop the app */ }
    }

    static void Report(string where, Exception e)
    {
        var file = Path.Combine(AppConfig.Dir, "crash.log");
        try
        {
            Directory.CreateDirectory(AppConfig.Dir);
            File.AppendAllText(file, $"{DateTime.Now:u}  {where}{Environment.NewLine}{e}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
        try
        {
            MessageBox.Show(
                $"IPAC LED Bridge hit an error ({where}):\n\n{e.Message}\n\nDetails were saved to:\n{file}",
                "IPAC LED Bridge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch { }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        // Called by RetroBat scripts: "IpacLed.exe --event game-start <args...>"
        if (args.Length >= 2 && args[0] == "--event")
            return HookClient.Run(args.Skip(1).ToArray());

        Breadcrumb($"Starting (args: {string.Join(" ", args)})");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Report("unhandled error", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

        try
        {
            using var mutex = new Mutex(true, "IpacLedBridge.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                Breadcrumb("Already running; asking the running copy to show its window");
                if (!Ipc.TrySend(new[] { "show" }, 1000))
                {
                    MessageBox.Show(
                        "IPAC LED Bridge is already running but is not answering.\n\n" +
                        "Open Task Manager, end IpacLed.exe, then start it again.",
                        "IPAC LED Bridge");
                }
                return 0;
            }

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (_, e) =>
            {
                Report("window error", e.Exception);
                e.Handled = true;
            };

            var host = new AppHost(args.Contains("--minimized"));
            host.Start();
            Breadcrumb("Started OK");
            app.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Report("startup", ex);
            return 1;
        }
    }
}
