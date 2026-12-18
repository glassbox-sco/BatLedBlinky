using System;
using System.Threading;
using IpacLed.Native;

namespace IpacLed.Core;

/// <summary>Talks to the I-PAC Ultimate I/O through Ultimarc's PacDrive DLL.</summary>
public sealed class LedDevice : IDisposable
{
    public const int Channels = 96;

    readonly object _lock = new();
    bool _ok;
    bool _initialized;
    int _id;
    string _dllPath = "";
    DateTime _lastSend = DateTime.MinValue;
    DateTime _lastTry = DateTime.MinValue;

    public string Status { get; private set; } = "Not connected";
    public bool Connected => _ok;
    public byte[] LastFrame { get; private set; } = new byte[Channels];

    public bool Connect(string dllPath = "")
    {
        lock (_lock)
        {
            _lastTry = DateTime.UtcNow;
            _dllPath = dllPath;
            try
            {
                PacDrive.CustomPath = dllPath;
                if (_initialized)
                {
                    PacDrive.PacShutdown();
                    _initialized = false;
                }

                int count = PacDrive.PacInitialize();
                _initialized = true;

                if (count <= 0)
                {
                    _ok = false;
                    Status = "PacDrive DLL loaded, but no Ultimarc device was found. Check the USB cable.";
                    return false;
                }

                for (int i = 0; i < count; i++)
                {
                    if (PacDrive.PacGetDeviceType(i) == 6) // 6 = I-PAC Ultimate I/O
                    {
                        _id = i;
                        _ok = true;
                        Status = $"Connected: I-PAC Ultimate I/O (device {i})";
                        return true;
                    }
                }

                _ok = false;
                Status = $"{count} Ultimarc device(s) found, but none is an I-PAC Ultimate I/O.";
                return false;
            }
            catch (DllNotFoundException)
            {
                Status = "PacDrive64.dll not found. Copy it from the Ultimarc SDK next to IpacLed.exe, or set its path.";
            }
            catch (BadImageFormatException)
            {
                Status = "PacDrive DLL is the wrong bitness. This app is 64-bit and needs PacDrive64.dll.";
            }
            catch (EntryPointNotFoundException e)
            {
                Status = "The DLL does not export an expected function: " + e.Message;
            }
            catch (Exception e)
            {
                Status = "Device error: " + e.Message;
            }

            _ok = false;
            return false;
        }
    }

    /// <summary>Sends a 96-byte intensity frame. Returns false if the device is not connected.</summary>
    public bool Send(byte[] frame)
    {
        lock (_lock)
        {
            LastFrame = (byte[])frame.Clone();

            if (!_ok && (DateTime.UtcNow - _lastTry).TotalSeconds > 5)
                Connect(_dllPath);
            if (!_ok) return false;

            // The SDK asks for ~20 ms between commands.
            double wait = 20 - (DateTime.UtcNow - _lastSend).TotalMilliseconds;
            if (wait > 0) Thread.Sleep((int)wait + 1);

            try
            {
                bool sent = PacDrive.Pac64SetLEDIntensities(_id, frame) != 0;
                _lastSend = DateTime.UtcNow;
                return sent;
            }
            catch (Exception e)
            {
                Status = "Send failed: " + e.Message;
                _ok = false;
                return false;
            }
        }
    }

    public bool AllOff() => Send(new byte[Channels]);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_initialized)
            {
                try { PacDrive.PacShutdown(); } catch { /* ignore */ }
                _initialized = false;
            }
            _ok = false;
        }
    }
}
