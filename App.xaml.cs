using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using WarsawControl.Core;

namespace WarsawControl;

public partial class App : Application
{
    public static new App Current => (App)Application.Current;
    public static bool Demo { get; private set; }
    public Settings Settings { get; } = Settings.Load();
    public Monitor Monitor { get; private set; } = null!;
    public MainWindow Window { get; private set; } = null!;

    public App()
    {
        // XAML failures end the process with no managed trace in the event log
        UnhandledException += (_, e) =>
        {
            try
            {
                string dir = Path.GetDirectoryName(CsvLog.Folder)!;
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "crash.txt"), $"{DateTime.Now:s} {e.Message}\r\n{e.Exception}");
            }
            catch (IOException) { }
        };
        string[] args = Environment.GetCommandLineArgs();
        if (args.Contains("--light")) RequestedTheme = ApplicationTheme.Light;
        else if (args.Contains("--dark")) RequestedTheme = ApplicationTheme.Dark;
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs e)
    {
        string[] args = Environment.GetCommandLineArgs();
        Demo = args.Contains("--demo");
        int shot = Array.IndexOf(args, "--shot");               // --shot DIR: draw every page to PNG files and quit
        if (shot < 0)
        {
            var main = AppInstance.FindOrRegisterForKey(Demo ? "demo" : "main");
            if (!main.IsCurrent)
            {
                await main.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
                Environment.Exit(0);
            }
            main.Activated += (_, _) => Window?.DispatcherQueue.TryEnqueue(Window.Reveal);
        }
        Monitor = new(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(), Settings, Demo);
        Window = new MainWindow();
        if (shot >= 0) { await Window.Shoot(args[shot + 1]); Environment.Exit(0); }
        if (args.Contains("--tray")) Window.StartHidden(); else Window.Activate();
        Monitor.Start();
    }
}
