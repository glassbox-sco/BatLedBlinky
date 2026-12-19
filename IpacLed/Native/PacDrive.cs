using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace IpacLed.Native;

/// <summary>
/// P/Invoke wrapper for Ultimarc's PacDrive SDK DLL (PacDrive64.dll).
/// The DLL is NOT included in this repo: copy it from the Ultimarc SDK next to IpacLed.exe
/// (or set its path in the app).
/// Function names come from the public PacDriveSDK documentation.
/// Return values are declared as byte so both a 1-byte C++ bool and a 4-byte BOOL read correctly.
/// </summary>
internal static class PacDrive
{
    public const string Dll = "PacDrive64.dll";

    /// <summary>Optional full path to the DLL, set before the first call.</summary>
    public static string CustomPath = "";

    static PacDrive()
    {
        NativeLibrary.SetDllImportResolver(typeof(PacDrive).Assembly, Resolve);
    }

    static IntPtr Resolve(string name, Assembly asm, DllImportSearchPath? path)
    {
        if (!name.Equals(Dll, StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(CustomPath)) candidates.Add(CustomPath);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, Dll));

        foreach (var c in candidates)
        {
            if (File.Exists(c) && NativeLibrary.TryLoad(c, out var handle)) return handle;
        }
        return IntPtr.Zero; // fall back to the normal search path
    }

    // Calling convention matches Ultimarc's own C# example (StdCall; identical to Cdecl on 64-bit).

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate void DeviceCallback(int id);

    /// <summary>
    /// Must be called BEFORE PacInitialize, as in Ultimarc's own examples: the DLL calls these from its own
    /// hotplug thread. The delegates must be kept alive by the caller for the life of the process.
    /// </summary>
    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern void PacSetCallbacks(DeviceCallback attached, DeviceCallback removed);

    /// <summary>Returns the number of Ultimarc devices found (0 if none). Call once per process.</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern int PacInitialize();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern void PacShutdown();

    /// <summary>6 = I-PAC Ultimate I/O.</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern int PacGetDeviceType(int id);

    /// <summary>96 bytes for the Ultimate I/O, 0 = off, 255 = full. Wait ~20 ms between calls.</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern byte Pac64SetLEDIntensities(int id, byte[] data);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern byte Pac64SetLEDIntensity(int id, int port, byte intensity);
}
