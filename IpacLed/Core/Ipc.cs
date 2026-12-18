using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace IpacLed.Core;

/// <summary>
/// RetroBat event scripts run "IpacLed.exe --event game-start ...". That short-lived process
/// forwards its arguments to the running tray app through a local named pipe.
/// </summary>
public static class Ipc
{
    public const string PipeName = "IpacLedBridge.v1";

    public static async Task ServeAsync(Func<string[], Task> handler, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var json = await reader.ReadToEndAsync(ct);
                var args = JsonSerializer.Deserialize<string[]>(json);
                if (args is { Length: > 0 }) await handler(args);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                await Task.Delay(200, CancellationToken.None); // keep serving after a bad message
            }
        }
    }

    public static bool TrySend(string[] args, int timeoutMs)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(timeoutMs);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(args));
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public static class HookClient
{
    /// <summary>args[0] is the event name, the rest are whatever EmulationStation passed.</summary>
    public static int Run(string[] args)
    {
        try
        {
            if (Ipc.TrySend(args, 300)) return 0;

            // The tray app is not running yet: start it, then retry for a few seconds.
            var exe = Environment.ProcessPath;
            if (exe == null) return 1;
            Process.Start(new ProcessStartInfo(exe, "--minimized") { UseShellExecute = false });
            for (int i = 0; i < 40; i++)
            {
                Thread.Sleep(150);
                if (Ipc.TrySend(args, 300)) return 0;
            }
        }
        catch { /* never break the game launch because of an LED problem */ }
        return 1;
    }
}
