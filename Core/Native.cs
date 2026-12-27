using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WarsawControl.Core;

static unsafe partial class Native
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte* input, int inputSize, byte* output, int outputSize, out int returned, nint overlapped);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_Interface_List_SizeW(out uint length, in Guid type, string? device, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_Interface_ListW(in Guid type, string? device, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")]
    internal static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    static string[] Split(char[] multi) => new string(multi).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    internal static string[] InterfacePaths(Guid type)
    {
        if (CM_Get_Device_Interface_List_SizeW(out uint n, type, null, 0) != 0 || n < 2) return [];
        var b = new char[n];
        return CM_Get_Device_Interface_ListW(type, null, b, n, 0) == 0 ? Split(b) : [];
    }

    internal static string[] PresentDevices()
    {
        const uint present = 0x100;
        if (CM_Get_Device_ID_List_SizeW(out uint n, null, present) != 0) return [];
        var b = new char[n + 1024];
        return CM_Get_Device_ID_ListW(null, b, (uint)b.Length, present) == 0 ? Split(b) : [];
    }
}
