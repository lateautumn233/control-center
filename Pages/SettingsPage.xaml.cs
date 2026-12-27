using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WarsawControl.Core;

namespace WarsawControl.Pages;

public sealed partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
        var s = App.Current.Settings;
        TraySwitch.IsOn = s.CloseToTray;
        LogSwitch.IsOn = s.LogCsv;
        LoginSwitch.IsOn = Settings.RunAtLogin;
        TraySwitch.Toggled += (_, _) => { s.CloseToTray = TraySwitch.IsOn; s.Save(); App.Current.Window.ApplyTray(); };
        LogSwitch.Toggled += (_, _) => { s.LogCsv = LogSwitch.IsOn; s.Save(); };
        LoginSwitch.Toggled += (_, _) => Settings.RunAtLogin = LoginSwitch.IsOn;
        VersionText.Text = $"版本 {typeof(App).Assembly.GetName().Version?.ToString(3)}";
    }

    void OnFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CsvLog.Folder);
        Process.Start(new ProcessStartInfo(CsvLog.Folder) { UseShellExecute = true });
    }
}
