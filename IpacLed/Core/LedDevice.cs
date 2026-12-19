using System;
using System.Threading;
using IpacLed.Native;

namespace IpacLed.Core;

/// <summary>
/// Talks to the I-PAC Ultimate I/O through Ultimarc's PacDrive DLL.
/// Follows Ultimarc's own examples: callbacks are registered first, the DLL is initialised exactly once
/// per process, and it is only shut down when the app exits. Re-initialising in-process is what crashed
/// the first version.
/// </summary>
public sealed class LedDevice : IDisposable
{
    public const int Channels = 96;
    const int UltimateIoType = 6;

    // The DLL calls these from its own thread, so they must stay referenced and do almost nothing.
    static readonly PacDrive.DeviceCallback AttachedCb = _ => Interlocked.Increment(ref _attachedEvents);
    static readonly PacDrive.DeviceCallback RemovedCb = _ => Interlocked.Increment(ref _removedEvents);
    static int _attachedEvents;
    static int _removedEvents;

    readonly object _lock = new();
    bool _initialized;
    bool _loggedFirstSend;
    bool _ok;
    int _id;
    int _count;
    int _seenAttached;
    int _seenRemoved;
    DateTime _lastSend = DateTime.MinValue;
    DateTime _lastScan = DateTime.MinValue;

    public string Status { get; private set; } = "Not connected";
    public bool Connected => _ok;
    public byte[] LastFrame { get; private set; } = new byte[Channels];

    /// <summary>
    /// Loads and initialises the DLL the first time, then just looks for the Ultimate I/O.
    /// Safe to call as often as you like (it never re-initialises the DLL).
    /// </summary>
    public bool Connect(string dllPath = "")
    {
        lock (_lock)
        {
            try
            {
                if (!_initialized)
                {
                    PacDrive.CustomPath = dllPath;
                    Diag.Log("native: PacSetCallbacks");
                    PacDrive.PacSetCallbacks(AttachedCb, RemovedCb);
                    Diag.Log("native: PacInitialize");
                    _count = PacDrive.PacInitialize();
                    Diag.Log($"native: PacInitialize returned {_count}");
                    _initialized = true;
                    _seenAttached = Volatile.Read(ref _attachedEvents);
                    _seenRemoved = Volatile.Read(ref _removedEvents);
                }
                return Scan();
            }
            catch (DllNotFoundException)
            {
                Status = "PacDrive64.dll not found. Put it in the same folder as IpacLed.exe (or enter its path), then restart the app.";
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

    /// <summary>Works out the device count from the hotplug callbacks and finds the Ultimate I/O.</summary>
    bool Scan()
    {
        _lastScan = DateTime.UtcNow;

        // Same bookkeeping as Ultimarc's example: attach = +1, remove = -1.
        int attached = Volatile.Read(ref _attachedEvents);
        int removed = Volatile.Read(ref _removedEvents);
        _count = Math.Max(0, _count + (attached - _seenAttached) - (removed - _seenRemoved));
        _seenAttached = attached;
        _seenRemoved = removed;

        if (_count <= 0)
        {
            _ok = false;
            Status = "PacDrive DLL loaded, but no Ultimarc device was found. Check the USB cable, close other Ultimarc/LEDBlinky software, then press Connect again.";
            return false;
        }

        for (int i = 0; i < _count; i++)
        {
            Diag.Log($"native: PacGetDeviceType({i})");
            int type = PacDrive.PacGetDeviceType(i);
            Diag.Log($"native: device {i} has type {type}");
            if (type == UltimateIoType)
            {
                _id = i;
                _ok = true;
                Status = $"Connected: I-PAC Ultimate I/O (device {i})";
                return true;
            }
        }

        _ok = false;
        Status = $"{_count} Ultimarc device(s) found, but none is an I-PAC Ultimate I/O.";
        return false;
    }

    /// <summary>Sends a 96-byte intensity frame. Returns false if the device is not connected.</summary>
    public bool Send(byte[] frame)
    {
        lock (_lock)
        {
            LastFrame = (byte[])frame.Clone();

            if (!_initialized) return false;

            // Notice unplug/replug without ever re-initialising the DLL.
            if (!_ok && (DateTime.UtcNow - _lastScan).TotalSeconds > 5)
            {
                try { Scan(); } catch { /* try again later */ }
            }
            if (!_ok) return false;

            // The SDK asks for ~20 ms between commands.
            double wait = 20 - (DateTime.UtcNow - _lastSend).TotalMilliseconds;
            if (wait > 0) Thread.Sleep((int)wait + 1);

            try
            {
                if (!_loggedFirstSend)
                {
                    _loggedFirstSend = true;
                    Diag.Log("native: first Pac64SetLEDIntensities");
                }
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
