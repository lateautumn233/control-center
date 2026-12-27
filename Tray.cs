using System.Runtime.InteropServices;

namespace WarsawControl;

/// <summary>Notification area icon, messages arrive through a subclass of the main window.</summary>
sealed class Tray : IDisposable
{
    const uint Callback = 0x8001;
    const uint Add = 0, Modify = 1, Delete = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyIconData
    {
        public int Size; public nint Hwnd; public uint Id, Flags, CallbackMessage; public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags; public Guid Guid; public nint BalloonIcon;
    }
    delegate nint SubclassProc(nint hwnd, uint msg, nint w, nint l, nuint id, nuint data);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern bool Shell_NotifyIconW(uint op, ref NotifyIconData d);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern nint LoadImageW(nint inst, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern bool AppendMenuW(nint menu, uint flags, nuint id, string text);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint param);
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out long point);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);

    readonly nint hwnd, icon;
    readonly SubclassProc proc;             // keep the delegate alive
    readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    readonly Action open, quit;
    string tip = "Warsaw 控制中心";

    public Tray(nint hwnd, string iconFile, Action open, Action quit)
    {
        (this.hwnd, this.open, this.quit, proc) = (hwnd, open, quit, Proc);
        int size = GetSystemMetricsForDpi(49, GetDpiForWindow(hwnd));           // SM_CXSMICON
        icon = LoadImageW(0, iconFile, 1, size, size, 0x10);
        SetWindowSubclass(hwnd, proc, 1, 0);
        Send(Add);
    }

    public string Tip
    {
        set { if (value != tip) { tip = value.Length > 127 ? value[..127] : value; Send(Modify); } }
    }

    void Send(uint op)
    {
        var d = new NotifyIconData { Size = Marshal.SizeOf<NotifyIconData>(), Hwnd = hwnd, Id = 1, Flags = 7, CallbackMessage = Callback, Icon = icon, Tip = tip, Info = "", InfoTitle = "" };
        Shell_NotifyIconW(op, ref d);
    }

    nint Proc(nint h, uint msg, nint w, nint l, nuint id, nuint data)
    {
        if (msg == Callback)
        {
            if ((uint)l == 0x202) open();                                       // WM_LBUTTONUP
            else if ((uint)l == 0x205) Menu();                                  // WM_RBUTTONUP, also a long press
            return 0;
        }
        if (msg == taskbarCreated) Send(Add);                                   // Explorer restarted
        return DefSubclassProc(h, msg, w, l);
    }

    void Menu()
    {
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, 0, 1, "開啟");
        AppendMenuW(menu, 0, 2, "結束");
        GetCursorPos(out long p);
        SetForegroundWindow(hwnd);
        int chosen = TrackPopupMenuEx(menu, 0x100, (int)p, (int)(p >> 32), hwnd, 0);      // TPM_RETURNCMD
        DestroyMenu(menu);
        if (chosen == 1) open(); else if (chosen == 2) quit();
    }

    public void Dispose()
    {
        Send(Delete);
        RemoveWindowSubclass(hwnd, proc, 1);
        DestroyIcon(icon);
    }
}
