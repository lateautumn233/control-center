using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using WarsawControl.Core;

namespace WarsawControl.Pages;

public sealed partial class DisplayPage : UserControl
{
    readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(120) };
    bool loading, busy;

    public DisplayPage()
    {
        InitializeComponent();
        settle.Tick += async (_, _) =>
        {
            settle.Stop();
            int value = (int)Bright.Value;
            if (!await Task.Run(() => Brightness.Set(value))) Fail("無法調整亮度", "這個螢幕沒有接受 Windows 的亮度指令。");
        };
        Loaded += (_, _) => Load();
    }

    async void Load()
    {
        ShowRates();
        ShowModes();
        int? b = await Task.Run(Brightness.Read);
        loading = true;
        Bright.IsEnabled = b != null;
        Bright.Value = b ?? 0;
        BrightText.Text = b == null ? "不支援" : $"{b}%";
        loading = false;
    }

    void Fail(string title, string message) => (Error.Title, Error.Message, Error.IsOpen) = (title, message, true);

    static ToggleButton Choice(string text, bool on, Action pick)
    {
        var b = new ToggleButton { Content = text, IsChecked = on, MinWidth = 76, MinHeight = 44 };
        b.Click += (_, _) => { if (on) b.IsChecked = true; else pick(); };
        return b;
    }

    void ShowRates()
    {
        Rates.Children.Clear();
        if (RefreshRate.Read() is not var (w, h, hz, all)) { Resolution.Text = "讀不到顯示模式"; return; }
        foreach (int rate in all) Rates.Children.Add(Choice($"{rate} Hz", rate == hz, () => ChangeRate(hz, rate)));
        Resolution.Text = $"目前解析度 {w} × {h}";
    }

    /// <summary>Goes back by itself unless confirmed: with a mode the panel cannot show nobody could press a button.</summary>
    async void ChangeRate(int old, int hz)
    {
        if (busy) return;
        busy = true;
        Error.IsOpen = false;
        try
        {
            if (!RefreshRate.Set(hz, save: false)) { Fail("無法切換刷新率", $"驅動拒絕了 {hz} Hz，仍維持 {old} Hz。"); return; }
            int left = 10;
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = $"保留 {hz} Hz？", Content = $"{left} 秒後還原為 {old} Hz", PrimaryButtonText = "保留", CloseButtonText = "還原", DefaultButton = ContentDialogButton.Primary };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { if (--left <= 0) dialog.Hide(); else dialog.Content = $"{left} 秒後還原為 {old} Hz"; };
            timer.Start();
            bool keep = false;
            try { keep = await dialog.ShowAsync() == ContentDialogResult.Primary; }
            finally
            {
                timer.Stop();
                if (!RefreshRate.Set(keep ? hz : old, save: keep)) Fail(keep ? "刷新率未能儲存" : "無法還原刷新率", "請到 Windows 設定的進階顯示器檢查。");
            }
        }
        finally { busy = false; ShowRates(); }
    }

    void OnBright(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (loading || BrightText == null) return;
        BrightText.Text = $"{e.NewValue:0}%";
        settle.Stop();
        settle.Start();
    }

    void ShowModes()
    {
        Modes.Children.Clear();
        if (PowerMode.Read() is not int now) { ModeNote.Text = "這台裝置沒有提供電源模式。"; return; }
        for (int i = 0; i < PowerMode.Modes.Length; i++)
        {
            int index = i;
            Modes.Children.Add(Choice(PowerMode.Modes[i].Name, i == now, () =>
            {
                if (!PowerMode.Set(index)) Fail("無法切換電源模式", "Windows 沒有接受這項變更。");
                ShowModes();
            }));
        }
        ModeNote.Text = now < 0 ? "目前使用的是其他電源模式。" : "與 Windows 設定中的電源模式相同。";
    }
}
