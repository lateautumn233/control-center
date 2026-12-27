using Microsoft.UI.Dispatching;
using WarsawControl.Core;

namespace WarsawControl;

/// <summary>Samples the battery on a worker thread and raises Updated on the UI thread.</summary>
public sealed class Monitor(DispatcherQueue ui, Settings settings, bool demo)
{
    static readonly TimeSpan Shown = TimeSpan.FromSeconds(1), HiddenLogging = TimeSpan.FromSeconds(5), Hidden = TimeSpan.FromSeconds(30);

    readonly BatteryDevice device = new();
    readonly SemaphoreSlim wake = new(0, 1);
    volatile bool visible = true;

    public History History { get; } = new();
    public BatteryInfo? Info { get; private set; }
    public BatterySample? Latest { get; private set; }
    public string? LogError { get; private set; }
    public event Action? Updated;

    /// <summary>Slower while no window is shown, to leave the CPU asleep.</summary>
    public bool Visible
    {
        set { visible = value; if (value && wake.CurrentCount == 0) wake.Release(); }
    }

    public void Start() => _ = Task.Run(Loop);

    async Task Loop()
    {
        for (int n = 0; ; n++)
        {
            if (n % 60 == 0 && !demo) device.RefreshInfo();
            var s = demo ? DemoData.At(DateTime.Now) : device.Read();
            var info = demo ? DemoData.Info : device.Info;
            string? error = null;
            if (s != null && settings.LogCsv && !demo)
            {
                try { CsvLog.Append(s); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = e.Message; }
            }
            ui.TryEnqueue(() => Publish(s, info, error));
            await wake.WaitAsync(visible ? Shown : settings.LogCsv ? HiddenLogging : Hidden);
        }
    }

    void Publish(BatterySample? s, BatteryInfo? info, string? error)
    {
        (Latest, Info, LogError) = (s, info, error);
        if (s != null) History.Add(s);
        Updated?.Invoke();
    }

    /// <summary>Half an hour of made-up history for --demo and --shot.</summary>
    public void FillDemo()
    {
        DateTime now = DateTime.Now;
        for (int s = 1800; s >= 0; s--) History.Add(DemoData.At(now.AddSeconds(-s), 1800 - s));
        (Latest, Info) = (History.Samples[^1], DemoData.Info);
        Updated?.Invoke();
    }
}

/// <summary>Invented readings shaped like a 5 V to 9 V charging session. Always labelled as such in the window.</summary>
static class DemoData
{
    public static readonly BatteryInfo Info = new("示範電池", "", "LION", 33000, 31100, 12);
    static readonly DateTime start = DateTime.Now;

    public static BatterySample At(DateTime t) => At(t, 1800 + (t - start).TotalSeconds);

    public static BatterySample At(DateTime t, double x)
    {
        bool online = x > 420;
        double w = x switch { < 420 => -3.6, < 780 => -1.8 + (x - 420) / 60, < 800 => 4.2, _ => 9.5 } + 0.5 * Math.Sin(x / 11) + 0.35 * Math.Sin(x / 3.7);
        double mwh = 12400 + (x < 420 ? -x : -420 + (x - 420) * 2.2);
        return new(t, online, online && w > 0, w < 0, (int)mwh, (int)(3720 + x / 10 + w * 12), (int)(w * 1000), 33.4 + 3 * Math.Sin(x / 700));
    }
}
