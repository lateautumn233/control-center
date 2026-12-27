using System.Buffers.Binary;

namespace WarsawControl.Core;

/// <summary>Mirrors FAN_STATUS of drivers/fan (src/fan.h). Manual, Target and Duty are percent, 0 when stopped.</summary>
public sealed record FanStatus(bool Auto, int Manual, int Target, int Duty, int Rpm,
    double? TempC, bool DisplayOff, bool Latched, int Fault, uint LastStatus)
{
    public string? Problem => Fault switch
    {
        0 => null,
        1 => "無法存取電源晶片",
        2 => "風扇供電沒有開啟",
        3 => "風扇電源開關沒有接通",
        4 => "風扇運轉中斷，可能是過流保護",
        _ => $"驅動回報錯誤 {Fault}",
    };
}

public readonly record struct FanPoint(int Temp, int Duty);

/// <summary>Mirrors FAN_CURVE, in whole degrees: off below the first point, straight lines between points,
/// flat after the last. Cooling follows the same curve Hysteresis lower.</summary>
public sealed record FanCurve(FanPoint[] Points, int Hysteresis)
{
    public const int Count = 4, Size = (2 * Count + 1) * 4;
    public const int Lowest = 35, Highest = 100, Gap = 2, MinHysteresis = 2, MaxHysteresis = 20;
    public static FanCurve Default => new([new(60, 51), new(70, 65), new(78, 73), new(86, 98)], 8);

    /// <summary>Moves one point and pushes its neighbours along, so the order always holds.</summary>
    public FanCurve Move(int point, int temp, int duty)
    {
        var p = (FanPoint[])Points.Clone();
        p[point] = new(Math.Clamp(temp, Lowest + Gap * point, Highest - Gap * (Count - 1 - point)), Math.Clamp(duty, Fan.MinDuty, Fan.MaxDuty));
        for (int i = point + 1; i < Count; i++) p[i] = new(Math.Max(p[i].Temp, p[i - 1].Temp + Gap), Math.Max(p[i].Duty, p[i - 1].Duty));
        for (int i = point - 1; i >= 0; i--) p[i] = new(Math.Min(p[i].Temp, p[i + 1].Temp - Gap), Math.Min(p[i].Duty, p[i + 1].Duty));
        return this with { Points = p };
    }

    public byte[] Bytes()
    {
        var b = new byte[Size];
        void Put(int word, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(word * 4), v);
        for (int i = 0; i < Count; i++) { Put(i, Points[i].Temp * 10); Put(Count + i, Points[i].Duty); }
        Put(2 * Count, Hysteresis * 10);
        return b;
    }

    public static FanCurve? Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length != Size) return null;
        var v = new int[2 * Count + 1];
        for (int i = 0; i < v.Length; i++) v[i] = BinaryPrimitives.ReadInt32LittleEndian(b[(i * 4)..]);
        static int Degrees(int tenths) => (int)Math.Round(tenths / 10.0);
        return new([.. Enumerable.Range(0, Count).Select(i => new FanPoint(Degrees(v[i]), v[Count + i]))], Degrees(v[2 * Count]));
    }
}

public static class Fan
{
    public const int MinDuty = 51, MaxDuty = 98;

    /// <summary>The vendor's table. The board has no tachometer, so the speeds are nominal.</summary>
    public static readonly (string Name, int Duty, int Rpm)[] Presets = [("安靜", 51, 12000), ("均衡", 65, 14000), ("強冷", 73, 16000), ("全速", 98, 19800)];

    /// <summary>Nominal speed between the presets, as fan_rpm() in the driver.</summary>
    public static int Rpm(int duty)
    {
        if (duty < MinDuty) return 0;
        int i = 1;
        while (i < Presets.Length - 1 && duty > Presets[i].Duty) i++;
        var (a, b) = (Presets[i - 1], Presets[i]);
        return a.Rpm + (b.Rpm - a.Rpm) * (duty - a.Duty) / (b.Duty - a.Duty);
    }

    const uint GetStatus = 0x226000, SetMode = 0x22A004, GetCurve = 0x226008, SetCurve = 0x22A00C;
    const int StatusSize = 56, NoTemperature = -32768;
    static readonly Guid Interface = new("6f0b7c52-3d0e-4e0b-9c61-8a5f2d7e41b3");

    /// <summary>Null when the driver is missing or speaks another version.</summary>
    public static FanStatus? Read() => Parse(Query(GetStatus, StatusSize));

    /// <summary>Null when the driver is missing.</summary>
    public static FanCurve? ReadCurve() => FanCurve.Parse(Query(GetCurve, FanCurve.Size));

    public static bool Set(bool auto, int duty)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(b, auto ? 0 : 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), duty);
        return Send(SetMode, b);
    }

    public static bool Set(FanCurve curve) => Send(SetCurve, curve.Bytes());

    static unsafe byte[] Query(uint code, int size)
    {
        var b = new byte[size];
        foreach (string path in Native.InterfacePaths(Interface))
        {
            using var h = Native.CreateFileW(path, 0x80000000, 3, 0, 3, 0, 0);
            if (h.IsInvalid) continue;
            fixed (byte* o = b)
                if (Native.DeviceIoControl(h, code, null, 0, o, size, out int n, 0)) return b[..n];
        }
        return [];
    }

    static unsafe bool Send(uint code, byte[] b)
    {
        foreach (string path in Native.InterfacePaths(Interface))
        {
            using var h = Native.CreateFileW(path, 0x40000000, 3, 0, 3, 0, 0);
            if (h.IsInvalid) continue;
            fixed (byte* i = b)
                if (Native.DeviceIoControl(h, code, i, b.Length, null, 0, out _, 0)) return true;
        }
        return false;
    }

    public static FanStatus? Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length < StatusSize) return null;
        int At(ReadOnlySpan<byte> s, int word) => BinaryPrimitives.ReadInt32LittleEndian(s[(word * 4)..]);
        if (At(b, 0) != 2) return null;
        int flags = At(b, 9), t = At(b, 8);   // the smoothed reading the driver acts on
        return new(At(b, 2) == 0, At(b, 3), At(b, 4), At(b, 5), At(b, 6),
            (flags & 4) != 0 && t != NoTemperature ? t / 10.0 : null, (flags & 2) != 0, (flags & 8) != 0, At(b, 10), (uint)At(b, 11));
    }
}
