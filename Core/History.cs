using System.Globalization;

namespace WarsawControl.Core;

/// <summary>Recent samples in memory, oldest first. UI thread only.</summary>
public sealed class History
{
    public static readonly TimeSpan Keep = TimeSpan.FromHours(2);
    /// <summary>A longer pause (standby, sampling stopped) breaks the curve instead of being bridged by a line.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(15);

    readonly List<BatterySample> samples = [];
    public IReadOnlyList<BatterySample> Samples => samples;

    public void Add(BatterySample s)
    {
        if (samples.Count > 0 && s.Time < samples[^1].Time) samples.Clear();    // the clock was set back
        samples.Add(s);
        int old = 0;
        while (samples[old].Time < s.Time - Keep) old++;
        if (old > 60) samples.RemoveRange(0, old);
    }

    public IEnumerable<BatterySample> Last(TimeSpan span)
    {
        if (samples.Count == 0) return [];
        DateTime from = samples[^1].Time - span;
        int i = samples.Count;
        while (i > 0 && samples[i - 1].Time >= from) i--;
        return samples.Skip(i);
    }

    /// <summary>Time to full or to empty from the mean power of the last minute, null while that is not meaningful.</summary>
    public TimeSpan? Remaining(int? fullMwh)
    {
        if (samples.Count == 0 || samples[^1] is not { CapacityMwh: int cap } now) return null;
        var recent = Last(TimeSpan.FromMinutes(1)).Where(s => s.Charging == now.Charging && s.Online == now.Online && s.RateMw != null).ToList();
        if (recent.Count == 0 || now.Time - recent[0].Time < TimeSpan.FromSeconds(10)) return null;
        double mw = recent.Average(s => s.RateMw!.Value);
        if (Math.Abs(mw) < 100) return null;
        double hours = mw > 0 ? (fullMwh is int full ? (full - cap) / mw : -1) : cap / -mw;
        return hours is > 0 and < 48 ? TimeSpan.FromHours(hours) : null;
    }
}

/// <summary>One CSV file per day.</summary>
public static class CsvLog
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WarsawControl", "logs");
    public const string Header = "time,online,charging,capacity_mWh,voltage_mV,rate_mW,temp_C";

    public static string Line(BatterySample s) => string.Create(CultureInfo.InvariantCulture,
        $"{s.Time:yyyy-MM-dd HH:mm:ss.fff},{(s.Online ? 1 : 0)},{(s.Charging ? 1 : 0)},{s.CapacityMwh},{s.VoltageMv},{s.RateMw},{s.TempC:0.0}");

    public static void Append(BatterySample s)
    {
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, $"battery-{s.Time:yyyyMMdd}.csv");
        File.AppendAllText(file, (File.Exists(file) ? "" : Header + "\r\n") + Line(s) + "\r\n");
    }
}

/// <summary>Round axis limits that always include zero, and at least 1 W so that idle noise does not fill the plot.</summary>
public static class Axis
{
    public static (double Min, double Max, double Step) Power(double min, double max)
    {
        min = Math.Min(min, 0); max = Math.Max(max, 0);
        if (max - min < 1) { if (-min > max) min = -1; else max = 1; }
        double raw = (max - min) / 5, mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double step = new[] { 1.0, 2, 2.5, 5, 10 }.First(m => m * mag >= raw - 1e-9) * mag;
        return (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step);
    }
}
