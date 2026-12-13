// Win32.cs -- plain Win32 for the window: P/Invoke, in-memory dialog templates, text measuring,
// a folder picker (the system IFileOpenDialog) and a subclass for read-only multiline edits.
// Why Win32 and not WinForms (author, 2026-12-13): JAWS speaks access keys (Alt+letter) in real
// Win32 dialogs (#32770), measured on a probe, and spoke none in the WinForms window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NemovizRobocopy
{
    delegate IntPtr DlgProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    delegate IntPtr SubclassProc(IntPtr h, uint msg, IntPtr w, IntPtr l, IntPtr id, IntPtr data);

    static class W
    {
        public const uint WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_TABSTOP = 0x10000, WS_DISABLED = 0x8000000,
            WS_POPUP = 0x80000000, WS_CAPTION = 0xC00000, WS_SYSMENU = 0x80000, WS_MINIMIZEBOX = 0x20000, WS_VSCROLL = 0x200000,
            WS_GROUP = 0x20000, DS_SETFONT = 0x40, DS_MODALFRAME = 0x80, DS_CENTER = 0x800,
            WS_EX_APPWINDOW = 0x40000, WS_EX_CLIENTEDGE = 0x200,
            ES_MULTILINE = 4, ES_AUTOVSCROLL = 0x40, ES_AUTOHSCROLL = 0x80, ES_READONLY = 0x800,
            BS_PUSHBUTTON = 0, BS_AUTOCHECKBOX = 3, CBS_DROPDOWNLIST = 3, SS_LEFT = 0, SS_NOPREFIX = 0x80;
        public const ushort BUTTON = 0x80, EDIT = 0x81, STATIC = 0x82, COMBOBOX = 0x85;

        public const uint WM_CLOSE = 0x10, WM_SETICON = 0x80, WM_GETDLGCODE = 0x87, WM_KEYDOWN = 0x100,
            WM_INITDIALOG = 0x110, WM_COMMAND = 0x111, WM_TIMER = 0x113, WM_HELP = 0x53, WM_NEXTDLGCTL = 0x28,
            WM_APP = 0x8000, CB_ADDSTRING = 0x143, CB_GETCURSEL = 0x147, CB_SETCURSEL = 0x14E,
            BM_GETCHECK = 0xF0, BM_SETCHECK = 0xF1, EM_SETSEL = 0xB1;
        public const int IDOK = 1, IDCANCEL = 2, IDYES = 6;
        public const uint MB_OK = 0, MB_YESNO = 4, MB_ICONERROR = 0x10, MB_ICONQUESTION = 0x20, MB_ICONWARNING = 0x30,
            MB_ICONINFORMATION = 0x40, MB_DEFBUTTON2 = 0x100;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DialogBoxIndirectParam(IntPtr inst, IntPtr tmpl, IntPtr parent, DlgProc proc, IntPtr init);
        [DllImport("user32.dll")] public static extern bool EndDialog(IntPtr h, IntPtr result);
        [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int MessageBox(IntPtr h, string text, string caption, uint type);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetWindowText(IntPtr h, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] public static extern bool EnableWindow(IntPtr h, bool enable);
        [DllImport("user32.dll")] public static extern IntPtr GetFocus();
        [DllImport("user32.dll")] public static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] public static extern bool KillTimer(IntPtr h, IntPtr id);
        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr m, uint flags, IntPtr id, string text);
        [DllImport("user32.dll")] public static extern int TrackPopupMenu(IntPtr m, uint flags, int x, int y, int r, IntPtr h, IntPtr rect);
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int index);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFont(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32(IntPtr dc, string s, int n, out SIZE size);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextMetrics(IntPtr dc, out TEXTMETRIC tm);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(IntPtr name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint ExtractIconEx(string file, int index, out IntPtr large, out IntPtr small, uint n);
        [DllImport("comctl32.dll")] public static extern bool SetWindowSubclass(IntPtr h, SubclassProc proc, IntPtr id, IntPtr data);
        [DllImport("comctl32.dll")] public static extern IntPtr DefSubclassProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TEXTMETRIC
        {
            public int tmHeight, tmAscent, tmDescent, tmInternalLeading, tmExternalLeading, tmAveCharWidth, tmMaxCharWidth,
                tmWeight, tmOverhang, tmDigitizedAspectX, tmDigitizedAspectY;
            public char tmFirstChar, tmLastChar, tmDefaultChar, tmBreakChar;
            public byte tmItalic, tmUnderlined, tmStruckOut, tmPitchAndFamily, tmCharSet;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateDialogIndirectParam(IntPtr inst, IntPtr tmpl, IntPtr parent, DlgProc proc, IntPtr init);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);

        public static List<IntPtr> Children(IntPtr h)
        {
            var l = new List<IntPtr>();
            EnumChildWindows(h, (c, x) => { l.Add(c); return true; }, IntPtr.Zero);
            return l;
        }

        public static string ClassOf(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }

        public static string GetText(IntPtr h)
        {
            int n = GetWindowTextLength(h);
            var sb = new StringBuilder(n + 1);
            GetWindowText(h, sb, n + 1);
            return sb.ToString();
        }

        public static int Low(IntPtr w) { return (int)((long)w & 0xFFFF); }
        public static int High(IntPtr w) { return (int)(((long)w >> 16) & 0xFFFF); }

        // ---------- measuring text in dialog units ----------

        public const string FontName = "Segoe UI";
        public const int FontSize = 9;

        /// <summary>Width of a text in dialog units for the dialog font, as the dialog manager computes them.</summary>
        public sealed class Measure : IDisposable
        {
            readonly IntPtr dc, font, old;
            readonly int baseX;
            public Measure()
            {
                dc = GetDC(IntPtr.Zero);
                font = CreateFont(-(FontSize * GetDeviceCaps(dc, 90 /* LOGPIXELSY */) + 36) / 72, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 0, 0, FontName);
                old = SelectObject(dc, font);
                SIZE s;
                const string abc = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
                GetTextExtentPoint32(dc, abc, abc.Length, out s);
                baseX = (s.cx / 26 + 1) / 2;
            }
            public int Width(string text)
            {
                text = text.Replace("&", "");
                SIZE s;
                GetTextExtentPoint32(dc, text, text.Length, out s);
                return (s.cx * 4 + baseX - 1) / baseX;
            }
            public void Dispose() { SelectObject(dc, old); DeleteObject(font); ReleaseDC(IntPtr.Zero, dc); }
        }

        // ---------- read-only multiline edits behave like the rest of a dialog ----------

        static readonly SubclassProc quietEdit = QuietEdit;

        /// <summary>Tab and Esc leave the edit (a multiline edit wants them), and tabbing in
        /// does not select all the text.</summary>
        public static void MakeQuiet(IntPtr edit) { SetWindowSubclass(edit, quietEdit, (IntPtr)1, IntPtr.Zero); }

        static IntPtr QuietEdit(IntPtr h, uint msg, IntPtr w, IntPtr l, IntPtr id, IntPtr data)
        {
            IntPtr r = DefSubclassProc(h, msg, w, l);
            if (msg == WM_GETDLGCODE) r = (IntPtr)((long)r & ~(2L /* WANTTAB */ | 4L /* WANTALLKEYS */ | 8L /* HASSETSEL */));
            return r;
        }
    }

    /// <summary>A dialog template (DLGTEMPLATE) built in memory; coordinates in dialog units.</summary>
    sealed class DlgTemplate
    {
        readonly MemoryStream items = new MemoryStream();
        readonly BinaryWriter iw;
        int count;

        public DlgTemplate() { iw = new BinaryWriter(items, Encoding.Unicode); }

        static void Str(BinaryWriter w, string s) { foreach (char c in s) w.Write((ushort)c); w.Write((ushort)0); }

        public void Add(uint style, uint ex, int x, int y, int cx, int cy, int id, ushort cls, string text)
        {
            while (items.Position % 4 != 0) iw.Write((byte)0);
            iw.Write(style | W.WS_CHILD | W.WS_VISIBLE); iw.Write(ex);
            iw.Write((short)x); iw.Write((short)y); iw.Write((short)cx); iw.Write((short)cy); iw.Write((ushort)id);
            iw.Write((ushort)0xFFFF); iw.Write(cls);
            Str(iw, text ?? "");
            iw.Write((ushort)0);
            count++;
        }

        /// <summary>Allocated with AllocHGlobal; free it after the dialog has been created.</summary>
        public IntPtr Build(string title, uint style, uint ex, int cx, int cy)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms, Encoding.Unicode);
            w.Write(style | W.DS_SETFONT); w.Write(ex); w.Write((ushort)count);
            w.Write((short)0); w.Write((short)0); w.Write((short)cx); w.Write((short)cy);
            w.Write((ushort)0); w.Write((ushort)0); Str(w, title);
            w.Write((ushort)W.FontSize); Str(w, W.FontName);
            while (ms.Position % 4 != 0) w.Write((byte)0);
            w.Write(items.ToArray());
            byte[] b = ms.ToArray();
            IntPtr p = Marshal.AllocHGlobal(b.Length);
            Marshal.Copy(b, 0, p, b.Length);
            return p;
        }
    }

    // ---------- folder picker: the system IFileOpenDialog in folder mode ----------

    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCo { }

    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint c, IntPtr spec);
        void SetFileTypeIndex(uint i);
        void GetFileTypeIndex(out uint i);
        void Advise(IntPtr sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint fos);
        void GetOptions(out uint fos);
        void SetDefaultFolder(IShellItem si);
        void SetFolder(IShellItem si);
        void GetFolder(out IShellItem si);
        void GetCurrentSelection(out IShellItem si);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetResult(out IShellItem si);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attrs);
        void Compare(IShellItem other, uint hint, out int order);
    }

    static class FolderPicker
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [In] ref Guid riid, out IShellItem item);

        /// <summary>The chosen folder, or null when cancelled.</summary>
        public static string Pick(IntPtr owner, string title, string start)
        {
            var d = (IFileDialog)new FileOpenDialogCo();
            try
            {
                d.SetOptions(0x20 /* PICKFOLDERS */ | 0x40 /* FORCEFILESYSTEM */ | 0x800 /* PATHMUSTEXIST */);
                d.SetTitle(title);
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
                {
                    try
                    {
                        Guid iid = typeof(IShellItem).GUID;
                        IShellItem si;
                        SHCreateItemFromParsingName(start, IntPtr.Zero, ref iid, out si);
                        d.SetFolder(si);
                    }
                    catch { }
                }
                if (d.Show(owner) != 0) return null;
                IShellItem r;
                d.GetResult(out r);
                string path;
                r.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out path);
                return path;
            }
            finally { Marshal.ReleaseComObject(d); }
        }
    }
}
