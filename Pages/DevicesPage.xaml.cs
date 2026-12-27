using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WarsawControl.Core;

namespace WarsawControl.Pages;

public sealed partial class DevicesPage : UserControl
{
    public DevicesPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Load();
    }

    void OnRefresh(object sender, RoutedEventArgs e) => Load();

    async void Load()
    {
        Again.IsEnabled = false;
        ProblemTitle.Text = "正在讀取裝置";
        var (problems, main) = await Task.Run(Devices.Read);
        ProblemTitle.Text = problems.Count == 0 ? "所有裝置正常" : $"{problems.Count} 個裝置需要注意";
        Problems.ItemsSource = problems;
        Main.ItemsSource = main;
        Again.IsEnabled = true;
    }
}
