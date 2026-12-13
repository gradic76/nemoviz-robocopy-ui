// Probe (not shipped): a real Win32 dialog (#32770, like Windows' Run dialog) built from an
// in-memory template in C#, to hear whether JAWS speaks access keys here when it does not in
// WinForms (author, 2026-12-13). Run with -check to create it hidden and list its controls.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class Proba
{
    delegate IntPtr DlgProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DialogBoxIndirectParam(IntPtr inst, IntPtr tmpl, IntPtr parent, DlgProc proc, IntPtr init);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDialogIndirectParam(IntPtr inst, IntPtr tmpl, IntPtr parent, DlgProc proc, IntPtr init);
    [DllImport("user32.dll")] static extern bool EndDialog(IntPtr h, IntPtr result);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, string l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBox(IntPtr h, string text, string caption, uint type);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr m, uint flags, IntPtr id, string text);
    [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr m, uint flags, int x, int y, int r, IntPtr h, IntPtr rect);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(IntPtr name);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    const uint WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_TABSTOP = 0x10000, WS_DISABLED = 0x8000000,
        WS_POPUP = 0x80000000, WS_CAPTION = 0xC00000, WS_SYSMENU = 0x80000, WS_MINIMIZEBOX = 0x20000, WS_VSCROLL = 0x200000,
        DS_SETFONT = 0x40, DS_MODALFRAME = 0x80, DS_CENTER = 0x800, WS_EX_APPWINDOW = 0x40000, WS_EX_CLIENTEDGE = 0x200,
        ES_AUTOHSCROLL = 0x80, BS_DEFPUSHBUTTON = 1, BS_AUTOCHECKBOX = 3, CBS_DROPDOWNLIST = 3;
    const ushort BUTTON = 0x80, EDIT = 0x81, STATIC = 0x82, COMBO = 0x85;
    const int ID_SRC = 101, ID_BROWSE = 102, ID_DST = 103, ID_MODE = 104, ID_SIM = 105,
        ID_OK = 1, ID_STOP = 110, ID_HELP = 111, ID_EXIT = 112, IDCANCEL = 2;

    static readonly DlgProc proc = Proc;

    static IntPtr Template(bool visible)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms, Encoding.Unicode);
        Action<string> str = s => { foreach (char c in s) w.Write((ushort)c); w.Write((ushort)0); };
        Action align = () => { while (ms.Position % 4 != 0) w.Write((byte)0); };
        int count = 0;
        var items = new MemoryStream();
        var iw = new BinaryWriter(items, Encoding.Unicode);
        Action<uint, uint, int, int, int, int, int, ushort, string> item = (style, ex, x, y, cx, cy, id, cls, text) =>
        {
            while (items.Position % 4 != 0) iw.Write((byte)0);
            iw.Write(style | WS_CHILD | WS_VISIBLE); iw.Write(ex);
            iw.Write((short)x); iw.Write((short)y); iw.Write((short)cx); iw.Write((short)cy); iw.Write((ushort)id);
            iw.Write((ushort)0xFFFF); iw.Write(cls);
            foreach (char c in text) iw.Write((ushort)c); iw.Write((ushort)0);
            iw.Write((ushort)0);
            count++;
        };
        // Layout in dialog units; the dialog manager scales them with the font and the screen DPI.
        item(0, 0, 7, 9, 60, 8, -1, STATIC, "&A, izvor:");
        item(WS_TABSTOP | ES_AUTOHSCROLL, WS_EX_CLIENTEDGE, 70, 7, 180, 13, ID_SRC, EDIT, "");
        item(WS_TABSTOP, 0, 255, 6, 70, 15, ID_BROWSE, BUTTON, "Odaberi i&zvor...");
        item(0, 0, 7, 28, 60, 8, -1, STATIC, "&B, odredište:");
        item(WS_TABSTOP | ES_AUTOHSCROLL, WS_EX_CLIENTEDGE, 70, 26, 180, 13, ID_DST, EDIT, "");
        item(0, 0, 7, 47, 60, 8, -1, STATIC, "&Način:");
        item(WS_TABSTOP | CBS_DROPDOWNLIST | WS_VSCROLL, 0, 70, 45, 180, 80, ID_MODE, COMBO, "");
        item(WS_TABSTOP | BS_AUTOCHECKBOX, 0, 7, 64, 240, 10, ID_SIM, BUTTON, "&Simulacija: probna virtualna kopija (/L)");
        item(WS_TABSTOP | BS_DEFPUSHBUTTON, 0, 75, 84, 60, 15, ID_OK, BUTTON, "&Potvrdi");
        item(WS_TABSTOP | WS_DISABLED, 0, 139, 84, 60, 15, ID_STOP, BUTTON, "Za&ustavi");
        item(WS_TABSTOP, 0, 203, 84, 60, 15, ID_HELP, BUTTON, "Po&moć");
        item(WS_TABSTOP, 0, 267, 84, 60, 15, ID_EXIT, BUTTON, "&Izlaz");

        uint style = DS_SETFONT | DS_MODALFRAME | DS_CENTER | WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
        if (visible) style |= WS_VISIBLE;
        w.Write(style); w.Write(WS_EX_APPWINDOW); w.Write((ushort)count);
        w.Write((short)0); w.Write((short)0); w.Write((short)334); w.Write((short)106);
        w.Write((ushort)0); w.Write((ushort)0); str("Robocopy, proba");
        w.Write((ushort)9); str("Segoe UI");
        align();
        w.Write(items.ToArray());
        byte[] b = ms.ToArray();
        IntPtr p = Marshal.AllocHGlobal(b.Length);
        Marshal.Copy(b, 0, p, b.Length);
        return p;
    }

    static IntPtr Proc(IntPtr h, uint msg, IntPtr wp, IntPtr lp)
    {
        switch (msg)
        {
            case 0x0110: // WM_INITDIALOG
                IntPtr cb = GetDlgItem(h, ID_MODE);
                foreach (string s in new[] { "Kopiraj s podmapama, i praznima (/E)", "Kopiraj samo glavnu mapu, bez podmapa", "Zrcali: kopiraj i obriši višak na odredištu (/MIR)" })
                    SendMessage(cb, 0x0143 /* CB_ADDSTRING */, IntPtr.Zero, s);
                SendMessage(cb, 0x014E /* CB_SETCURSEL */, IntPtr.Zero, IntPtr.Zero);
                return (IntPtr)1;
            case 0x0053: // WM_HELP, sent by the dialog manager on F1
                MessageBox(h, "Ovdje bi se otvorila pomoć.", "Robocopy, proba", 0x40);
                return (IntPtr)1;
            case 0x0010: // WM_CLOSE: the close box and Alt+F4 close; Esc (IDCANCEL) does not
                EndDialog(h, IntPtr.Zero);
                return (IntPtr)1;
            case 0x0111: // WM_COMMAND
                int id = (int)wp & 0xFFFF;
                if (id == ID_EXIT) EndDialog(h, IntPtr.Zero);
                else if (id == ID_OK) MessageBox(h, "Potvrdi je pritisnut.", "Robocopy, proba", 0x40);
                else if (id == ID_BROWSE) MessageBox(h, "Ovdje bi se otvorio izbor mape.", "Robocopy, proba", 0x40);
                else if (id == ID_HELP) HelpMenu(h);
                return (IntPtr)(id == IDCANCEL ? 1 : 0);
        }
        return IntPtr.Zero;
    }

    static void HelpMenu(IntPtr h)
    {
        IntPtr m = CreatePopupMenu();
        AppendMenu(m, 0, (IntPtr)1, "&Pomoć\tF1");
        AppendMenu(m, 0, (IntPtr)2, "Provjeri &ažuriranja");
        AppendMenu(m, 0, (IntPtr)3, "Što je &novo");
        AppendMenu(m, 0, (IntPtr)4, "&O programu");
        RECT r; GetWindowRect(GetDlgItem(h, ID_HELP), out r);
        PostMessage(h, 0x0100 /* WM_KEYDOWN */, (IntPtr)0x28 /* VK_DOWN */, IntPtr.Zero); // first item highlighted
        int cmd = TrackPopupMenu(m, 0x0100 /* TPM_RETURNCMD */, r.L, r.B, 0, h, IntPtr.Zero);
        DestroyMenu(m);
        if (cmd != 0) MessageBox(h, "Odabrana stavka " + cmd + ".", "Robocopy, proba", 0x40);
    }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        IntPtr inst = GetModuleHandle(IntPtr.Zero);
        if (args.Length > 0 && args[0] == "-check")
        {
            Console.OutputEncoding = Encoding.UTF8;
            IntPtr d = CreateDialogIndirectParam(inst, Template(false), IntPtr.Zero, proc, IntPtr.Zero);
            if (d == IntPtr.Zero) { Console.WriteLine("dialog NOT created, error " + Marshal.GetLastWin32Error()); return 1; }
            var cls = new StringBuilder(64); GetClassName(d, cls, 64); Console.WriteLine("dialog class " + cls);
            EnumChildWindows(d, (c, l) =>
            {
                var k = new StringBuilder(64); var t = new StringBuilder(256);
                GetClassName(c, k, 64); GetWindowText(c, t, 256);
                Console.WriteLine("  " + k + " | " + t);
                return true;
            }, IntPtr.Zero);
            DestroyWindow(d);
            return 0;
        }
        DialogBoxIndirectParam(inst, Template(true), IntPtr.Zero, proc, IntPtr.Zero);
        return 0;
    }
}
