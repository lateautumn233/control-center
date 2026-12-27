using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using WarsawControl.Core;

namespace WarsawControl.Pages;

public sealed partial class FanPage : UserControl
{
    readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly ToggleButton auto, stop;
    readonly ToggleButton[] presets, choices;
    FanStatus? demo = App.Demo ? new(true, 0, 67, 67, Fan.Rpm(67), 71.4, false, false, 0, 0) : null;
    bool busy, filling;

    // Sliders and handles are saved once they rest, not for every pixel.
    readonly DispatcherTimer settleSpeed = new() { Interval = TimeSpan.FromMilliseconds(300) };
    readonly DispatcherTimer settleCurve = new() { Interval = TimeSpan.FromMilliseconds(300) };
    readonly (Slider Slider, TextBlock Value) speed, temp, duty, gap;
    readonly Grid[] handles = new Grid[FanCurve.Count];
    FanCurve? curve;
    int selected;
    double? temperature;

    public FanPage()
    {
        InitializeComponent();
        auto = Choice("自動", () => Pick(true, 0));
        stop = Choice("停轉", () => Pick(false, 0));
        presets = [.. Fan.Presets.Select(p => Choice(p.Name, () => Pick(false, p.Duty)))];
        Automatic.Children.Add(auto);
        Automatic.Children.Add(stop);
        foreach (var b in presets) Steps.Children.Add(b);
        speed = AddSlider(SpeedRow, "轉速", "手動轉速", Fan.MinDuty, Fan.MaxDuty, v =>
        {
            speed.Value.Text = SpeedText(v);
            Restart(settleSpeed);
        });

        choices = [.. Enumerable.Range(0, FanCurve.Count).Select(i => Choice($"{i + 1}", () => Select(i)))];
        for (int i = 0; i < FanCurve.Count; i++)
        {
            choices[i].MinWidth = 52;
            AutomationProperties.SetName(choices[i], $"曲線第 {i + 1} 點");
            Choices.Children.Add(choices[i]);
            Handles.Children.Add(handles[i] = Handle(i));
        }
        temp = AddSlider(PointRows, "溫度", "所選點的溫度", FanCurve.Lowest, FanCurve.Highest, v => Change(curve!.Move(selected, v, curve.Points[selected].Duty)));
        duty = AddSlider(PointRows, "轉速", "所選點的轉速", Fan.MinDuty, Fan.MaxDuty, v => Change(curve!.Move(selected, curve.Points[selected].Temp, v)));
        gap = AddSlider(PointRows, "降速差", "降速差", FanCurve.MinHysteresis, FanCurve.MaxHysteresis, v => Change(curve! with { Hysteresis = v }));

        settleSpeed.Tick += (_, _) => SaveSpeed();
        settleCurve.Tick += (_, _) => SaveCurve();
        poll.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { Refresh(); LoadCurve(); poll.Start(); };
        Unloaded += (_, _) => { poll.Stop(); if (settleSpeed.IsEnabled) SaveSpeed(); if (settleCurve.IsEnabled) SaveCurve(); };
        ActualThemeChanged += (_, _) => Draw();
    }

    static string SpeedText(int duty) => $"{duty}% · 約 {Math.Round(Fan.Rpm(duty) / 100.0) * 100:N0}";

    static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }

    static ToggleButton Choice(string text, Action pick)
    {
        var b = new ToggleButton { Content = text, MinWidth = 76, MinHeight = 44 };
        b.Click += (_, _) => pick();
        return b;
    }

    (Slider, TextBlock) AddSlider(StackPanel parent, string name, string spoken, int min, int max, Action<int> changed)
    {
        var row = new Grid { ColumnSpacing = 12 };
        foreach (var w in new[] { new GridLength(48), new GridLength(1, GridUnitType.Star), new GridLength(112) }) row.ColumnDefinitions.Add(new() { Width = w });
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = 1, IsThumbToolTipEnabled = false };
        AutomationProperties.SetName(slider, spoken);
        var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        foreach (var e in new FrameworkElement[] { label, slider, value }) row.Children.Add(e);
        parent.Children.Add(row);
        slider.ValueChanged += (_, e) => { if (!filling) changed((int)Math.Round(e.NewValue)); };
        return (slider, value);
    }

    // ---- Speed ----

    async void Refresh()
    {
        if (busy) return;
        busy = true;
        try { Show(demo ?? await Task.Run(Fan.Read)); }
        finally { busy = false; }
    }

    async void Pick(bool automatic, int percent)
    {
        settleSpeed.Stop();
        if (demo != null)
        {
            int d = automatic ? 67 : percent;
            Show(demo = demo with { Auto = automatic, Manual = percent, Duty = d, Rpm = Fan.Rpm(d) });
            return;
        }
        bool ok = await Task.Run(() => Fan.Set(automatic, percent));
        Show(await Task.Run(Fan.Read));
        if (!ok) Tell(InfoBarSeverity.Error, "無法變更風扇設定", "驅動沒有接受這項變更。");
    }

    void SaveSpeed() => Pick(false, (int)Math.Round(speed.Slider.Value));

    void Tell(InfoBarSeverity severity, string title, string message) =>
        (Notice.Severity, Notice.Title, Notice.Message, Notice.IsOpen) = (severity, title, message, true);

    void Show(FanStatus? s)
    {
        foreach (var b in presets.Append(auto).Append(stop)) b.IsEnabled = s != null;
        speed.Slider.IsEnabled = s != null;
        if (!settleSpeed.IsEnabled)
        {
            auto.IsChecked = s is { Auto: true };
            stop.IsChecked = s is { Auto: false, Manual: 0 };
            for (int i = 0; i < presets.Length; i++) presets[i].IsChecked = s is { Auto: false } && s.Manual == Fan.Presets[i].Duty;
            int d = s == null ? 0 : s.Auto ? s.Duty : s.Manual;
            filling = true;
            speed.Slider.Value = Math.Max(d, Fan.MinDuty);
            filling = false;
            speed.Value.Text = d == 0 ? "—" : SpeedText(d);
        }
        temperature = s?.TempC;
        if (s != null && curve == null && demo == null) LoadCurve();
        Draw();
        if (s == null)
        {
            curve = null;
            CurvePanel.Visibility = Visibility.Collapsed;
            (State.Text, Speed.Text, Detail.Text, ModeNote.Text) = ("無法控制", "—", "", "");
            Tell(InfoBarSeverity.Warning, "找不到風扇驅動", "需要安裝 wfan 0.2 以上的驅動，並使用含有 FAN0 裝置的開機核心。");
            return;
        }
        if (s.Problem is string problem)
            Tell(InfoBarSeverity.Error, problem, (s.Latched ? "已停止重試，重新選擇模式可再試一次。" : "稍後自動重試。") + $"（0x{s.LastStatus:X8}）");
        else Notice.IsOpen = false;
        State.Text = s.Duty == 0 ? "風扇停轉" : "風扇運轉中";
        Speed.Text = s.Duty == 0 ? "0 RPM" : $"{Math.Round(s.Rpm / 100.0) * 100:N0} RPM";
        Detail.Text = $"標稱轉速　·　占空比 {s.Duty}%　·　SoC 溫度 {Ui.Unit(s.TempC, "0.0", "°C")}";
        ModeNote.Text = s.Auto ? "依 SoC 溫度和下方的曲線自動調整。拖動滑桿會改為手動。"
            : "維持所選轉速，重新開機後仍有效。螢幕關閉時改為自動。";
    }

    // ---- Curve ----

    async void LoadCurve()
    {
        var read = demo != null ? FanCurve.Default : await Task.Run(Fan.ReadCurve);
        if (settleCurve.IsEnabled) return;                          // the user is already moving a point
        curve = read;
        CurvePanel.Visibility = curve == null ? Visibility.Collapsed : Visibility.Visible;
        Fill();
    }

    void Select(int point)
    {
        selected = point;
        Fill();
    }

    void Change(FanCurve c)
    {
        curve = c;
        Fill();
        Restart(settleCurve);
    }

    void OnReset(object sender, RoutedEventArgs e) => Change(FanCurve.Default);

    async void SaveCurve()
    {
        settleCurve.Stop();
        if (demo != null || curve is not FanCurve c || await Task.Run(() => Fan.Set(c))) return;
        LoadCurve();
        Tell(InfoBarSeverity.Error, "無法儲存風扇曲線", "驅動沒有接受這項變更。");
    }

    void Fill()
    {
        if (curve == null) return;
        var p = curve.Points[selected];
        filling = true;
        (temp.Slider.Value, duty.Slider.Value, gap.Slider.Value) = (p.Temp, p.Duty, curve.Hysteresis);
        filling = false;
        (temp.Value.Text, duty.Value.Text, gap.Value.Text) = ($"{p.Temp} °C", SpeedText(p.Duty), $"{curve.Hysteresis} °C");
        for (int i = 0; i < choices.Length; i++) choices[i].IsChecked = i == selected;
        Draw();
    }

    // ---- Plot ----

    const double From = 25, To = 105, Left = 36, Foot = 22, Reach = 44;
    double PlotWidth => Plot.ActualWidth - Left;
    double Base => Plot.ActualHeight - Foot - 2;

    double X(double t) => Left + (Math.Clamp(t, From, To) - From) / (To - From) * PlotWidth;

    /// <summary>Stopped is the base line; the usable range fills the upper four fifths.</summary>
    double Y(double percent) => percent < Fan.MinDuty ? Base
        : 8 + (Base - 8) * 0.8 * (Fan.MaxDuty - percent) / (Fan.MaxDuty - Fan.MinDuty);

    /// <summary>A finger-sized grip that stays put while the plot below is redrawn.</summary>
    Grid Handle(int point)
    {
        var g = new Grid { Width = Reach, Height = Reach, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), ManipulationMode = ManipulationModes.None };
        g.Children.Add(new Ellipse { Width = 16, Height = 16, StrokeThickness = 2.5 });
        Windows.Foundation.Point grip = default;
        bool held = false;
        g.PointerPressed += (_, e) =>
        {
            if (curve == null || !(held = g.CapturePointer(e.Pointer))) return;
            Select(point);
            var at = e.GetCurrentPoint(Handles).Position;
            grip = new(at.X - X(curve.Points[point].Temp), at.Y - Y(curve.Points[point].Duty));
            e.Handled = true;
        };
        g.PointerMoved += (_, e) =>
        {
            if (!held || curve == null) return;
            var at = e.GetCurrentPoint(Handles).Position;
            double t = From + (at.X - grip.X - Left) / PlotWidth * (To - From);
            double d = Fan.MaxDuty - (at.Y - grip.Y - 8) / ((Base - 8) * 0.8) * (Fan.MaxDuty - Fan.MinDuty);
            var moved = curve.Move(point, (int)Math.Round(t), (int)Math.Round(d));
            if (!moved.Points.SequenceEqual(curve.Points)) Change(moved);
            e.Handled = true;
        };
        g.PointerReleased += (_, e) => g.ReleasePointerCapture(e.Pointer);
        g.PointerCaptureLost += (_, _) => held = false;
        return g;
    }

    void OnPlotSize(object sender, SizeChangedEventArgs e) => Draw();

    /// <summary>Speed over temperature: solid while warming up, dashed while cooling down.</summary>
    void Draw()
    {
        Plot.Children.Clear();
        if (curve == null || PlotWidth < 60) return;
        double right = Plot.ActualWidth;
        Brush quiet = Ui.Brush(this, "TextFillColorSecondaryBrush"), accent = Ui.Brush(this, "ChargeBrush"), now = Ui.Brush(this, "DrainBrush");
        Brush grid = Ui.Brush(this, "DividerStrokeColorDefaultBrush"), panel = Ui.Brush(this, "SolidBackgroundFillColorBaseBrush");

        foreach (int d in new[] { 0, Fan.MinDuty, 75, Fan.MaxDuty })
        {
            Plot.Children.Add(new Line { X1 = Left, X2 = right, Y1 = Y(d), Y2 = Y(d), Stroke = grid, StrokeThickness = 1 });
            Text(d == 0 ? "停" : $"{d}%", 0, Y(d) - 8, quiet, 0);
        }
        for (int t = 40; t <= 100; t += 20) Text($"{t} °C", X(t), Base + 6, quiet, 0.5);
        Trace(curve.Hysteresis, true);
        Trace(0, false);
        if (temperature is double c)
        {
            Plot.Children.Add(new Line { X1 = X(c), X2 = X(c), Y1 = 0, Y2 = Base, Stroke = now, StrokeThickness = 1.5 });
            Text($"目前 {c:0} °C", X(c) + 6, c < curve.Points[0].Temp ? -4 : Base - 20, now, 0); // the side the curve leaves empty
        }
        for (int i = 0; i < handles.Length; i++)
        {
            var dot = (Ellipse)handles[i].Children[0];
            (dot.Stroke, dot.Fill) = (accent, i == selected ? accent : panel);
            Canvas.SetLeft(handles[i], X(curve.Points[i].Temp) - Reach / 2);
            Canvas.SetTop(handles[i], Y(curve.Points[i].Duty) - Reach / 2);
            Canvas.SetZIndex(handles[i], i == selected ? 1 : 0);
        }

        void Trace(int shift, bool dashed)
        {
            var line = new Polyline { Stroke = dashed ? quiet : accent, StrokeThickness = dashed ? 1.5 : 2.5 };
            if (dashed) line.StrokeDashArray = [3, 3];
            line.Points.Add(new(Left, Base));
            line.Points.Add(new(X(curve.Points[0].Temp - shift), Base));
            foreach (var p in curve.Points) line.Points.Add(new(X(p.Temp - shift), Y(p.Duty)));
            line.Points.Add(new(right, Y(curve.Points[^1].Duty)));
            Plot.Children.Add(line);
        }

        void Text(string s, double x, double y, Brush brush, double anchor)
        {
            var b = new TextBlock { Text = s, FontSize = 12, Foreground = brush };
            b.Measure(new(200, 40));
            Canvas.SetLeft(b, Math.Clamp(x - b.DesiredSize.Width * anchor, 0, right - b.DesiredSize.Width));
            Canvas.SetTop(b, y);
            Plot.Children.Add(b);
        }
    }
}
