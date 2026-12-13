// Simple accessible front end for robocopy.
// Pick source (A) and destination (B), set switches, run, get a plain-language summary.
// Run with -SelfTest to copy a small temp tree without showing the window.
// Ported 1:1 from the PowerShell version (Robocopy.cmd, 2026-11-30).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NemovizRobocopy
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool selfTest = args.Any(a => a.TrimStart('-', '/').Equals("SelfTest", StringComparison.OrdinalIgnoreCase));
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
        static readonly Choice[] Modes =
        {
            new Choice("Kopiraj s podmapama, i praznima (/E)", "/E"),
            new Choice("Kopiraj samo glavnu mapu, bez podmapa", ""),
            new Choice("Zrcali: kopiraj i obriši višak na odredištu (/MIR)", "/MIR", "mir"),
            new Choice("Premjesti: kopiraj s podmapama pa obriši izvor (/E /MOVE)", "/E /MOVE", "move"),
        };
        static readonly Choice[] Copies =
        {
            new Choice("Sadržaj, atribute i vremena (/COPY:DAT)", "/COPY:DAT"),
            new Choice("Uz to i dozvole (/COPY:DATS)", "/COPY:DATS"),
            new Choice("Uz to dozvole i vlasnika, traži administratora (/COPY:DATSO)", "/COPY:DATSO"),
        };

        static readonly Regex FileLineRx = new Regex(@"^\s*(New File|Newer|Older|Changed|Tweaked)\s", RegexOptions.IgnoreCase);

        readonly TableLayoutPanel t;
        int tab;
        int row = -1;

        readonly TextBox tbSrc, tbDst, tbXD, tbXF, tbCmd;
        readonly ComboBox cbMode, cbCopy, cbRetry, cbWait, cbThreads;
        readonly CheckBox chkDry, chkZ, chkXO, chkXJ, chkXA, chkLog;
        readonly Label lbStatus;
        readonly Button btnOk, btnCancel, btnHelp;
        readonly Timer timer;

        Process proc;
        string logPath, countLog, phase, partial = "";
        bool stopped, dryRun;
        long total, done, readPos;

        // ---------- layout helpers ----------

        public MainForm()
        {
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

            tbSrc = AddPathRow("&A, izvor:", "Izvor", "Odaberi i&zvor...", "Odaberi izvornu mapu");
            tbDst = AddPathRow("&B, odredište:", "Odredište", "Odaberi o&dredište...", "Odaberi odredišnu mapu");

            cbMode = AddComboRow("Način:", "Način", Modes.Select(m => m.T), 0);
            cbCopy = AddComboRow("Što kopirati:", "Što kopirati", Copies.Select(c => c.T), 0);
            cbRetry = AddComboRow("Broj ponavljanja (/R):", "Broj ponavljanja", new[] { "0", "1", "2", "3", "5", "10" }, 2);
            cbWait = AddComboRow("Pauza (/W):", "Pauza", new[] { "1 s", "5 s", "10 s", "30 s" }, 1);
            cbThreads = AddComboRow("Broj niti (/MT):", "Broj niti", new[] { "Jedna", "4", "8", "16", "32" }, 2);

            chkDry = AddCheck("Simulacija: probna virtualna kopija (/L)", false);
            chkZ = AddCheck("Nastavi kopiranje velikih datoteka (/Z)", false);
            chkXO = AddCheck("Preskoči novije datoteke na odredištu (/XO)", false);
            chkXJ = AddCheck("Preskoči poveznice na druge mape (/XJ)", true);
            chkXA = AddCheck("Izostavi skrivene i sistemske datoteke (/XA:SH)", false);
            chkLog = AddCheck("Spremi zapisnik u Dokumenti\\Robocopy", true);

            tbXD = AddTextRow("Izostavi mape (/XD), odvoji s ;", "Izostavi mape");
            tbXF = AddTextRow("Izostavi datoteke (/XF), odvoji s ;", "Izostavi datoteke");

            AddRow();
            Put(NewLabel("Naredba:"), 0);
            tbCmd = new TextBox();
            tbCmd.Multiline = true;
            tbCmd.ReadOnly = true;
            tbCmd.WordWrap = true;
            tbCmd.ScrollBars = ScrollBars.Vertical;
            tbCmd.Width = 420;
            tbCmd.Height = 70;
            tbCmd.AccessibleName = "Naredba";
            Put(tbCmd, 1, 2);

            AddRow();
            lbStatus = new Label();
            lbStatus.AutoSize = true;
            lbStatus.Text = "Stanje: spremno.";
            lbStatus.Margin = new Padding(3, 8, 3, 3);
            Put(lbStatus, 0, 3);

            AddRow();
            var flow = new FlowLayoutPanel();
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.AutoSize = true;
            flow.Anchor = AnchorStyles.Right;
            btnOk = new Button { Text = "&Potvrdi", AutoSize = true };
            btnCancel = new Button { Text = "Odustani", AutoSize = true };
            btnHelp = new Button { Text = "Po&moć", AutoSize = true };
            flow.Controls.Add(btnHelp);
            flow.Controls.Add(btnCancel);
            flow.Controls.Add(btnOk);
            btnOk.TabIndex = 0;
            btnCancel.TabIndex = 1;
            btnHelp.TabIndex = 2;
            Put(flow, 0, 3);

            CancelButton = btnCancel;
            btnCancel.DialogResult = DialogResult.None;

            foreach (var c in new[] { tbSrc, tbDst, tbXD, tbXF }) c.TextChanged += (s, e) => UpdatePreview();
            foreach (var c in new[] { cbMode, cbCopy, cbRetry, cbWait, cbThreads }) c.SelectedIndexChanged += (s, e) => UpdatePreview();
            foreach (var c in new[] { chkDry, chkZ, chkXO, chkXJ, chkXA }) c.CheckedChanged += (s, e) => UpdatePreview();
            UpdatePreview();

            timer = new Timer();
            timer.Interval = 500;
            timer.Tick += (s, e) => OnTick();

            btnOk.Click += (s, e) => OnOk();
            btnHelp.Click += (s, e) => ShowHelp();
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F1) { e.Handled = true; ShowHelp(); }
            };
            btnCancel.Click += (s, e) =>
            {
                if (TestRunning()) { ConfirmStop(); return; }
                Close();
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
            var b = new Button { Text = buttonText, AutoSize = true };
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
            var c = new CheckBox { Text = text, AutoSize = true, Checked = isChecked };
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
            tbCmd.Text = "robocopy " + string.Join(" ", GetArgList()) + " /UNILOG:<zapisnik>";
        }

        // ---------- running ----------

        DialogResult ShowMsg(string text, MessageBoxButtons buttons = MessageBoxButtons.OK,
            MessageBoxIcon icon = MessageBoxIcon.Information, MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1)
        {
            return MessageBox.Show(this, text, "Robocopy", buttons, icon, def);
        }

        bool TestInput()
        {
            string src = tbSrc.Text.Trim().Trim('"');
            string dst = tbDst.Text.Trim().Trim('"');
            if (src.Length == 0 || !Directory.Exists(src))
            {
                ShowMsg("Izvorna mapa ne postoji.", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbSrc.Focus();
                return false;
            }
            if (dst.Length == 0)
            {
                ShowMsg("Upiši ili odaberi odredište.", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                ShowMsg("Putanja odredišta nije ispravna.", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbDst.Focus();
                return false;
            }
            if (string.Equals(fs, fd, StringComparison.OrdinalIgnoreCase))
            {
                ShowMsg("Izvor i odredište su ista mapa.", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (fd.StartsWith(fs + "\\", StringComparison.OrdinalIgnoreCase))
            {
                ShowMsg("Odredište ne smije biti unutar izvora.", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!chkDry.Checked)
            {
                string d = Modes[cbMode.SelectedIndex].D;
                string q = null;
                if (d == "mir") q = "Zrcaljenje briše na odredištu sve čega nema u izvoru:\n" + fd + "\n\nNastaviti?";
                if (d == "move") q = "Premještanje briše datoteke iz izvora nakon kopiranja:\n" + fs + "\n\nNastaviti?";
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
                SetTitle("Brojanje");
                proc = StartRobo("/L", countLog);
            }
        }

        void StartPhase2()
        {
            phase = "copy";
            SetTitle(dryRun ? "Simulacija" : "Kopiranje 0%");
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
            if (stopped) s.Add("Kopiranje je zaustavljeno.");
            else if (dryRun) s.Add("Simulacija je gotova, ništa nije promijenjeno. Brojevi pokazuju što bi se dogodilo.");
            else s.Add("Kopiranje je gotovo.");
            if (!stopped)
            {
                if (files != null) s.Add("Datoteke: ukupno " + files[0] + ", kopirano " + files[1] + ", preskočeno " + files[2] + ", neuspjelo " + files[4] + ", višak na odredištu " + files[5] + ".");
                if (dirs != null) s.Add("Mape: ukupno " + dirs[0] + ", kopirano " + dirs[1] + ", neuspjelo " + dirs[4] + ".");
                if (code >= 16) s.Add("Ozbiljna greška: Robocopy nije mogao raditi, vjerojatno zbog putanje ili dozvola.");
                else if ((code & 8) != 0) s.Add("Neke datoteke ili mape nisu kopirane.");
                else if ((code & 4) != 0) s.Add("Neke datoteke ili mape se ne podudaraju.");
                else s.Add("Bez grešaka.");
                s.Add("Izlazni kod: " + code + ".");
            }
            return string.Join("\n", s);
        }

        void OnTick()
        {
            if (proc == null) return;
            if (phase == "copy" && !dryRun)
            {
                ReadProgress();
                SetTitle("Kopiranje " + GetPercent() + "%");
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
            btnCancel.Text = "Odustani";
            lbStatus.Text = "Stanje: završeno.";
            SetTitle("");
            if (phase == "count")
            {
                TryDelete(countLog);
                ShowMsg("Kopiranje je zaustavljeno prije početka.");
                return;
            }
            string text = GetSummary(code) + "\n\nOtvoriti zapisnik?";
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
            if (ShowMsg("Zaustaviti kopiranje? Datoteka koja se upravo kopira ostat će nedovršena.",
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
            if (TestRunning()) { ShowMsg("Kopiranje je već u tijeku."); return; }
            if (!TestInput()) return;
            try
            {
                StartCopy();
                btnCancel.Text = "Zaustavi";
                lbStatus.Text = "Stanje: kopiranje u tijeku.";
                timer.Start();
            }
            catch (Exception ex)
            {
                ShowMsg("Robocopy se nije pokrenuo: " + ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- help ----------

        const string HelpText =
@"Robocopy, pomoć

F1 otvara ovu pomoć, Esc je zatvara.

A, izvor: mapa iz koje se kopira.
B, odredište: mapa u koju se kopira. Ako ne postoji, bit će stvorena.

Način:
- Kopiraj s podmapama: cijelo stablo mapa, i prazne mape. Na odredištu se ništa ne briše.
- Kopiraj samo glavnu mapu: samo datoteke iz izvora, bez podmapa.
- Zrcali: odredište postaje točna kopija izvora. Što na odredištu nema u izvoru, briše se.
- Premjesti: kopira cijelo stablo, a zatim briše izvor.

Što kopirati: uz sadržaj se uvijek prenose atributi i vremena izmjene. Dozvole su korisne pri selidbi unutar istog računala. Vlasnika može postaviti samo administrator.

Broj ponavljanja: koliko puta ponovno pokušati kad datoteka ne uspije, na primjer jer je zaključana.
Pauza: koliko čekati između pokušaja.
Broj niti: koliko datoteka kopirati istodobno. Ubrzava kopiranje mnogo malih datoteka, a kod nekoliko velikih nema razlike.

Simulacija: ništa ne kopira ni briše, samo javi što bi napravio. Dobro je prije zrcaljenja.
Nastavi kopiranje velikih datoteka: ako se kopiranje prekine usred velike datoteke, nastavlja od mjesta prekida. Malo je sporije, pa je korisno uglavnom preko mreže.
Preskoči novije datoteke na odredištu: ne prepisuje datoteku ako je ona na odredištu novija nego u izvoru.
Preskoči poveznice na druge mape: neke mape su samo poveznice na drugo mjesto, na primjer stare mape u korisničkom profilu. Bez ove kvačice Robocopy bi ih kopirao kao prave mape, ponekad i u beskonačnoj petlji. Ostavi uključeno.
Izostavi skrivene i sistemske: preskače datoteke s tim atributima, na primjer desktop.ini i Thumbs.db.
Spremi zapisnik: zapisnik ide u Dokumenti\Robocopy, s datumom i vremenom u imenu. Bez kvačice ide u privremenu mapu Windowsa.

Izostavi mape: imena mapa ili pune putanje, odvojene točkom-zarezom. Samo ime izostavlja svaku mapu tog imena, na bilo kojoj dubini. Primjer: node_modules; .git; D:\Izvor\Stari
Izostavi datoteke: imena datoteka ili zamjenski znakovi, odvojeni točkom-zarezom. Primjer: *.tmp; *.bak; Thumbs.db
Zamjenski znakovi * i ? rade i za mape.

Naredba: naredba koja će se pokrenuti, za provjeru. Može se kopirati.
Potvrdi: pokreće kopiranje. Zrcaljenje i premještanje prije toga traže potvrdu.
Odustani: zatvara prozor. Dok kopiranje traje, zove se Zaustavi i prekida ga.
Na kraju se javlja sažetak, uz ponudu da se otvori zapisnik.
";

        void ShowHelp()
        {
            using (var h = new Form())
            {
                h.Text = "Robocopy, pomoć";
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
                    AccessibleName = "Pomoć",
                    Text = Regex.Replace(HelpText, "\r?\n", "\r\n"),
                };
                var b = new Button { Text = "Zatvori", Dock = DockStyle.Bottom, Height = 32, DialogResult = DialogResult.Cancel };
                h.Controls.Add(tb);
                h.Controls.Add(b);
                tb.TabIndex = 0;
                b.TabIndex = 1;
                h.CancelButton = b;
                h.Shown += (s, e) => { tb.Focus(); tb.Select(0, 0); };
                h.ShowDialog(this);
            }
        }

        // ---------- self test ----------

        public int SelfTest()
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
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
                    System.Threading.Thread.Sleep(200);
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
