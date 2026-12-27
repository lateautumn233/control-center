using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WarsawControl.Core;

/// <summary>One reading. Null means the driver did not report the value, it is never replaced by zero.</summary>
public sealed record BatterySample(DateTime Time, bool Online, bool Charging, bool Discharging,
    int? CapacityMwh, int? VoltageMv, int? RateMw, double? TempC)
{
    /// <summary>Pack current derived from power and voltage, not measured.</summary>
    public int? CurrentMa => RateMw is int r && VoltageMv is > 0 and int v ? (int)Math.Round(r * 1000.0 / v) : null;
}

public sealed record BatteryInfo(string Name, string Maker, string Chemistry, int? DesignMwh, int? FullMwh, int? Cycles)
{
    public double? HealthPercent => DesignMwh is > 0 and int d && FullMwh is int f ? 100.0 * f / d : null;
}

/// <summary>Decoding of the batclass.h structures, separate from the device so that it can be tested.</summary>
public static class BatteryCodec
{
    const uint Unknown = 0xFFFFFFFF, UnknownRate = 0x80000000;
    const uint PowerOnline = 1, IsDischarging = 2, IsCharging = 4;
    public const uint SystemBattery = 0x80000000, CapacityRelative = 0x40000000;

    public static BatterySample Status(DateTime time, ReadOnlySpan<byte> b, uint? deciKelvin)
    {
        uint state = U32(b, 0), cap = U32(b, 4), mv = U32(b, 8), rate = U32(b, 12);
        bool discharging = (state & IsDischarging) != 0;
        int? mw = rate == UnknownRate ? null : (int)rate;
        // some miniports report a discharge rate without the sign
        if (discharging && mw > 0) mw = -mw;
        return new(time, (state & PowerOnline) != 0, (state & IsCharging) != 0, discharging,
            Known(cap), Known(mv), mw, Celsius(deciKelvin));
    }

    public static BatteryInfo Info(ReadOnlySpan<byte> b, string name, string maker)
    {
        bool relative = (U32(b, 0) & CapacityRelative) != 0;        // capacities are not in mWh then
        uint cycles = U32(b, 32);
        return new(name, maker, Encoding.ASCII.GetString(b.Slice(8, 4)).TrimEnd('\0', ' '),
            relative ? null : Known(U32(b, 12)), relative ? null : Known(U32(b, 16)), cycles == 0 ? null : Known(cycles));
    }

    /// <summary>0.1 K to degrees Celsius, readings no phone pack can have are dropped.</summary>
    public static double? Celsius(uint? deciKelvin)
    {
        if (deciKelvin is not uint k) return null;
        double c = k / 10.0 - 273.15;
        return c is > -40 and < 120 ? c : null;
    }

    static int? Known(uint v) => v == Unknown || v > int.MaxValue ? null : (int)v;
    static uint U32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b[at..]);
}

/// <summary>The first system battery, through the public battery class interface (ACPI\CLFN0007 on Warsaw).</summary>
public sealed class BatteryDevice : IDisposable
{
    const uint QueryTag = 0x294040, QueryInformation = 0x294044, QueryStatus = 0x29404C;
    enum Level { Information = 0, Temperature = 2, DeviceName = 4, ManufactureName = 6 }

    SafeFileHandle? handle;
    uint tag;

    public BatteryInfo? Info { get; private set; }

    /// <summary>Null when there is no battery. Opens again after the driver was restarted.</summary>
    public BatterySample? Read()
    {
        Span<byte> wait = stackalloc byte[20], status = stackalloc byte[16], t = stackalloc byte[4];
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (handle == null && !Open()) return null;
            wait.Clear();                                           // timeout 0: answer now
            BinaryPrimitives.WriteUInt32LittleEndian(wait, tag);
            if (Ioctl(handle!, QueryStatus, wait, status) == status.Length)
            {
                uint? temp = Query(handle!, tag, Level.Temperature, t) == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(t) : null;
                return BatteryCodec.Status(DateTime.Now, status, temp);
            }
            Close();                                                // stale tag or removed device
        }
        return null;
    }

    /// <summary>The full charge capacity and cycle count change slowly, read them now and then.</summary>
    public void RefreshInfo()
    {
        if (handle != null) Info = ReadInfo(handle, tag) ?? Info;
    }

    bool Open()
    {
        Span<byte> none = stackalloc byte[4], t = stackalloc byte[4], info = stackalloc byte[36];
        none.Clear();
        foreach (string path in Native.InterfacePaths(new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a")))
        {
            var h = Native.CreateFileW(path, 0x80000000, 3, 0, 3, 0, 0);
            if (h.IsInvalid) { h.Dispose(); h = Native.CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0); }
            if (!h.IsInvalid && Ioctl(h, QueryTag, none, t) == 4 && BinaryPrimitives.ReadUInt32LittleEndian(t) is not 0 and uint found
                && Query(h, found, Level.Information, info) == info.Length
                && (BinaryPrimitives.ReadUInt32LittleEndian(info) & BatteryCodec.SystemBattery) != 0)
            {
                (handle, tag) = (h, found);
                Info = ReadInfo(h, found);
                return true;
            }
            h.Dispose();
        }
        return false;
    }

    static BatteryInfo? ReadInfo(SafeFileHandle h, uint tag)
    {
        Span<byte> b = stackalloc byte[36];
        return Query(h, tag, Level.Information, b) == b.Length
            ? BatteryCodec.Info(b, Text(h, tag, Level.DeviceName), Text(h, tag, Level.ManufactureName)) : null;
    }

    static string Text(SafeFileHandle h, uint tag, Level level)
    {
        Span<byte> b = stackalloc byte[256];
        int n = Query(h, tag, level, b);
        return n > 0 ? Encoding.Unicode.GetString(b[..(n & ~1)]).TrimEnd('\0').Trim() : "";
    }

    static int Query(SafeFileHandle h, uint tag, Level level, Span<byte> output)
    {
        Span<byte> q = stackalloc byte[12];
        q.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(q, tag);
        BinaryPrimitives.WriteInt32LittleEndian(q[4..], (int)level);
        return Ioctl(h, QueryInformation, q, output);
    }

    static unsafe int Ioctl(SafeFileHandle h, uint code, ReadOnlySpan<byte> input, Span<byte> output)
    {
        fixed (byte* i = input) fixed (byte* o = output)
            return Native.DeviceIoControl(h, code, i, input.Length, o, output.Length, out int n, 0) ? n : -1;
    }

    void Close() { handle?.Dispose(); handle = null; }
    public void Dispose() => Close();
}
