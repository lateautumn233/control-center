using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using WarsawControl.Core;
using Windows.Foundation;

namespace WarsawControl;

/// <summary>Net battery power over time: charge fills upwards from the zero line, drain downwards.</summary>
public sealed partial class PowerChart : Grid
{
    const double Left = 44, Bottom = 24, Top = 8;
    readonly Canvas canvas = new();
    readonly Line cross = new() { StrokeThickness = 1, Visibility = Visibility.Collapsed };
    readonly Ellipse dot = new() { Width = 10, Height = 10, StrokeThickness = 2, Visibility = Visibility.Collapsed };
    List<BatterySample> data = [];
    TimeSpan span;
    double min, max;
    double? pointer;

    /// <summary>The sample under the finger or mouse, null when there is none.</summary>
    public event Action<BatterySample?>? Hover;

    public PowerChart()
    {
        Children.Add(canvas);
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);      // take pointer input everywhere
        AutomationProperties.SetName(this, "電池功率曲線");
        SizeChanged += (_, _) => Draw();
        ActualThemeChanged += (_, _) => Draw();
        PointerMoved += (_, e) => Track(e.GetCurrentPoint(this).Position.X);
        PointerPressed += (_, e) => Track(e.GetCurrentPoint(this).Position.X);
        PointerExited += (_, _) => Track(null);
        PointerCanceled += (_, _) => Track(null);
        PointerCaptureLost += (_, _) => Track(null);
    }

    public void Show(IEnumerable<BatterySample> samples, TimeSpan range)
    {
        data = samples.Where(s => s.RateMw != null).ToList();
        span = range;
        Draw();
    }

    double PlotWidth => ActualWidth - Left;
    double PlotHeight => ActualHeight - Top - Bottom;
    DateTime End => data[^1].Time;
    double X(DateTime t) => Left + PlotWidth * (1 - (End - t) / span);
    double Y(double watts) => Top + PlotHeight * (max - watts) / (max - min);
    Brush Theme(string key) => Ui.Brush(this, key);

    void Draw()
    {
        canvas.Children.Clear();
        if (PlotWidth < 40 || PlotHeight < 40) return;
        if (data.Count < 2)
        {
            Label("正在收集資料", Left, ActualHeight / 2 - 10, PlotWidth, TextAlignment.Center);
            return;
        }
        (min, max, double step) = Axis.Power(data.Min(s => s.RateMw!.Value) / 1000.0, data.Max(s => s.RateMw!.Value) / 1000.0);
        for (double w = min; w <= max + step / 2; w += step)
        {
            bool zero = Math.Abs(w) < step / 100;
            canvas.Children.Add(new Line
            {
                X1 = Left, X2 = ActualWidth, Y1 = Y(w), Y2 = Y(w), StrokeThickness = 1,
                Stroke = Theme(zero ? "TextFillColorTertiaryBrush" : "DividerStrokeColorDefaultBrush"),
            });
            Label(zero ? "0 W" : w.ToString("+0.##;−0.##"), 0, Y(w) - 8, Left - 8, TextAlignment.Right);
        }
        int parts = PlotWidth < 420 ? 2 : 4;
        for (int i = 0; i <= parts; i++)
        {
            double x = Left + PlotWidth * i / parts;
            var at = End - span * (1 - (double)i / parts);
            Label(at.ToString(span.TotalMinutes <= 5 ? "HH:mm:ss" : "HH:mm"), i == 0 ? x : i == parts ? x - 80 : x - 40, ActualHeight - 18, 80,
                i == 0 ? TextAlignment.Left : i == parts ? TextAlignment.Right : TextAlignment.Center);
        }
        foreach (var run in Runs()) Curve(run);
        cross.Stroke = Theme("TextFillColorSecondaryBrush");
        canvas.Children.Add(cross);
        canvas.Children.Add(dot);
        Track(pointer);
    }

    /// <summary>Unbroken stretches, averaged so that there is at most one point per 1.5 pixels.</summary>
    IEnumerable<List<Point>> Runs()
    {
        List<Point> run = [];
        double sx = 0, sw = 0; int n = 0; DateTime? last = null;
        void Flush() { if (n > 0) run.Add(new(sx / n, sw / n)); sx = sw = n = 0; }
        foreach (var s in data)
        {
            if (last is DateTime l && s.Time - l > History.Gap)
            {
                Flush();
                if (run.Count > 1) yield return run;
                run = [];
            }
            double x = X(s.Time);
            if (n > 0 && x - sx / n > 1.5) Flush();
            sx += x; sw += s.RateMw!.Value / 1000.0; n++;
            last = s.Time;
        }
        Flush();
        if (run.Count > 1) yield return run;
    }

    /// <summary>Cuts the run where it crosses zero, each piece gets the colour of its side.</summary>
    void Curve(List<Point> run)
    {
        List<Point> piece = [run[0]];
        for (int i = 1; i < run.Count; i++)
        {
            Point a = run[i - 1], b = run[i];
            if (a.Y * b.Y < 0)
            {
                Point zero = new(a.X + (b.X - a.X) * a.Y / (a.Y - b.Y), 0);
                piece.Add(zero);
                Piece(piece);
                piece = [zero];
            }
            piece.Add(b);
        }
        Piece(piece);
    }

    void Piece(List<Point> watts)
    {
        if (watts.Count < 2) return;
        var brush = Theme(watts.Sum(p => p.Y) >= 0 ? "ChargeBrush" : "DrainBrush");
        var line = new PointCollection();
        foreach (var p in watts) line.Add(new(p.X, Y(p.Y)));
        var area = new PointCollection { new(watts[0].X, Y(0)) };
        foreach (var p in line) area.Add(p);
        area.Add(new(watts[^1].X, Y(0)));
        canvas.Children.Add(new Polygon { Points = area, Fill = brush, Opacity = 0.16 });
        canvas.Children.Add(new Polyline { Points = line, Stroke = brush, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
    }

    void Label(string text, double x, double y, double width, TextAlignment align)
    {
        var t = new TextBlock { Text = text, Width = width, FontSize = 12, TextAlignment = align, Foreground = Theme("TextFillColorSecondaryBrush") };
        Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
        canvas.Children.Add(t);
    }

    void Track(double? x)
    {
        pointer = x;
        var s = x is double px && data.Count > 1 && px >= Left ? data.MinBy(d => Math.Abs(X(d.Time) - px)) : null;
        cross.Visibility = dot.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
        if (s != null)
        {
            double at = X(s.Time), y = Y(s.RateMw!.Value / 1000.0);
            (cross.X1, cross.X2, cross.Y1, cross.Y2) = (at, at, Top, Top + PlotHeight);
            dot.Fill = Theme(s.RateMw >= 0 ? "ChargeBrush" : "DrainBrush");
            dot.Stroke = Theme("PlotBrush");
            Canvas.SetLeft(dot, at - 5); Canvas.SetTop(dot, y - 5);
        }
        Hover?.Invoke(s);
    }
}
