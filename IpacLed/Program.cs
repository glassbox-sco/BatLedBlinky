using System;
using System.Linq;
using System.Threading;
using System.Windows;
using IpacLed.Core;

namespace IpacLed;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Called by RetroBat scripts: "IpacLed.exe --event game-start <args...>"
        if (args.Length >= 2 && args[0] == "--event")
            return HookClient.Run(args.Skip(1).ToArray());

        using var mutex = new Mutex(true, "IpacLedBridge.SingleInstance", out bool isFirst);
        if (!isFirst) return 0;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new AppHost(args.Contains("--minimized"));
        host.Start();
        app.Run();
        return 0;
    }
}
