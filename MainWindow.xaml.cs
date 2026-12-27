using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using WarsawControl.Pages;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace WarsawControl;

public sealed partial class MainWindow : Window
{
    readonly Dictionary<string, UIElement> pages = [];
    Tray? tray;
    bool quitting;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, @"Assets\app.ico"));
        if (App.Demo) Title = BarText.Text = "Warsaw 控制中心　·　示範資料，非實際讀數";
        SizeToWorkArea();
        AppWindow.Closing += (_, e) =>
        {
            if (quitting || !App.Current.Settings.CloseToTray) { tray?.Dispose(); tray = null; return; }
            e.Cancel = true;
            AppWindow.Hide();
        };
        AppWindow.Changed += (w, _) => App.Current.Monitor.Visible = w.IsVisible && w.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        App.Current.Monitor.Updated += () =>
        {
            if (tray == null) return;
            var s = App.Current.Monitor.Latest;
            tray.Tip = s == null ? "找不到電池" : $"{Ui.Watts(s.RateMw)}　{Ui.Unit(s.VoltageMv / 1000.0, "0.00", "V")}　{Ui.Unit(s.TempC, "0.0", "°C")}";
        };
        ApplyTray();
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    void SizeToWorkArea()
    {
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Resize(new SizeInt32((int)Math.Min(area.Width, 860 * scale), (int)Math.Min(area.Height, 820 * scale)));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);

    public void ApplyTray()
    {
        if (App.Current.Settings.CloseToTray && tray == null)
            tray = new(WinRT.Interop.WindowNative.GetWindowHandle(this), Path.Combine(AppContext.BaseDirectory, @"Assets\app.ico"), Reveal, Quit);
        else if (!App.Current.Settings.CloseToTray) { tray?.Dispose(); tray = null; }
    }

    public void Reveal() { AppWindow.Show(); Activate(); }

    /// <summary>Started at login. Without the tray icon there would be no way back in, then only minimise.</summary>
    public void StartHidden()
    {
        if (tray != null) { App.Current.Monitor.Visible = false; return; }
        Activate();
        (AppWindow.Presenter as OverlappedPresenter)?.Minimize();
    }

    void Quit() { quitting = true; Close(); }

    void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is NavigationViewItem { Tag: string tag }) Go(tag);
    }

    void Go(string tag)
    {
        if (!pages.TryGetValue(tag, out var page))
            pages[tag] = page = tag switch { "Charge" => new ChargePage(), "Display" => new DisplayPage(), "Fan" => new FanPage(), "Devices" => new DevicesPage(), _ => new SettingsPage() };
        Host.Content = page;
        Scroll.ChangeView(null, 0, null, true);
    }

    /// <summary>Draws the pages at a landscape and a phone width, outside the visible desktop.</summary>
    public async Task Shoot(string dir)
    {
        Directory.CreateDirectory(dir);
        SystemBackdrop = null;
        Root.Background = Ui.Brush(Root, "SolidBackgroundFillColorBaseBrush");
        AppWindow.IsShownInSwitchers = false;
        AppWindow.Move(new PointInt32(-20000, -20000));
        AppWindow.Show(false);
        if (App.Demo) { App.Current.Settings.RangeMinutes = 30; App.Current.Monitor.FillDemo(); } else App.Current.Monitor.Start();
        pages.Clear();
        foreach (int width in new[] { 860, 430 })
        {
            foreach (NavigationViewItem item in Nav.MenuItems)
            {
                double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
                AppWindow.ResizeClient(new SizeInt32((int)(width * scale), (int)(860 * scale)));
                Nav.SelectedItem = item;
                Go((string)item.Tag);
                await Task.Delay(App.Demo ? 900 : 4000);
                var bmp = new RenderTargetBitmap();
                await bmp.RenderAsync(Root);
                byte[] px = (await bmp.GetPixelsAsync()).ToArray();
                using var mem = new InMemoryRandomAccessStream();
                var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, mem);
                enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bmp.PixelWidth, (uint)bmp.PixelHeight, 96, 96, px);
                await enc.FlushAsync();
                using var file = File.Create(Path.Combine(dir, $"{width}-{item.Tag}.png"));
                await mem.AsStreamForRead().CopyToAsync(file);
            }
        }
    }
}
