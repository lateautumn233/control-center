using Microsoft.Win32;

namespace WarsawControl.Core;

public sealed record DeviceRow(string Name, string Id, string Version, uint Problem)
{
    public bool Ok => Problem == 0;
    public string Detail => string.IsNullOrEmpty(Version) ? Id : $"{Id}　·　{Version}";
    public string State => Problem switch
    {
        0 => "正常",
        10 => "無法啟動（代碼 10）",
        14 => "需要重新啟動（代碼 14）",
        22 => "已停用（代碼 22）",
        28 => "缺少驅動（代碼 28）",
        31 => "驅動未載入（代碼 31）",
        43 => "裝置回報錯誤（代碼 43）",
        53 => "保留給核心偵錯（代碼 53）",
        _ => $"代碼 {Problem}",
    };
}

public static class Devices
{
    /// <summary>Warsaw parts that have no telling device class.</summary>
    static readonly string[] KnownIds = [@"ACPI\QCOMF189", @"ACPI\CLFN0007", @"ACPI\GDIX9916", @"ACPI\NVT8750", @"ACPI\CLFN0011"];
    static readonly Guid[] MainClasses =
    [
        new("4d36e968-e325-11ce-bfc1-08002be10318"),    // display adapters
        new("4d36e972-e325-11ce-bfc1-08002be10318"),    // network
        new("72631e54-78a4-11d0-bcf7-00aa00b7b32a"),    // batteries
        new("e0cbf06c-cd8b-4647-bb8a-263b43f0f974"),    // Bluetooth
    ];
    static readonly string[] Buses = [@"ACPI\", @"PCI\", @"USB\"];

    /// <summary>Every present device with a problem, and the main working ones.</summary>
    public static (List<DeviceRow> Problems, List<DeviceRow> Main) Read()
    {
        List<DeviceRow> problems = [], main = [];
        foreach (string id in Native.PresentDevices())
        {
            if (Native.CM_Locate_DevNodeW(out uint node, id, 0) != 0
                || Native.CM_Get_DevNode_Status(out uint status, out uint problem, node, 0) != 0) continue;
            if ((status & 0x400) == 0) problem = 0;                 // DN_HAS_PROBLEM
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
                bool mainClass = Guid.TryParse(key?.GetValue("ClassGUID") as string, out Guid cls) && MainClasses.Contains(cls);
                bool known = KnownIds.Any(k => id.StartsWith(k, StringComparison.OrdinalIgnoreCase));
                bool hardware = Buses.Any(b => id.StartsWith(b, StringComparison.OrdinalIgnoreCase));
                if (problem == 0 && !known && !(hardware && mainClass)) continue;
                string name = Friendly(key?.GetValue("FriendlyName") as string ?? key?.GetValue("DeviceDesc") as string) ?? "未知裝置";
                using var driver = key?.GetValue("Driver") is string d
                    ? Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + d) : null;
                (problem != 0 ? problems : main).Add(new(name, id, driver?.GetValue("DriverVersion") as string ?? "", problem));
            }
            catch (System.Security.SecurityException) { }
        }
        main.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        return (problems, main);
    }

    /// <summary>"@oem80.inf,%devicedesc%;Real name" to "Real name".</summary>
    public static string? Friendly(string? raw) => raw == null ? null : raw.StartsWith('@') ? raw[(raw.LastIndexOf(';') + 1)..] : raw;
}
