// Nemoviz Robocopy UI -- simple accessible front end for robocopy.
// Pick source (A) and destination (B), set switches, run, get a plain-language summary.
// The window is a real Win32 dialog (Win32.cs); the run itself is in Robo.cs.
// Run with -SelfTest to copy a small temp tree without a window (use rctest.exe).
// -Culture:sr-Cyrl-RS shows the program in that language, for testing; normally it follows Windows.
// Every text the user sees goes through L.T / L.F; the key is the Croatian text (see L.cs).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

[assembly: AssemblyTitle("Nemoviz Robocopy UI")]
[assembly: AssemblyProduct("Nemoviz Robocopy UI")]
[assembly: AssemblyCompany("Nemoguća vizija")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace NemovizRobocopy
{
    static class Program
    {
        public const string Name = "Nemoviz Robocopy UI";
        public const string Repo = "gradic76/nemoviz-robocopy-ui";

        public static Version Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            string culture = null;
            bool selfTest = false, uiCheck = false;
            foreach (string a in args)
            {
                string s = a.TrimStart('-', '/');
                if (s.Equals("SelfTest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                else if (s.Equals("UiCheck", StringComparison.OrdinalIgnoreCase)) uiCheck = true;
                else if (s.StartsWith("Culture:", StringComparison.OrdinalIgnoreCase)) culture = s.Substring(8);
            }
            L.Init(culture);
            if (selfTest) return SelfTest();
            if (uiCheck) { new MainDialog().Check(); return 0; }
            new MainDialog().Run();
            return 0;
        }

        // Copies a small temp tree twice without a window: counts, progress and summary.
        static int SelfTest()
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            Console.WriteLine("language: " + L.Current);
            string root = Path.Combine(Path.GetTempPath(), "robogui-test-" + Guid.NewGuid().ToString("N"));
            string src = Path.Combine(root, "izvor šđčćž");
            string dst = Path.Combine(root, "odredište");
            Directory.CreateDirectory(Path.Combine(src, "podmapa"));
            File.WriteAllText(Path.Combine(src, "a.txt"), "a\r\n");
            File.WriteAllText(Path.Combine(src, "b.txt"), "b\r\n");
            File.WriteAllText(Path.Combine(src, "podmapa\\čćž.txt"), "c\r\n");
            var blob = new byte[200 * 1024];
            for (int i = 1; i <= 1500; i++) File.WriteAllBytes(Path.Combine(src, "podmapa\\f" + i + ".bin"), blob);
            var o = new Options { Src = src, Dst = dst, Log = false, Threads = 2 };
            foreach (int pass in new[] { 1, 2 })
            {
                var r = new Runner();
                Console.WriteLine("--- pass " + pass);
                Console.WriteLine(Runner.Preview(o));
                r.Start(o);
                r.Proc.WaitForExit();
                r.EndCount();
                Console.WriteLine("count phase total: " + r.Total);
                r.StartPhase2(o);
                var seen = new List<int>();
                while (!r.Proc.HasExited)
                {
                    Thread.Sleep(200);
                    r.ReadProgress();
                    seen.Add(r.Percent());
                }
                r.ReadProgress();
                Console.WriteLine("percent samples: " + string.Join(" ", seen.Distinct()));
                Console.WriteLine("copied lines counted: " + r.Done);
                Console.WriteLine(r.Summary(r.Proc.ExitCode));
                Runner.TryDelete(r.LogPath);
            }
            Directory.Delete(root, true);
            return 0;
        }
    }

    sealed class MainDialog
    {
        const int ID_SRC = 101, ID_SRCBTN = 102, ID_DST = 103, ID_DSTBTN = 104, ID_MODE = 105, ID_COPY = 106,
            ID_RETRY = 107, ID_WAIT = 108, ID_THREADS = 109, ID_DRY = 110, ID_Z = 111, ID_XO = 112, ID_XJ = 113,
            ID_XA = 114, ID_LOG = 115, ID_XD = 116, ID_XF = 117, ID_CMD = 118, ID_STATUS = 119,
            ID_RUN = 120, ID_STOP = 121, ID_HELP = 122, ID_EXIT = 123, NO_ID = 0xFFFF;
        const uint WM_UPDATE_RESULT = W.WM_APP + 1;
        static readonly IntPtr TIMER = (IntPtr)1;

        readonly DlgProc proc;
        IntPtr h;
        readonly Runner run = new Runner();
        Options runOpts;
        bool checking;
        string updTag, updErr;

        public MainDialog() { proc = Proc; }

        IntPtr Item(int id) { return W.GetDlgItem(h, id); }
        bool Checked(int id) { return W.SendMessage(Item(id), W.BM_GETCHECK, IntPtr.Zero, IntPtr.Zero) == (IntPtr)1; }
        void Check(int id, bool on) { W.SendMessage(Item(id), W.BM_SETCHECK, (IntPtr)(on ? 1 : 0), IntPtr.Zero); }
        int Sel(int id) { return (int)W.SendMessage(Item(id), W.CB_GETCURSEL, IntPtr.Zero, IntPtr.Zero); }
        void FocusTo(int id) { W.SendMessage(h, W.WM_NEXTDLGCTL, Item(id), (IntPtr)1); }

        int Msg(string text, uint flags = W.MB_ICONINFORMATION, string title = "Robocopy")
        {
            return W.MessageBox(h, text, title, flags);
        }

        // ---------- layout ----------

        // Everything in dialog units; label and button widths are measured from the texts of the
        // current language, so a longer translation widens its column instead of being cut off.
        IntPtr BuildTemplate()
        {
            const int M = 7, GAP = 4, EW = 240, EH = 12, ROW = EH + 2, BH = 14;
            var t = new DlgTemplate();
            string[] rowLabels =
            {
                L.T("&A, izvor:"), L.T("&B, odredište:"), L.T("Način:"), L.T("Što kopirati:"), L.T("Broj ponavljanja (/R):"),
                L.T("Pauza (/W):"), L.T("Broj niti (/MT):"), L.T("Izostavi mape (/XD), odvoji s ;"),
                L.T("Izostavi datoteke (/XF), odvoji s ;"), L.T("Naredba:"),
            };
            string[] checks =
            {
                L.T("Simulacija: probna virtualna kopija (/L)"), L.T("Nastavi kopiranje velikih datoteka (/Z)"),
                L.T("Preskoči novije datoteke na odredištu (/XO)"), L.T("Preskoči poveznice na druge mape (/XJ)"),
                L.T("Izostavi skrivene i sistemske datoteke (/XA:SH)"), L.T("Spremi zapisnik u Dokumenti\\Robocopy"),
            };
            int[] checkIds = { ID_DRY, ID_Z, ID_XO, ID_XJ, ID_XA, ID_LOG };
            string[] buttons = { L.T("&Potvrdi"), L.T("Za&ustavi"), L.T("Po&moć"), L.T("&Izlaz") };
            int[] buttonIds = { ID_RUN, ID_STOP, ID_HELP, ID_EXIT };
            string srcBtn = L.T("Odaberi i&zvor..."), dstBtn = L.T("Odaberi o&dredište...");

            int lw, bw, right; int[] cw, btw;
            using (var ms = new W.Measure())
            {
                lw = rowLabels.Max(s => ms.Width(s)) + 2;
                bw = Math.Max(50, Math.Max(ms.Width(srcBtn), ms.Width(dstBtn)) + 12);
                cw = checks.Select(s => ms.Width(s) + 16).ToArray();
                btw = buttons.Select(s => Math.Max(50, ms.Width(s) + 12)).ToArray();
            }
            int c1 = M + lw + GAP;
            right = c1 + EW + GAP + bw;
            right = Math.Max(right, M + cw.Max());
            right = Math.Max(right, M + btw.Sum() + GAP * (btw.Length - 1));

            int y = M;
            uint edit = W.WS_TABSTOP | W.ES_AUTOHSCROLL, combo = W.WS_TABSTOP | W.CBS_DROPDOWNLIST | W.WS_VSCROLL;
            t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[0]);
            t.Add(edit, W.WS_EX_CLIENTEDGE, c1, y, EW, EH, ID_SRC, W.EDIT, "");
            t.Add(W.WS_TABSTOP, 0, c1 + EW + GAP, y, bw, EH, ID_SRCBTN, W.BUTTON, srcBtn);
            y += ROW;
            t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[1]);
            t.Add(edit, W.WS_EX_CLIENTEDGE, c1, y, EW, EH, ID_DST, W.EDIT, "");
            t.Add(W.WS_TABSTOP, 0, c1 + EW + GAP, y, bw, EH, ID_DSTBTN, W.BUTTON, dstBtn);
            y += ROW;
            int[] comboIds = { ID_MODE, ID_COPY, ID_RETRY, ID_WAIT, ID_THREADS };
            for (int i = 0; i < comboIds.Length; i++)
            {
                t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[2 + i]);
                t.Add(combo, 0, c1, y, EW, 120, comboIds[i], W.COMBOBOX, "");
                y += ROW;
            }
            for (int i = 0; i < checks.Length; i++)
            {
                t.Add(W.WS_TABSTOP | W.BS_AUTOCHECKBOX, 0, M, y, cw[i], 10, checkIds[i], W.BUTTON, checks[i]);
                y += 11;
            }
            y += 2;
            t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[7]);
            t.Add(edit, W.WS_EX_CLIENTEDGE, c1, y, EW, EH, ID_XD, W.EDIT, "");
            y += ROW;
            t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[8]);
            t.Add(edit, W.WS_EX_CLIENTEDGE, c1, y, EW, EH, ID_XF, W.EDIT, "");
            y += ROW;
            t.Add(0, 0, M, y + 2, lw, 8, NO_ID, W.STATIC, rowLabels[9]);
            t.Add(W.WS_TABSTOP | W.ES_MULTILINE | W.ES_READONLY | W.ES_AUTOVSCROLL | W.WS_VSCROLL, W.WS_EX_CLIENTEDGE,
                c1, y, EW, 28, ID_CMD, W.EDIT, "");
            y += 28 + GAP;
            t.Add(W.SS_NOPREFIX, 0, M, y, right - M, 8, ID_STATUS, W.STATIC, L.T("Stanje: spremno."));
            y += 12;
            int x = right - btw.Sum() - GAP * (btw.Length - 1);
            for (int i = 0; i < buttons.Length; i++)
            {
                uint st = W.WS_TABSTOP | W.BS_PUSHBUTTON | (buttonIds[i] == ID_STOP ? W.WS_DISABLED : 0);
                t.Add(st, 0, x, y, btw[i], BH, buttonIds[i], W.BUTTON, buttons[i]);
                x += btw[i] + GAP;
            }
            y += BH + M;
            return t.Build("Robocopy", W.DS_MODALFRAME | W.DS_CENTER | W.WS_POPUP | W.WS_CAPTION | W.WS_SYSMENU | W.WS_MINIMIZEBOX,
                W.WS_EX_APPWINDOW, right + M, y);
        }

        public void Run()
        {
            IntPtr tmpl = BuildTemplate();
            try { W.DialogBoxIndirectParam(W.GetModuleHandle(IntPtr.Zero), tmpl, IntPtr.Zero, proc, IntPtr.Zero); }
            finally { Marshal.FreeHGlobal(tmpl); }
        }

        // -UiCheck: the dialog created hidden (no focus taken), its controls listed with their
        // places in pixels, and the preview after typing a source and destination.
        public void Check()
        {
            Console.OutputEncoding = Encoding.UTF8;
            IntPtr tmpl = BuildTemplate();
            IntPtr d = W.CreateDialogIndirectParam(W.GetModuleHandle(IntPtr.Zero), tmpl, IntPtr.Zero, proc, IntPtr.Zero);
            Marshal.FreeHGlobal(tmpl);
            if (d == IntPtr.Zero) { Console.WriteLine("dialog NOT created"); return; }
            W.RECT wr; W.GetWindowRect(d, out wr);
            Console.WriteLine("window " + (wr.R - wr.L) + "x" + (wr.B - wr.T) + ", title: " + W.GetText(d));
            foreach (IntPtr c in W.Children(d))
            {
                W.RECT r; W.GetWindowRect(c, out r);
                Console.WriteLine(string.Format("  {0,-9} {1,4},{2,4} {3,4}x{4,-3} {5}{6}", W.ClassOf(c), r.L - wr.L, r.T - wr.T,
                    r.R - r.L, r.B - r.T, W.GetText(c).Replace("\r\n", " | "), W.IsWindowEnabled(c) ? "" : "  [disabled]"));
            }
            W.SetWindowText(Item(ID_SRC), @"C:\Izvor");
            W.SetWindowText(Item(ID_DST), @"D:\Odredište\");
            Console.WriteLine("preview: " + W.GetText(Item(ID_CMD)));
            W.DestroyWindow(d);
        }

        void Init()
        {
            try
            {
                IntPtr big, small;
                if (W.ExtractIconEx(Process.GetCurrentProcess().MainModule.FileName, 0, out big, out small, 1) > 0)
                {
                    W.SendMessage(h, W.WM_SETICON, (IntPtr)1, big);
                    W.SendMessage(h, W.WM_SETICON, IntPtr.Zero, small);
                }
            }
            catch { }
            Fill(ID_MODE, Choices.Modes().Select(c => c.T), 0);
            Fill(ID_COPY, Choices.Copies().Select(c => c.T), 0);
            Fill(ID_RETRY, Choices.Retries, 2);
            Fill(ID_WAIT, Choices.Waits, 1);
            Fill(ID_THREADS, Choices.Threads(), 2);
            Check(ID_XJ, true);
            Check(ID_LOG, true);
            W.MakeQuiet(Item(ID_CMD));
            UpdatePreview();
        }

        void Fill(int id, IEnumerable<string> items, int sel)
        {
            IntPtr c = Item(id);
            foreach (string s in items) W.SendMessage(c, W.CB_ADDSTRING, IntPtr.Zero, s);
            W.SendMessage(c, W.CB_SETCURSEL, (IntPtr)sel, IntPtr.Zero);
        }

        Options Read()
        {
            return new Options
            {
                Src = W.GetText(Item(ID_SRC)), Dst = W.GetText(Item(ID_DST)),
                XD = W.GetText(Item(ID_XD)), XF = W.GetText(Item(ID_XF)),
                Mode = Sel(ID_MODE), Copy = Sel(ID_COPY), Retry = Sel(ID_RETRY), Wait = Sel(ID_WAIT), Threads = Sel(ID_THREADS),
                Dry = Checked(ID_DRY), Z = Checked(ID_Z), XO = Checked(ID_XO), XJ = Checked(ID_XJ), XA = Checked(ID_XA),
                Log = Checked(ID_LOG),
            };
        }

        void UpdatePreview()
        {
            W.SetWindowText(Item(ID_CMD), Runner.Preview(Read()));
        }

        void SetTitle(string state)
        {
            W.SetWindowText(h, string.IsNullOrEmpty(state) ? "Robocopy" : "Robocopy – " + state);
        }

        // ---------- messages ----------

        IntPtr Proc(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp)
        {
            switch (msg)
            {
                case W.WM_INITDIALOG:
                    h = hwnd;
                    Init();
                    return (IntPtr)1;
                case W.WM_HELP: // F1
                    ShowHelp();
                    return (IntPtr)1;
                case W.WM_TIMER:
                    OnTick();
                    return (IntPtr)1;
                case WM_UPDATE_RESULT:
                    checking = false;
                    ShowUpdateResult(updTag, updErr);
                    return (IntPtr)1;
                case W.WM_CLOSE: // close box and Alt+F4
                    TryClose();
                    return (IntPtr)1;
                case W.WM_COMMAND:
                    OnCommand(W.Low(wp), W.High(wp));
                    return (IntPtr)1;
            }
            return IntPtr.Zero;
        }

        void OnCommand(int id, int code)
        {
            switch (id)
            {
                case ID_SRC: case ID_DST: case ID_XD: case ID_XF:
                    if (code == 0x300 /* EN_CHANGE */) UpdatePreview();
                    break;
                case ID_MODE: case ID_COPY: case ID_RETRY: case ID_WAIT: case ID_THREADS:
                    if (code == 1 /* CBN_SELCHANGE */) UpdatePreview();
                    break;
                case ID_DRY: case ID_Z: case ID_XO: case ID_XJ: case ID_XA:
                    if (code == 0 /* BN_CLICKED */) UpdatePreview();
                    break;
                case ID_SRCBTN: Browse(ID_SRC, L.T("Odaberi izvornu mapu")); break;
                case ID_DSTBTN: Browse(ID_DST, L.T("Odaberi odredišnu mapu")); break;
                case ID_RUN: OnRun(); break;
                case ID_STOP: if (run.Running) ConfirmStop(); break;
                case ID_HELP: HelpMenu(); break;
                case ID_EXIT: TryClose(); break;
                // IDOK (Enter) and IDCANCEL (Esc) do nothing: Esc does not close (author, 2026-12-13).
            }
        }

        void Browse(int editId, string title)
        {
            string cur = W.GetText(Item(editId)).Trim().Trim('"');
            string p = null;
            try { p = FolderPicker.Pick(h, title, cur); } catch { }
            if (p != null) W.SetWindowText(Item(editId), p);
        }

        void TryClose()
        {
            if (run.Running && !ConfirmStop()) return;
            W.KillTimer(h, TIMER);
            W.EndDialog(h, IntPtr.Zero);
        }

        void HelpMenu()
        {
            IntPtr m = W.CreatePopupMenu();
            W.AppendMenu(m, 0, (IntPtr)1, L.T("&Pomoć") + "\tF1");
            W.AppendMenu(m, 0, (IntPtr)2, L.T("Provjeri &ažuriranja"));
            W.AppendMenu(m, 0, (IntPtr)3, L.T("Što je &novo"));
            W.AppendMenu(m, 0, (IntPtr)4, L.T("&O programu"));
            W.RECT r;
            W.GetWindowRect(Item(ID_HELP), out r);
            // The posted Down arrow highlights the first item, as when a menu bar menu opens.
            W.PostMessage(h, W.WM_KEYDOWN, (IntPtr)0x28, IntPtr.Zero);
            int cmd = W.TrackPopupMenu(m, 0x0100 /* TPM_RETURNCMD */, r.L, r.B, 0, h, IntPtr.Zero);
            W.DestroyMenu(m);
            if (cmd == 1) ShowHelp();
            else if (cmd == 2) CheckUpdates();
            else if (cmd == 3) TextDialog.Show(h, L.T("Što je novo"), WhatsNew());
            else if (cmd == 4) ShowAbout();
        }

        // ---------- running ----------

        bool TestInput(Options o)
        {
            string src = o.Src.Trim().Trim('"');
            string dst = o.Dst.Trim().Trim('"');
            if (src.Length == 0 || !Directory.Exists(src))
            {
                Msg(L.T("Izvorna mapa ne postoji."), W.MB_ICONWARNING);
                FocusTo(ID_SRC);
                return false;
            }
            if (dst.Length == 0)
            {
                Msg(L.T("Upišite ili odaberite odredište."), W.MB_ICONWARNING);
                FocusTo(ID_DST);
                return false;
            }
            string fs, fd;
            try
            {
                fs = Path.GetFullPath(src).TrimEnd('\\');
                fd = Path.GetFullPath(dst).TrimEnd('\\');
            }
            catch (Exception)
            {
                Msg(L.T("Putanja odredišta nije ispravna."), W.MB_ICONWARNING);
                FocusTo(ID_DST);
                return false;
            }
            if (string.Equals(fs, fd, StringComparison.OrdinalIgnoreCase))
            {
                Msg(L.T("Izvor i odredište su ista mapa."), W.MB_ICONWARNING);
                return false;
            }
            if (fd.StartsWith(fs + "\\", StringComparison.OrdinalIgnoreCase))
            {
                Msg(L.T("Odredište ne smije biti unutar izvora."), W.MB_ICONWARNING);
                return false;
            }
            if (!o.Dry)
            {
                string d = Choices.Modes()[o.Mode].D;
                string q = null;
                if (d == "mir") q = L.T("Zrcaljenje briše na odredištu sve čega nema u izvoru:") + "\n" + fd + "\n\n" + L.T("Nastaviti?");
                if (d == "move") q = L.T("Premještanje briše datoteke iz izvora nakon kopiranja:") + "\n" + fs + "\n\n" + L.T("Nastaviti?");
                if (q != null && Msg(q, W.MB_YESNO | W.MB_ICONWARNING | W.MB_DEFBUTTON2) != W.IDYES) return false;
            }
            return true;
        }

        void OnRun()
        {
            if (run.Running) { Msg(L.T("Kopiranje je već u tijeku.")); return; }
            var o = Read();
            if (!TestInput(o)) return;
            try
            {
                runOpts = o;
                run.Start(o);
                SetTitle(o.Dry ? L.T("Simulacija") : L.T("Brojanje"));
                SetRunning(true);
                W.SetTimer(h, TIMER, 500, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Msg(L.F("Robocopy se nije pokrenuo: {0}", ex.Message), W.MB_ICONERROR);
            }
        }

        void SetRunning(bool running)
        {
            if (running)
            {
                W.EnableWindow(Item(ID_STOP), true);
                W.SetWindowText(Item(ID_STATUS), L.T("Stanje: kopiranje u tijeku."));
            }
            else
            {
                // A disabled control keeps no focus; move it first, to a known place.
                if (W.GetFocus() == Item(ID_STOP)) FocusTo(ID_RUN);
                W.EnableWindow(Item(ID_STOP), false);
                W.SetWindowText(Item(ID_STATUS), L.T("Stanje: završeno."));
            }
        }

        void OnTick()
        {
            if (run.Proc == null) return;
            if (run.Phase == "copy" && !run.DryRun)
            {
                run.ReadProgress();
                SetTitle(L.F("Kopiranje {0}%", run.Percent()));
            }
            if (!run.Proc.HasExited) return;
            int code = run.Proc.ExitCode;
            run.Proc = null;
            if (run.Phase == "count" && !run.Stopped)
            {
                run.EndCount();
                try { run.StartPhase2(runOpts); SetTitle(L.F("Kopiranje {0}%", 0)); }
                catch { run.Stopped = true; }
                if (run.Proc != null) return;
            }
            W.KillTimer(h, TIMER);
            SetRunning(false);
            SetTitle("");
            if (run.Phase == "count")
            {
                Runner.TryDelete(run.CountLog);
                Msg(L.T("Kopiranje je zaustavljeno prije početka."));
                return;
            }
            string text = run.Summary(code) + "\n\n" + L.T("Otvoriti zapisnik?");
            uint icon = code >= 8 && !run.Stopped ? W.MB_ICONWARNING : W.MB_ICONINFORMATION;
            if (Msg(text, W.MB_YESNO | icon | W.MB_DEFBUTTON2) == W.IDYES)
            {
                try { Process.Start("notepad.exe", "\"" + run.LogPath + "\""); } catch { }
            }
        }

        bool ConfirmStop()
        {
            if (Msg(L.T("Zaustaviti kopiranje? Datoteka koja se upravo kopira ostat će nedovršena."),
                W.MB_YESNO | W.MB_ICONQUESTION | W.MB_DEFBUTTON2) == W.IDYES)
            {
                run.Stopped = true;
                try { run.Proc.Kill(); } catch { }
                return true;
            }
            return false;
        }

        // ---------- help menu ----------

        static string[] HelpText()
        {
            return new[]
            {
                L.T("F1 otvara ovu pomoć, Esc je zatvara."),
                "",
                L.T("A, izvor: mapa iz koje se kopira."),
                L.T("B, odredište: mapa u koju se kopira. Ako ne postoji, bit će stvorena."),
                "",
                L.T("Način:"),
                L.T("- Kopiraj s podmapama: cijelo stablo mapa, i prazne mape. Na odredištu se ništa ne briše."),
                L.T("- Kopiraj samo glavnu mapu: samo datoteke iz izvora, bez podmapa."),
                L.T("- Zrcali: odredište postaje točna kopija izvora. Što na odredištu nema u izvoru, briše se."),
                L.T("- Premjesti: kopira cijelo stablo, a zatim briše izvor."),
                "",
                L.T("Što kopirati: uz sadržaj se uvijek prenose atributi i vremena izmjene. Dozvole su korisne pri selidbi unutar istog računala. Vlasnika može postaviti samo administrator."),
                "",
                L.T("Broj ponavljanja: koliko puta ponovno pokušati kad datoteka ne uspije, na primjer jer je zaključana."),
                L.T("Pauza: koliko čekati između pokušaja."),
                L.T("Broj niti: koliko datoteka kopirati istodobno. Ubrzava kopiranje mnogo malih datoteka, a kod nekoliko velikih nema razlike."),
                "",
                L.T("Simulacija: ništa ne kopira ni briše, samo javi što bi napravio. Dobro je prije zrcaljenja."),
                L.T("Nastavi kopiranje velikih datoteka: ako se kopiranje prekine usred velike datoteke, nastavlja od mjesta prekida. Malo je sporije, pa je korisno uglavnom preko mreže."),
                L.T("Preskoči novije datoteke na odredištu: ne prepisuje datoteku ako je ona na odredištu novija nego u izvoru."),
                L.T("Preskoči poveznice na druge mape: neke mape su samo poveznice na drugo mjesto, na primjer stare mape u korisničkom profilu. Bez ove kvačice Robocopy bi ih kopirao kao prave mape, ponekad i u beskonačnoj petlji. Ostavite uključeno."),
                L.T("Izostavi skrivene i sistemske: preskače datoteke s tim atributima, na primjer desktop.ini i Thumbs.db."),
                L.T("Spremi zapisnik: zapisnik ide u Dokumenti\\Robocopy, s datumom i vremenom u imenu. Bez kvačice ide u privremenu mapu Windowsa."),
                "",
                L.T("Izostavi mape: imena mapa ili pune putanje, odvojene točkom-zarezom. Samo ime izostavlja svaku mapu tog imena, na bilo kojoj dubini. Primjer: node_modules; .git; D:\\Izvor\\Stari"),
                L.T("Izostavi datoteke: imena datoteka ili zamjenski znakovi, odvojeni točkom-zarezom. Primjer: *.tmp; *.bak; Thumbs.db"),
                L.T("Zamjenski znakovi * i ? rade i za mape."),
                "",
                L.T("Naredba: naredba koja će se pokrenuti, za provjeru. Može se kopirati."),
                L.T("Potvrdi: pokreće kopiranje. Zrcaljenje i premještanje prije toga traže potvrdu."),
                L.T("Zaustavi: prekida kopiranje koje je u tijeku. Dok se ništa ne kopira, nije dostupno."),
                L.T("Pomoć: izbornik s ovom pomoći, provjerom ažuriranja, popisom novosti i podacima o programu."),
                L.T("Izlaz: zatvara program. Ako kopiranje traje, prije toga pita treba li ga zaustaviti."),
                L.T("Na kraju se javlja sažetak, uz ponudu da se otvori zapisnik."),
            };
        }

        // What's New: newest version first. Release notes on GitHub follow the same text.
        static string[] WhatsNew()
        {
            return new[]
            {
                L.F("Inačica {0}", "1.0.0"),
                L.T("- Prvo izdanje."),
                L.T("- Kopiranje, zrcaljenje i premještanje mapa, uz pregled naredbe i sažetak na kraju."),
                L.T("- Simulacija pokazuje što bi se dogodilo, a ništa ne mijenja."),
                L.T("- Napredak kopiranja vidi se u naslovu prozora."),
                L.T("- Sučelje na hrvatskom, engleskom i srpskom, latinicom i ćirilicom, prema jeziku Windowsa."),
            };
        }

        void ShowHelp()
        {
            TextDialog.Show(h, L.T("Robocopy, pomoć"), HelpText());
        }

        void ShowAbout()
        {
            string text = Program.Name + " " + Program.Version + "\n\n"
                + L.T("Pristupačno sučelje za Windowsov robocopy.") + "\n\n"
                + L.T("Dizajn i projekt: Nemoguća vizija") + "\n"
                + L.T("Kodiranje: Claude (Anthropic)") + "\n\n"
                + L.T("Slobodni softver pod licencom GNU General Public License, inačica 3.") + "\n"
                + "nemoviz.org";
            Msg(text, W.MB_ICONINFORMATION, L.T("O programu"));
        }

        // Asks GitHub for the latest release off the UI thread; the answer comes back as a message.
        void CheckUpdates()
        {
            if (checking) return;
            checking = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string tag = null, err = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var rq = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Program.Repo + "/releases/latest");
                    rq.UserAgent = "Nemoviz-Robocopy-UI";
                    rq.Accept = "application/vnd.github+json";
                    rq.Timeout = 15000;
                    using (var rs = rq.GetResponse())
                    using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    {
                        var m = Regex.Match(sr.ReadToEnd(), "\"tag_name\"\\s*:\\s*\"([^\"]*)\"");
                        tag = m.Success ? m.Groups[1].Value : "";
                    }
                }
                catch (WebException ex)
                {
                    var r = ex.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotFound) tag = "";
                    else err = ex.Message;
                }
                catch (Exception ex) { err = ex.Message; }
                updTag = tag;
                updErr = err;
                W.PostMessage(h, WM_UPDATE_RESULT, IntPtr.Zero, IntPtr.Zero);
            });
        }

        void ShowUpdateResult(string tag, string err)
        {
            string title = L.T("Provjera ažuriranja");
            if (err != null)
            {
                Msg(L.F("Provjera ažuriranja nije uspjela: {0}", err), W.MB_ICONWARNING, title);
                return;
            }
            Version latest;
            if (string.IsNullOrEmpty(tag) || !Version.TryParse(tag.TrimStart('v', 'V'), out latest))
            {
                Msg(L.T("Još nema objavljenih izdanja."), W.MB_ICONINFORMATION, title);
                return;
            }
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (latest <= Program.Version)
            {
                Msg(L.F("Imate najnoviju inačicu, {0}.", Program.Version), W.MB_ICONINFORMATION, title);
                return;
            }
            string q = L.F("Dostupna je nova inačica {0}. Vi imate {1}.", latest, Program.Version) + "\n\n" + L.T("Otvoriti stranicu za preuzimanje?");
            if (Msg(q, W.MB_YESNO | W.MB_ICONINFORMATION, title) == W.IDYES)
            {
                try { Process.Start("https://github.com/" + Program.Repo + "/releases/latest"); } catch { }
            }
        }
    }

    /// <summary>A modal dialog with a read-only text and Zatvori; Esc closes it.</summary>
    sealed class TextDialog
    {
        const int ID_TEXT = 201, ID_TITLE = 200;
        readonly DlgProc proc;
        readonly string text;

        TextDialog(string text) { this.text = text; proc = Proc; }

        public static void Show(IntPtr owner, string title, string[] lines)
        {
            var d = new TextDialog(string.Join("\r\n", lines));
            var t = new DlgTemplate();
            string close = L.T("Zatvori");
            int cw;
            using (var ms = new W.Measure()) cw = Math.Max(50, ms.Width(close) + 12);
            // The label names the text field for the screen reader.
            t.Add(W.SS_NOPREFIX, 0, 7, 7, 306, 8, ID_TITLE, W.STATIC, title);
            t.Add(W.WS_TABSTOP | W.ES_MULTILINE | W.ES_READONLY | W.ES_AUTOVSCROLL | W.WS_VSCROLL, W.WS_EX_CLIENTEDGE,
                7, 18, 306, 212, ID_TEXT, W.EDIT, "");
            t.Add(W.WS_TABSTOP | W.BS_PUSHBUTTON, 0, 313 - cw, 236, cw, 14, W.IDCANCEL, W.BUTTON, close);
            IntPtr tmpl = t.Build(title, W.DS_MODALFRAME | W.DS_CENTER | W.WS_POPUP | W.WS_CAPTION | W.WS_SYSMENU, 0, 320, 257);
            try { W.DialogBoxIndirectParam(W.GetModuleHandle(IntPtr.Zero), tmpl, owner, d.proc, IntPtr.Zero); }
            finally { Marshal.FreeHGlobal(tmpl); }
        }

        IntPtr Proc(IntPtr h, uint msg, IntPtr wp, IntPtr lp)
        {
            switch (msg)
            {
                case W.WM_INITDIALOG:
                    IntPtr e = W.GetDlgItem(h, ID_TEXT);
                    W.MakeQuiet(e);
                    W.SetWindowText(e, text);
                    W.SendMessage(e, W.EM_SETSEL, IntPtr.Zero, IntPtr.Zero);
                    return (IntPtr)1; // focus goes to the text, the first tab stop
                case W.WM_CLOSE:
                    W.EndDialog(h, IntPtr.Zero);
                    return (IntPtr)1;
                case W.WM_COMMAND:
                    if (W.Low(wp) == W.IDCANCEL) W.EndDialog(h, IntPtr.Zero);
                    return (IntPtr)1;
            }
            return IntPtr.Zero;
        }
    }
}
