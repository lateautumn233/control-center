using System.Management;
using System.Runtime.InteropServices;

namespace WarsawControl.Core;

/// <summary>Refresh rate of the primary display, at the current resolution.</summary>
public static class RefreshRate
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int X, Y;
        public uint Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel, Width, Height, Flags, Frequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    const int Current = -1;
    const uint FieldFrequency = 0x400000, UpdateRegistry = 1, Test = 2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool EnumDisplaySettingsW(string? device, int mode, ref DevMode dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int ChangeDisplaySettingsExW(string? device, ref DevMode dm, nint hwnd, uint flags, nint param);

    static DevMode New() => new() { Size = (ushort)Marshal.SizeOf<DevMode>() };

    public static (int Width, int Height, int Hz, int[] Available)? Read()
    {
        var now = New();
        if (!EnumDisplaySettingsW(null, Current, ref now)) return null;
        var rates = new SortedSet<int> { (int)now.Frequency };
        var dm = New();
        for (int i = 0; EnumDisplaySettingsW(null, i, ref dm); i++)
            if (dm.Width == now.Width && dm.Height == now.Height && dm.BitsPerPel == now.BitsPerPel && dm.Frequency > 1)
                rates.Add((int)dm.Frequency);
        return ((int)now.Width, (int)now.Height, (int)now.Frequency, [.. rates]);
    }

    /// <summary>Not saved to the registry unless <paramref name="save"/>, so a bad mode is gone after a restart.</summary>
    public static bool Set(int hz, bool save)
    {
        var dm = New();
        if (!EnumDisplaySettingsW(null, Current, ref dm)) return false;
        dm.Frequency = (uint)hz;
        dm.Fields = FieldFrequency;
        return ChangeDisplaySettingsExW(null, ref dm, 0, Test, 0) == 0
            && ChangeDisplaySettingsExW(null, ref dm, 0, save ? UpdateRegistry : 0, 0) == 0;
    }
}

/// <summary>Built-in panel brightness through WMI. Slow calls, keep them off the UI thread.</summary>
public static class Brightness
{
    static ManagementObject? First(string cls)
    {
        using var s = new ManagementObjectSearcher(@"root\wmi", $"SELECT * FROM {cls} WHERE Active = TRUE");
        return s.Get().Cast<ManagementObject>().FirstOrDefault();
    }

    public static int? Read()
    {
        try { using var o = First("WmiMonitorBrightness"); return o == null ? null : Convert.ToInt32(o["CurrentBrightness"]); }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return null; }
    }

    public static bool Set(int percent)
    {
        try
        {
            using var o = First("WmiMonitorBrightnessMethods");
            if (o == null) return false;
            o.InvokeMethod("WmiSetBrightness", [0u, (byte)Math.Clamp(percent, 0, 100)]);
            return true;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>The Windows power mode (the slider in Settings), an overlay on the active power plan.</summary>
public static class PowerMode
{
    public static readonly (string Name, Guid Id)[] Modes =
    [
        ("省電", new("961cc777-2547-4f9d-8174-7d86181b8a7a")),
        ("平衡", Guid.Empty),
        ("效能", new("ded574b5-45a0-4f42-8737-46345c09c238")),
    ];

    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid id);

    /// <summary>Index in Modes, -1 for a mode not listed there, null when Windows does not offer power modes.</summary>
    public static int? Read()
    {
        try { return PowerGetEffectiveOverlayScheme(out Guid id) == 0 ? Array.FindIndex(Modes, m => m.Id == id) : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    public static bool Set(int index)
    {
        try { return PowerSetActiveOverlayScheme(Modes[index].Id) == 0; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
