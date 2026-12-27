using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WarsawControl.Core;

namespace WarsawControl.Pages;

public sealed partial class ChargePage : UserControl
{
    static readonly string[] Labels = ["電壓", "電流（換算）", "電池溫度", "剩餘電量", "滿充容量", "設計容量", "健康度", "循環次數"];
    readonly TextBlock[] values;
    readonly Monitor monitor = App.Current.Monitor;
    readonly Settings settings = App.Current.Settings;

    public ChargePage()
    {
        InitializeComponent();
        values = Labels.Select(_ => new TextBlock { Style = (Style)Application.Current.Resources["BodyLargeTextBlockStyle"] }).ToArray();
        Facts.ItemsSource = Labels.Select((label, i) =>
        {
            var p = new StackPanel { Spacing = 2 };
            p.Children.Add(new TextBlock { Text = label, Style = (Style)Application.Current.Resources["Quiet"] });
            p.Children.Add(values[i]);
            return p;
        }).ToList();
        Range.SelectedItem = Range.Items.FirstOrDefault(i => (string)i.Tag == settings.RangeMinutes.ToString()) ?? Range.Items[0];
        Chart.Hover += s => ShowReadout(s);
        Loaded += (_, _) => { monitor.Updated += Refresh; Refresh(); };
        Unloaded += (_, _) => monitor.Updated -= Refresh;
    }

    void OnRange(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (sender.SelectedItem?.Tag is not string tag) return;
        int minutes = int.Parse(tag);
        if (minutes != settings.RangeMinutes) { settings.RangeMinutes = minutes; settings.Save(); }
        Plot();
    }

    void Plot()
    {
        var span = TimeSpan.FromMinutes(settings.RangeMinutes);
        Chart.Show(monitor.History.Last(span), span);
    }

    void ShowReadout(BatterySample? s) =>
        Readout.Text = s == null ? "電池功率" : $"{s.Time:HH:mm:ss}　{Ui.Watts(s.RateMw)}　{Ui.Unit(s.VoltageMv / 1000.0, "0.00", "V")}";

    void Refresh()
    {
        var s = monitor.Latest;
        var info = monitor.Info;
        double? percent = info?.FullMwh is > 0 and int full && s?.CapacityMwh is int cap ? Math.Clamp(100.0 * cap / full, 0, 100) : null;
        State.Text = s == null ? "找不到電池" : s.Charging ? "充電中" : s.Discharging && s.Online ? "已接電源，仍在耗電" : s.Discharging ? "使用電池" : percent >= 99 ? "已充滿" : "已接電源，未充電";
        Power.Text = Ui.Watts(s?.RateMw);
        Forecast.Text = s == null ? "確認電池驅動已啟動，恢復後會自動重新讀取。"
            : monitor.History.Remaining(info?.FullMwh) is TimeSpan t ? (s.RateMw > 0 ? $"約 {Ui.Span(t)}後充滿" : $"約可再用 {Ui.Span(t)}") : s.RateMw is > -100 and < 100 ? "電池目前幾乎沒有充放電" : "正在估算剩餘時間";
        Percent.Text = percent is double p ? $"{p:0}%" : "";
        Level.Value = percent ?? 0;
        string[] text =
        [
            Ui.Unit(s?.VoltageMv / 1000.0, "0.000", "V"), Ui.Unit(s?.CurrentMa, "+0;−0;0", "mA"), Ui.Unit(s?.TempC, "0.0", "°C"),
            Ui.Unit(s?.CapacityMwh / 1000.0, "0.00", "Wh"), Ui.Unit(info?.FullMwh / 1000.0, "0.00", "Wh"), Ui.Unit(info?.DesignMwh / 1000.0, "0.00", "Wh"),
            Ui.Unit(info?.HealthPercent, "0", "%"), info?.Cycles?.ToString() ?? "—",
        ];
        for (int i = 0; i < values.Length; i++) values[i].Text = text[i];
        LogError.Visibility = monitor.LogError == null ? Visibility.Collapsed : Visibility.Visible;
        LogError.Text = $"無法寫入 CSV 記錄：{monitor.LogError}";
        Plot();
    }
}
