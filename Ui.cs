using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace WarsawControl;

static class Ui
{
    /// <summary>A theme brush for code-built elements, in the theme the element really has.</summary>
    public static Brush Brush(FrameworkElement at, string key)
    {
        string theme = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast ? "HighContrast"
            : at.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        return Find(Application.Current.Resources, theme, key) ?? (Brush)Application.Current.Resources[key];
    }

    static Brush? Find(ResourceDictionary d, string theme, string key)
    {
        foreach (string t in new[] { theme, "Default" })
            if (d.ThemeDictionaries.TryGetValue(t, out var o) && o is ResourceDictionary td && td.TryGetValue(key, out var b)) return b as Brush;
        for (int i = d.MergedDictionaries.Count - 1; i >= 0; i--)
            if (Find(d.MergedDictionaries[i], theme, key) is Brush b) return b;
        return null;
    }

    public static string Watts(int? mw) => mw is int v ? (v / 1000.0).ToString("+0.00 W;−0.00 W;0.00 W") : "—";
    public static string Unit(double? v, string format, string unit) => v is double x ? x.ToString(format) + " " + unit : "—";
    public static string Span(TimeSpan t) => t.TotalMinutes < 1 ? "不到 1 分鐘" : t.TotalHours < 1 ? $"{t.Minutes} 分鐘" : $"{(int)t.TotalHours} 小時 {t.Minutes} 分";
}
