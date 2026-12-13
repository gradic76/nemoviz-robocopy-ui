// Nemoviz Robocopy UI -- simple accessible front end for robocopy.
// Pick source (A) and destination (B), set switches, run, get a plain-language summary.
// Run with -SelfTest to copy a small temp tree without showing the window (use rctest.exe).
// -Culture:sr-Cyrl-RS shows the program in that language, for testing; normally it follows Windows.
// Ported 1:1 from the PowerShell version (Robocopy.cmd, 2026-11-30).
// Every text the user sees goes through L.T / L.F; the key is the Croatian text (see L.cs).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string culture = null;
            bool selfTest = false;
            foreach (string a in args)
            {
                string s = a.TrimStart('-', '/');
                if (s.Equals("SelfTest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                else if (s.StartsWith("Culture:", StringComparison.OrdinalIgnoreCase)) culture = s.Substring(8);
            }
            L.Init(culture);
            var form = new MainForm();
            if (selfTest) return form.SelfTest();
            Application.Run(form);
            return 0;
        }
    }

    sealed class Choice
    {
        public readonly string T, A, D;
        public Choice(string t, string a, string d = null) { T = t; A = a; D = d; }
    }

    sealed class MainForm : Form
    {
        static Choice[] Modes;
        static Choice[] Copies;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        static readonly Regex FileLineRx = new Regex(@"^\s*(New File|Newer|Older|Changed|Tweaked)\s", RegexOptions.IgnoreCase);

        readonly TableLayoutPanel t;
        int tab;
        int row = -1;

        readonly TextBox tbSrc, tbDst, tbXD, tbXF, tbCmd;
        readonly ComboBox cbMode, cbCopy, cbRetry, cbWait, cbThreads;
        readonly CheckBox chkDry, chkZ, chkXO, chkXJ, chkXA, chkLog;
        readonly Label lbStatus;
        readonly Button btnOk, btnStop, btnHelp, btnExit;
        readonly ContextMenu helpMenu;
        readonly System.Windows.Forms.Timer timer;

        Process proc;
        string logPath, countLog, phase, partial = "";
        bool stopped, dryRun, checking;
        long total, done, readPos;

        // ---------- layout helpers ----------

        public MainForm()
        {
            Modes = new[]
            {
                new Choice(L.T("Kopiraj s podmapama, i praznima (/E)"), "/E"),
                new Choice(L.T("Kopiraj samo glavnu mapu, bez podmapa"), ""),
                new Choice(L.T("Zrcali: kopiraj i obriši višak na odredištu (/MIR)"), "/MIR", "mir"),
                new Choice(L.T("Premjesti: kopiraj s podmapama pa obriši izvor (/E /MOVE)"), "/E /MOVE", "move"),
            };
            Copies = new[]
            {
                new Choice(L.T("Sadržaj, atribute i vremena (/COPY:DAT)"), "/COPY:DAT"),
                new Choice(L.T("Uz to i dozvole (/COPY:DATS)"), "/COPY:DATS"),
                new Choice(L.T("Uz to dozvole i vlasnika, traži administratora (/COPY:DATSO)"), "/COPY:DATSO"),
            };

            // Auto scaling to the screen DPI runs when layout resumes, as in designer code.
            SuspendLayout();
            Text = "Robocopy";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            t = new TableLayoutPanel();
            t.ColumnCount = 3;
            for (int i = 0; i < 3; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.Padding = new Padding(10);
            t.Location = new Point(0, 0);
            Controls.Add(t);

            // ---------- controls ----------

            tbSrc = AddPathRow(L.T("&A, izvor:"), L.T("Izvor"), L.T("Odaberi i&zvor..."), L.T("Odaberi izvornu mapu"));
            tbDst = AddPathRow(L.T("&B, odredište:"), L.T("Odredište"), L.T("Odaberi o&dredište..."), L.T("Odaberi odredišnu mapu"));

            cbMode = AddComboRow(L.T("Način:"), L.T("Način"), Modes.Select(m => m.T), 0);
            cbCopy = AddComboRow(L.T("Što kopirati:"), L.T("Što kopirati"), Copies.Select(c => c.T), 0);
            cbRetry = AddComboRow(L.T("Broj ponavljanja (/R):"), L.T("Broj ponavljanja"), new[] { "0", "1", "2", "3", "5", "10" }, 2);
            cbWait = AddComboRow(L.T("Pauza (/W):"), L.T("Pauza"), new[] { "1 s", "5 s", "10 s", "30 s" }, 1);
            cbThreads = AddComboRow(L.T("Broj niti (/MT):"), L.T("Broj niti"), new[] { L.T("Jedna"), "4", "8", "16", "32" }, 2);

            chkDry = AddCheck(L.T("Simulacija: probna virtualna kopija (/L)"), false);
            chkZ = AddCheck(L.T("Nastavi kopiranje velikih datoteka (/Z)"), false);
            chkXO = AddCheck(L.T("Preskoči novije datoteke na odredištu (/XO)"), false);
            chkXJ = AddCheck(L.T("Preskoči poveznice na druge mape (/XJ)"), true);
            chkXA = AddCheck(L.T("Izostavi skrivene i sistemske datoteke (/XA:SH)"), false);
            chkLog = AddCheck(L.T("Spremi zapisnik u Dokumenti\\Robocopy"), true);

            tbXD = AddTextRow(L.T("Izostavi mape (/XD), odvoji s ;"), L.T("Izostavi mape"));
            tbXF = AddTextRow(L.T("Izostavi datoteke (/XF), odvoji s ;"), L.T("Izostavi datoteke"));

            AddRow();
            Put(NewLabel(L.T("Naredba:")), 0);
            tbCmd = new TextBox();
            tbCmd.Multiline = true;
            tbCmd.ReadOnly = true;
            tbCmd.WordWrap = true;
            tbCmd.ScrollBars = ScrollBars.Vertical;
            tbCmd.Width = 420;
            tbCmd.Height = 70;
            tbCmd.AccessibleName = L.T("Naredba");
            Put(tbCmd, 1, 2);

            AddRow();
            lbStatus = new Label();
            lbStatus.AutoSize = true;
            lbStatus.Text = L.T("Stanje: spremno.");
            lbStatus.Margin = new Padding(3, 8, 3, 3);
            Put(lbStatus, 0, 3);

            // Buttons: Potvrdi, Zaustavi, Pomoć (a menu), Izlaz. Esc closes nothing (author,
            // 2026-12-13); Zaustavi is available only while copying.
            AddRow();
            var flow = new FlowLayoutPanel();
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.AutoSize = true;
            flow.Anchor = AnchorStyles.Right;
            btnOk = new Button { Text = L.T("&Potvrdi"), AutoSize = true, FlatStyle = FlatStyle.System };
            btnStop = new Button { Text = L.T("Za&ustavi"), AutoSize = true, FlatStyle = FlatStyle.System, Enabled = false };
            btnHelp = new Button { Text = L.T("Po&moć"), AutoSize = true, FlatStyle = FlatStyle.System, AccessibleRole = AccessibleRole.ButtonMenu };
            btnExit = new Button { Text = L.T("&Izlaz"), AutoSize = true, FlatStyle = FlatStyle.System };
            flow.Controls.Add(btnExit);
            flow.Controls.Add(btnHelp);
            flow.Controls.Add(btnStop);
            flow.Controls.Add(btnOk);
            btnOk.TabIndex = 0;
            btnStop.TabIndex = 1;
            btnHelp.TabIndex = 2;
            btnExit.TabIndex = 3;
            Put(flow, 0, 3);

            // A native Windows popup menu, not a ToolStrip: with ToolStrip JAWS read neither the
            // underlined letters nor F1 (author, 2026-12-13). The posted Down arrow highlights the
            // first item, as when a menu bar menu opens.
            helpMenu = new ContextMenu();
            helpMenu.MenuItems.Add(L.T("&Pomoć") + "\tF1", (s, e) => ShowHelp());
            helpMenu.MenuItems.Add(L.T("Provjeri &ažuriranja"), (s, e) => CheckUpdates());
            helpMenu.MenuItems.Add(L.T("Što je &novo"), (s, e) => ShowText(L.T("Što je novo"), WhatsNew()));
            helpMenu.MenuItems.Add(L.T("&O programu"), (s, e) => ShowAbout());
            helpMenu.Popup += (s, e) => PostMessage(btnHelp.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)0x28 /* VK_DOWN */, IntPtr.Zero);

            foreach (var c in new[] { tbSrc, tbDst, tbXD, tbXF }) c.TextChanged += (s, e) => UpdatePreview();
            foreach (var c in new[] { cbMode, cbCopy, cbRetry, cbWait, cbThreads }) c.SelectedIndexChanged += (s, e) => UpdatePreview();
            foreach (var c in new[] { chkDry, chkZ, chkXO, chkXJ, chkXA }) c.CheckedChanged += (s, e) => UpdatePreview();
            UpdatePreview();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 500;
            timer.Tick += (s, e) => OnTick();

            btnOk.Click += (s, e) => OnOk();
            btnStop.Click += (s, e) => { if (TestRunning()) ConfirmStop(); };
            btnHelp.Click += (s, e) => helpMenu.Show(btnHelp, new Point(0, btnHelp.Height));
            btnExit.Click += (s, e) => Close();
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F1) { e.Handled = true; ShowHelp(); }
            };
            FormClosing += (s, e) =>
            {
                if (TestRunning() && !ConfirmStop()) e.Cancel = true;
            };
            ResumeLayout(false);
            PerformLayout();
        }

        void AddRow()
        {
            row = t.RowCount;
            t.RowCount = t.RowCount + 1;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        void Put(Control ctl, int col, int span = 1)
        {
            ctl.TabIndex = tab;
            tab++;
            t.Controls.Add(ctl, col, row);
            if (span > 1) t.SetColumnSpan(ctl, span);
        }

        static Label NewLabel(string text)
        {
            return new Label
            {
                Text = text,
                FlatStyle = FlatStyle.System,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 6, 8, 3),
            };
        }

        TextBox AddPathRow(string labelText, string name, string buttonText, string dialogText)
        {
            AddRow();
            Put(NewLabel(labelText), 0);
            var tb = new TextBox { Width = 420, AccessibleName = name };
            Put(tb, 1);
            var b = new Button { Text = buttonText, AutoSize = true, FlatStyle = FlatStyle.System };
            b.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog())
                {
                    d.Description = dialogText;
                    string cur = tb.Text.Trim().Trim('"');
                    if (cur.Length > 0 && Directory.Exists(cur)) d.SelectedPath = cur;
                    if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.SelectedPath;
                }
            };
            Put(b, 2);
            return tb;
        }

        ComboBox AddComboRow(string labelText, string name, IEnumerable<string> items, int def)
        {
            AddRow();
            Put(NewLabel(labelText), 0);
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420, AccessibleName = name };
            foreach (var i in items) c.Items.Add(i);
            c.SelectedIndex = def;
            Put(c, 1, 2);
            return c;
        }

        CheckBox AddCheck(string text, bool isChecked)
        {
            AddRow();
            var c = new CheckBox { Text = text, AutoSize = true, FlatStyle = FlatStyle.System, Checked = isChecked };
            Put(c, 0, 3);
            return c;
        }

        TextBox AddTextRow(string labelText, string name)
        {
            AddRow();
            Put(NewLabel(labelText), 0);
            var tb = new TextBox { Width = 420, AccessibleName = name };
            Put(tb, 1, 2);
            return tb;
        }

        // ---------- command building ----------

        static string QuotePath(string p)
        {
            p = p.Trim().Trim('"');
            if (p.EndsWith("\\")) p += ".";
            return "\"" + p + "\"";
        }

        static string QuoteItem(string p)
        {
            return "\"" + p.Trim().Trim('"').TrimEnd('\\') + "\"";
        }

        static List<string> SplitList(string s)
        {
            return s.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        List<string> GetArgList()
        {
            var a = new List<string>();
            a.Add(QuotePath(tbSrc.Text));
            a.Add(QuotePath(tbDst.Text));
            string m = Modes[cbMode.SelectedIndex].A;
            if (m.Length > 0) a.AddRange(m.Split(' '));
            a.Add(Copies[cbCopy.SelectedIndex].A);
            a.Add("/DCOPY:DAT");
            a.Add("/R:" + cbRetry.SelectedItem);
            a.Add("/W:" + Regex.Replace((string)cbWait.SelectedItem, @"\D", ""));
            if (cbThreads.SelectedIndex > 0) a.Add("/MT:" + cbThreads.SelectedItem);
            if (chkDry.Checked) a.Add("/L");
            if (chkZ.Checked) a.Add("/Z");
            if (chkXO.Checked) a.Add("/XO");
            if (chkXJ.Checked) a.Add("/XJ");
            if (chkXA.Checked) a.Add("/XA:SH");
            var xd = SplitList(tbXD.Text);
            if (xd.Count > 0) { a.Add("/XD"); foreach (var i in xd) a.Add(QuoteItem(i)); }
            var xf = SplitList(tbXF.Text);
            if (xf.Count > 0) { a.Add("/XF"); foreach (var i in xf) a.Add(QuoteItem(i)); }
            a.Add("/NP");
            return a;
        }

        void UpdatePreview()
        {
            tbCmd.Text = "robocopy " + string.Join(" ", GetArgList()) + " /UNILOG:<" + L.T("zapisnik") + ">";
        }

        // ---------- running ----------

        DialogResult ShowMsg(string text, MessageBoxButtons buttons = MessageBoxButtons.OK,
            MessageBoxIcon icon = MessageBoxIcon.Information, MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1,
            string title = "Robocopy")
        {
            return MessageBox.Show(this, text, title, buttons, icon, def);
        }

        bool TestInput()
        {
            string src = tbSrc.Text.Trim().Trim('"');
            string dst = tbDst.Text.Trim().Trim('"');
            if (src.Length == 0 || !Directory.Exists(src))
            {
                ShowMsg(L.T("Izvorna mapa ne postoji."), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbSrc.Focus();
                return false;
            }
            if (dst.Length == 0)
            {
                ShowMsg(L.T("Upišite ili odaberite odredište."), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbDst.Focus();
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
                // The PowerShell version silently aborted here; a message is better than nothing.
                ShowMsg(L.T("Putanja odredišta nije ispravna."), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbDst.Focus();
                return false;
            }
            if (string.Equals(fs, fd, StringComparison.OrdinalIgnoreCase))
            {
                ShowMsg(L.T("Izvor i odredište su ista mapa."), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (fd.StartsWith(fs + "\\", StringComparison.OrdinalIgnoreCase))
            {
                ShowMsg(L.T("Odredište ne smije biti unutar izvora."), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!chkDry.Checked)
            {
                string d = Modes[cbMode.SelectedIndex].D;
                string q = null;
                if (d == "mir") q = L.T("Zrcaljenje briše na odredištu sve čega nema u izvoru:") + "\n" + fd + "\n\n" + L.T("Nastaviti?");
                if (d == "move") q = L.T("Premještanje briše datoteke iz izvora nakon kopiranja:") + "\n" + fs + "\n\n" + L.T("Nastaviti?");
                if (q != null && ShowMsg(q, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return false;
            }
            return true;
        }

        void SetTitle(string state)
        {
            Text = string.IsNullOrEmpty(state) ? "Robocopy" : "Robocopy – " + state;
        }

        Process StartRobo(string extra, string log)
        {
            var list = GetArgList();
            if (!string.IsNullOrEmpty(extra)) list.Add(extra);
            list.Add("/UNILOG:\"" + log + "\"");
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\robocopy.exe"),
                Arguments = string.Join(" ", list),
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            return Process.Start(psi);
        }

        // Phase 1 (count): a quiet /L run that tells how many files will be copied.
        // Phase 2 (copy): the real run; progress = copied file lines in its log / count.
        // A dry run requested by the user skips phase 1.
        void StartCopy()
        {
            string logDir = Path.GetTempPath();
            if (chkLog.Checked) logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Robocopy");
            Directory.CreateDirectory(logDir);
            logPath = Path.Combine(logDir, "robocopy-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".log");
            stopped = false;
            dryRun = chkDry.Checked;
            total = 0;
            done = 0;
            readPos = 0;
            partial = "";
            if (dryRun)
            {
                StartPhase2();
            }
            else
            {
                phase = "count";
                countLog = Path.Combine(Path.GetTempPath(), "robocopy-count-" + Guid.NewGuid().ToString("N") + ".log");
                SetTitle(L.T("Brojanje"));
                proc = StartRobo("/L", countLog);
            }
        }

        void StartPhase2()
        {
            phase = "copy";
            SetTitle(dryRun ? L.T("Simulacija") : L.F("Kopiranje {0}%", 0));
            proc = StartRobo("", logPath);
        }

        void EndCount()
        {
            var f = GetFileCounts(countLog);
            if (f != null) total = f[1];
            TryDelete(countLog);
        }

        static void TryDelete(string path)
        {
            try { if (path != null) File.Delete(path); } catch { }
        }

        // Reads only the part of the growing UTF-16 log added since the last call.
        void ReadProgress()
        {
            FileStream fs;
            try { fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); }
            catch { return; }
            using (fs)
            {
                long n = fs.Length - readPos;
                if (n < 2) return;
                n = Math.Min(n, 8L * 1024 * 1024);
                n -= n % 2;
                var buf = new byte[n];
                fs.Position = readPos;
                int r = fs.Read(buf, 0, (int)n);
                r -= r % 2;
                readPos += r;
                string[] lines = (partial + Encoding.Unicode.GetString(buf, 0, r)).Split('\n');
                partial = lines[lines.Length - 1];
                for (int i = 0; i < lines.Length - 1; i++)
                    if (FileLineRx.IsMatch(lines[i])) done++;
            }
        }

        int GetPercent()
        {
            if (total <= 0) return 0;
            return (int)Math.Min(99, Math.Floor(100.0 * done / total));
        }

        static long[] GetFileCounts(string path, string kind = "Files")
        {
            long[] res = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var rx = new Regex(@"^\s*" + kind + @"\s*:\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)", RegexOptions.IgnoreCase);
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.Unicode))
                {
                    string l;
                    while ((l = sr.ReadLine()) != null)
                    {
                        var m = rx.Match(l);
                        if (m.Success) res = Enumerable.Range(1, 6).Select(i => long.Parse(m.Groups[i].Value)).ToArray();
                    }
                }
            }
            catch { }
            return res;
        }

        string GetSummary(int code)
        {
            var files = GetFileCounts(logPath, "Files");
            var dirs = GetFileCounts(logPath, "Dirs");
            var s = new List<string>();
            if (stopped) s.Add(L.T("Kopiranje je zaustavljeno."));
            else if (dryRun) s.Add(L.T("Simulacija je gotova, ništa nije promijenjeno. Brojevi pokazuju što bi se dogodilo."));
            else s.Add(L.T("Kopiranje je gotovo."));
            if (!stopped)
            {
                if (files != null) s.Add(L.F("Datoteke: ukupno {0}, kopirano {1}, preskočeno {2}, neuspjelo {3}, višak na odredištu {4}.", files[0], files[1], files[2], files[4], files[5]));
                if (dirs != null) s.Add(L.F("Mape: ukupno {0}, kopirano {1}, neuspjelo {2}.", dirs[0], dirs[1], dirs[4]));
                if (code >= 16) s.Add(L.T("Ozbiljna greška: Robocopy nije mogao raditi, vjerojatno zbog putanje ili dozvola."));
                else if ((code & 8) != 0) s.Add(L.T("Neke datoteke ili mape nisu kopirane."));
                else if ((code & 4) != 0) s.Add(L.T("Neke datoteke ili mape se ne podudaraju."));
                else s.Add(L.T("Bez grešaka."));
                s.Add(L.F("Izlazni kod: {0}.", code));
            }
            return string.Join("\n", s);
        }

        void SetRunning(bool running)
        {
            if (running)
            {
                btnStop.Enabled = true;
                lbStatus.Text = L.T("Stanje: kopiranje u tijeku.");
            }
            else
            {
                // A disabled button loses focus to the next control; move it first, to a known place.
                if (btnStop.Focused) btnOk.Focus();
                btnStop.Enabled = false;
                lbStatus.Text = L.T("Stanje: završeno.");
            }
        }

        void OnTick()
        {
            if (proc == null) return;
            if (phase == "copy" && !dryRun)
            {
                ReadProgress();
                SetTitle(L.F("Kopiranje {0}%", GetPercent()));
            }
            if (!proc.HasExited) return;
            int code = proc.ExitCode;
            proc = null;
            if (phase == "count" && !stopped)
            {
                EndCount();
                try { StartPhase2(); }
                catch { stopped = true; }
                if (proc != null) return;
            }
            timer.Stop();
            SetRunning(false);
            SetTitle("");
            if (phase == "count")
            {
                TryDelete(countLog);
                ShowMsg(L.T("Kopiranje je zaustavljeno prije početka."));
                return;
            }
            string text = GetSummary(code) + "\n\n" + L.T("Otvoriti zapisnik?");
            var icon = MessageBoxIcon.Information;
            if (code >= 8 && !stopped) icon = MessageBoxIcon.Warning;
            if (ShowMsg(text, MessageBoxButtons.YesNo, icon, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                try { Process.Start("notepad.exe", "\"" + logPath + "\""); } catch { }
            }
        }

        bool TestRunning()
        {
            return proc != null && !proc.HasExited;
        }

        bool ConfirmStop()
        {
            if (ShowMsg(L.T("Zaustaviti kopiranje? Datoteka koja se upravo kopira ostat će nedovršena."),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                stopped = true;
                try { proc.Kill(); } catch { }
                return true;
            }
            return false;
        }

        void OnOk()
        {
            if (TestRunning()) { ShowMsg(L.T("Kopiranje je već u tijeku.")); return; }
            if (!TestInput()) return;
            try
            {
                StartCopy();
                SetRunning(true);
                timer.Start();
            }
            catch (Exception ex)
            {
                ShowMsg(L.F("Robocopy se nije pokrenuo: {0}", ex.Message), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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
            ShowText(L.T("Robocopy, pomoć"), HelpText());
        }

        void ShowText(string title, string[] lines)
        {
            using (var h = new Form())
            {
                h.Text = title;
                h.StartPosition = FormStartPosition.CenterParent;
                h.AutoScaleDimensions = new SizeF(96, 96);
                h.AutoScaleMode = AutoScaleMode.Dpi;
                h.ClientSize = new Size(600, 520);
                h.MinimizeBox = false;
                h.MaximizeBox = false;
                h.ShowInTaskbar = false;
                var tb = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    WordWrap = true,
                    ScrollBars = ScrollBars.Vertical,
                    Dock = DockStyle.Fill,
                    AccessibleName = title,
                    Text = string.Join("\r\n", lines),
                };
                var b = new Button { Text = L.T("Zatvori"), Dock = DockStyle.Bottom, Height = 32, FlatStyle = FlatStyle.System, DialogResult = DialogResult.Cancel };
                h.Controls.Add(tb);
                h.Controls.Add(b);
                tb.TabIndex = 0;
                b.TabIndex = 1;
                h.CancelButton = b;
                h.Shown += (s, e) => { tb.Focus(); tb.Select(0, 0); };
                h.ShowDialog(this);
            }
        }

        void ShowAbout()
        {
            string text = Program.Name + " " + Program.Version + "\n\n"
                + L.T("Pristupačno sučelje za Windowsov robocopy.") + "\n\n"
                + L.T("Dizajn i projekt: Nemoguća vizija") + "\n"
                + L.T("Kodiranje: Claude (Anthropic)") + "\n\n"
                + "nemoviz.org";
            ShowMsg(text, MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, L.T("O programu"));
        }

        // Asks GitHub for the latest release; runs off the UI thread, answers with a message box.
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
                try { BeginInvoke(new Action(() => { checking = false; ShowUpdateResult(tag, err); })); }
                catch { checking = false; }
            });
        }

        void ShowUpdateResult(string tag, string err)
        {
            string title = L.T("Provjera ažuriranja");
            if (err != null)
            {
                ShowMsg(L.F("Provjera ažuriranja nije uspjela: {0}", err), MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, title);
                return;
            }
            Version latest;
            if (string.IsNullOrEmpty(tag) || !Version.TryParse(tag.TrimStart('v', 'V'), out latest))
            {
                ShowMsg(L.T("Još nema objavljenih izdanja."), MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, title);
                return;
            }
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (latest <= Program.Version)
            {
                ShowMsg(L.F("Imate najnoviju inačicu, {0}.", Program.Version), MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, title);
                return;
            }
            string q = L.F("Dostupna je nova inačica {0}. Vi imate {1}.", latest, Program.Version) + "\n\n" + L.T("Otvoriti stranicu za preuzimanje?");
            if (ShowMsg(q, MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, title) == DialogResult.Yes)
            {
                try { Process.Start("https://github.com/" + Program.Repo + "/releases/latest"); } catch { }
            }
        }

        // ---------- self test ----------

        public int SelfTest()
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
            tbSrc.Text = src;
            tbDst.Text = dst;
            chkLog.Checked = false;
            cbThreads.SelectedIndex = 2;
            foreach (int pass in new[] { 1, 2 })
            {
                Console.WriteLine("--- pass " + pass);
                Console.WriteLine(tbCmd.Text);
                StartCopy();
                proc.WaitForExit();
                EndCount();
                Console.WriteLine("count phase total: " + total);
                StartPhase2();
                var seen = new List<int>();
                while (!proc.HasExited)
                {
                    Thread.Sleep(200);
                    ReadProgress();
                    seen.Add(GetPercent());
                }
                ReadProgress();
                Console.WriteLine("percent samples: " + string.Join(" ", seen.Distinct()));
                Console.WriteLine("copied lines counted: " + done);
                Console.WriteLine(GetSummary(proc.ExitCode));
                TryDelete(logPath);
            }
            Directory.Delete(root, true);
            return 0;
        }
    }
}
