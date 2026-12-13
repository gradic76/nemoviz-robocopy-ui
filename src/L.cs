// L.cs -- the interface in other languages, from plain .lang files.
// TAKEN from Nemoviz BC Finder (Lokalizacija.cs, proven there, from NHR Jezik.cs), with two changes:
// - Croatian is the source language (shared rules, 2026-11-09): the key IS the Croatian text,
//   so the code still reads what the user will see, and Croatian needs no file.
// - The language is always automatic (author, 2026-12-13): no language choice in the program.
//   A .lang file says which Windows languages it is for with `#culture=sr,sr-Latn`; the
//   longest tag matching the start of the UI culture name wins (sr-Cyrl-RS -> sr-Cyrl over sr).
//   No match -> English, the international fallback; no English file -> Croatian.
// Format: `Croatian text=translation`, one per line, UTF-8, in `<program>\jezici\*.lang`.
// Keys never contain = or line breaks; tools\provjeri-jezike.pl checks the files against src.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

static class L
{
    static readonly string[] BuiltIn = { "hr", "bs" };
    static readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The culture tag of the language in use, for example hr, en, sr-Cyrl.</summary>
    public static string Current = "hr";

    static string Folder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "jezici"); } }

    static int MatchLength(string culture, string tag)
    {
        tag = tag.Trim();
        if (tag.Length == 0) return 0;
        if (culture.Equals(tag, StringComparison.OrdinalIgnoreCase)) return tag.Length;
        if (culture.StartsWith(tag + "-", StringComparison.OrdinalIgnoreCase)) return tag.Length;
        return 0;
    }

    static string[] Cultures(string file)
    {
        foreach (string r in File.ReadAllLines(file, Encoding.UTF8))
            if (r.StartsWith("#culture=")) return r.Substring(9).Split(',');
        return new string[0];
    }

    /// <summary>Loads the language for this culture (the Windows UI language when null).</summary>
    public static void Init(string culture = null)
    {
        if (string.IsNullOrEmpty(culture)) culture = CultureInfo.CurrentUICulture.Name;
        map.Clear();
        Current = "hr";
        int best = 0;
        foreach (string tag in BuiltIn) best = Math.Max(best, MatchLength(culture, tag));
        string chosen = null, english = null;
        try
        {
            if (Directory.Exists(Folder))
            {
                foreach (string f in Directory.GetFiles(Folder, "*.lang"))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    if (name.Equals("en", StringComparison.OrdinalIgnoreCase)) english = f;
                    foreach (string tag in Cultures(f))
                    {
                        int n = MatchLength(culture, tag);
                        if (n > best) { best = n; chosen = f; }
                    }
                }
            }
        }
        catch { }
        if (best == 0) chosen = english;
        if (chosen == null) return;
        try
        {
            foreach (string line in File.ReadAllLines(chosen, Encoding.UTF8))
            {
                string r = line.TrimEnd();
                if (r.Length == 0 || r[0] == '#') continue;
                int j = r.IndexOf('=');
                if (j > 0) map[r.Substring(0, j).Trim()] = r.Substring(j + 1).Trim();
            }
            Current = Path.GetFileNameWithoutExtension(chosen);
        }
        catch { map.Clear(); }
    }

    /// <summary>The translation; the key IS the Croatian text. Empty or missing = Croatian.</summary>
    public static string T(string croatian)
    {
        if (string.IsNullOrEmpty(croatian)) return croatian ?? "";
        string p;
        return map.TryGetValue(croatian, out p) && p.Length > 0 ? p : croatian;
    }

    /// <summary>Translation with values put in: F("Kopiranje {0}%", n).</summary>
    public static string F(string croatian, params object[] a) { return string.Format(T(croatian), a); }
}
