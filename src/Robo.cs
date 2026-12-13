// Robo.cs -- the robocopy run, without any window: options, the command line, the two
// phases, progress from the log and the plain-language summary. Logic as in the PowerShell
// version (Robocopy.cmd, 2026-11-30), moved here unchanged when the window became Win32.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NemovizRobocopy
{
    sealed class Choice
    {
        public readonly string T, A, D;
        public Choice(string t, string a, string d = null) { T = t; A = a; D = d; }
    }

    static class Choices
    {
        public static Choice[] Modes()
        {
            return new[]
            {
                new Choice(L.T("Kopiraj s podmapama, i praznima (/E)"), "/E"),
                new Choice(L.T("Kopiraj samo glavnu mapu, bez podmapa"), ""),
                new Choice(L.T("Zrcali: kopiraj i obriši višak na odredištu (/MIR)"), "/MIR", "mir"),
                new Choice(L.T("Premjesti: kopiraj s podmapama pa obriši izvor (/E /MOVE)"), "/E /MOVE", "move"),
            };
        }

        public static Choice[] Copies()
        {
            return new[]
            {
                new Choice(L.T("Sadržaj, atribute i vremena (/COPY:DAT)"), "/COPY:DAT"),
                new Choice(L.T("Uz to i dozvole (/COPY:DATS)"), "/COPY:DATS"),
                new Choice(L.T("Uz to dozvole i vlasnika, traži administratora (/COPY:DATSO)"), "/COPY:DATSO"),
            };
        }

        public static readonly string[] Retries = { "0", "1", "2", "3", "5", "10" };
        public static readonly string[] Waits = { "1 s", "5 s", "10 s", "30 s" };
        public static string[] Threads() { return new[] { L.T("Jedna"), "4", "8", "16", "32" }; }
    }

    sealed class Options
    {
        public string Src = "", Dst = "", XD = "", XF = "";
        public int Mode = 0, Copy = 0, Retry = 2, Wait = 1, Threads = 2;
        public bool Dry, Z, XO, XJ = true, XA, Log = true;
    }

    sealed class Runner
    {
        static readonly Regex FileLineRx = new Regex(@"^\s*(New File|Newer|Older|Changed|Tweaked)\s", RegexOptions.IgnoreCase);

        public Process Proc;
        public string LogPath, CountLog, Phase;
        public bool Stopped, DryRun;
        public long Total, Done;
        long readPos;
        string partial = "";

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

        public static List<string> Args(Options o)
        {
            var a = new List<string>();
            a.Add(QuotePath(o.Src));
            a.Add(QuotePath(o.Dst));
            string m = Choices.Modes()[o.Mode].A;
            if (m.Length > 0) a.AddRange(m.Split(' '));
            a.Add(Choices.Copies()[o.Copy].A);
            a.Add("/DCOPY:DAT");
            a.Add("/R:" + Choices.Retries[o.Retry]);
            a.Add("/W:" + Regex.Replace(Choices.Waits[o.Wait], @"\D", ""));
            if (o.Threads > 0) a.Add("/MT:" + Choices.Threads()[o.Threads]);
            if (o.Dry) a.Add("/L");
            if (o.Z) a.Add("/Z");
            if (o.XO) a.Add("/XO");
            if (o.XJ) a.Add("/XJ");
            if (o.XA) a.Add("/XA:SH");
            var xd = SplitList(o.XD);
            if (xd.Count > 0) { a.Add("/XD"); foreach (var i in xd) a.Add(QuoteItem(i)); }
            var xf = SplitList(o.XF);
            if (xf.Count > 0) { a.Add("/XF"); foreach (var i in xf) a.Add(QuoteItem(i)); }
            a.Add("/NP");
            return a;
        }

        public static string Preview(Options o)
        {
            return "robocopy " + string.Join(" ", Args(o)) + " /UNILOG:<" + L.T("zapisnik") + ">";
        }

        static Process StartRobo(Options o, string extra, string log)
        {
            var list = Args(o);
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

        public bool Running { get { return Proc != null && !Proc.HasExited; } }

        // Phase 1 (count): a quiet /L run that tells how many files will be copied.
        // Phase 2 (copy): the real run; progress = copied file lines in its log / count.
        // A dry run requested by the user skips phase 1.
        public void Start(Options o)
        {
            string logDir = Path.GetTempPath();
            if (o.Log) logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Robocopy");
            Directory.CreateDirectory(logDir);
            LogPath = Path.Combine(logDir, "robocopy-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".log");
            Stopped = false;
            DryRun = o.Dry;
            Total = 0;
            Done = 0;
            readPos = 0;
            partial = "";
            if (DryRun)
            {
                StartPhase2(o);
            }
            else
            {
                Phase = "count";
                CountLog = Path.Combine(Path.GetTempPath(), "robocopy-count-" + Guid.NewGuid().ToString("N") + ".log");
                Proc = StartRobo(o, "/L", CountLog);
            }
        }

        public void StartPhase2(Options o)
        {
            Phase = "copy";
            Proc = StartRobo(o, "", LogPath);
        }

        public void EndCount()
        {
            var f = GetFileCounts(CountLog);
            if (f != null) Total = f[1];
            TryDelete(CountLog);
        }

        public static void TryDelete(string path)
        {
            try { if (path != null) File.Delete(path); } catch { }
        }

        // Reads only the part of the growing UTF-16 log added since the last call.
        public void ReadProgress()
        {
            FileStream fs;
            try { fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); }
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
                    if (FileLineRx.IsMatch(lines[i])) Done++;
            }
        }

        public int Percent()
        {
            if (Total <= 0) return 0;
            return (int)Math.Min(99, Math.Floor(100.0 * Done / Total));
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

        public string Summary(int code)
        {
            var files = GetFileCounts(LogPath, "Files");
            var dirs = GetFileCounts(LogPath, "Dirs");
            var s = new List<string>();
            if (Stopped) s.Add(L.T("Kopiranje je zaustavljeno."));
            else if (DryRun) s.Add(L.T("Simulacija je gotova, ništa nije promijenjeno. Brojevi pokazuju što bi se dogodilo."));
            else s.Add(L.T("Kopiranje je gotovo."));
            if (!Stopped)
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
    }
}
