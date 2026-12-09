// Xifez - die Regeln: Was ist erlaubt, was ist Social Media, wann ist gesperrt?
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace XifezApp
{
    public enum Kind { None, Allowed, Social, Other }

    // seiten.txt: Abschnitte [WLAN], [Erlaubt], [Social Media]
    public class Sites
    {
        public readonly Dictionary<string, string> Apps = new Dictionary<string, string>();   // App -> Seite
        public readonly List<string> Wifi = new List<string>(), Allowed = new List<string>(), Social = new List<string>();
        public readonly List<string> Exempt = new List<string>();      // [Ausgenommen]: zaehlt nie, egal was sonst passt

        public static Sites Parse(IEnumerable<string> lines)
        {
            var s = new Sites();
            List<string> cur = null;
            bool apps = false;
            foreach (string raw in lines)
            {
                string l = raw.Trim().ToLowerInvariant();
                if (l.Length == 0 || l[0] == '#') continue;
                if (l[0] == '[')
                {
                    apps = l.StartsWith("[apps");
                    cur = l.StartsWith("[wlan") ? s.Wifi : l.StartsWith("[erlaubt") ? s.Allowed : l.StartsWith("[social") ? s.Social : l.StartsWith("[ausgenommen") ? s.Exempt : null;
                    continue;
                }
                if (apps)
                {
                    int eq = l.IndexOf('=');
                    string host = eq > 0 ? Host(l.Substring(eq + 1)) : null;
                    if (host != null) s.Apps[l.Substring(0, eq).Trim()] = host;
                }
                if (cur == null) continue;
                string v = cur == s.Wifi ? l : Host(l) ?? l;
                if (!cur.Contains(v)) cur.Add(v);
            }
            return s;
        }

        // "https://www.instagram.com/reels" -> "instagram.com"; null, wenn es keine Webseite ist
        public static string Host(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            string u = url.Trim().ToLowerInvariant();
            int p = u.IndexOf("://", StringComparison.Ordinal);
            if (p >= 0)
            {
                string scheme = u.Substring(0, p);
                if (scheme != "http" && scheme != "https") return null;      // brave://, file://, about:
                u = u.Substring(p + 3);
            }
            int end = u.IndexOfAny(new[] { '/', '?', '#' });
            if (end >= 0) u = u.Substring(0, end);
            int at = u.LastIndexOf('@');
            if (at >= 0) u = u.Substring(at + 1);
            u = Regex.Replace(u, @":\d+$", "").TrimEnd('.');
            if (u.StartsWith("www.")) u = u.Substring(4);
            if (!Regex.IsMatch(u, @"^[\p{L}\p{N}_-]+(\.[\p{L}\p{N}_-]+)+$")) return null;
            if (Regex.IsMatch(u, @"^\d+(\.\d+){3}$")) return null;           // Router, WLAN-Anmeldung
            return u;
        }

        static bool In(List<string> list, string host)
        {
            foreach (string d in list)
            {
                if (d.IndexOf('*') >= 0)
                {
                    // "*moodle*" irgendwo, "uni-*" am Anfang eines Teils der Adresse
                    string w = d.Trim('*');
                    if (w.Length < 3) continue;
                    if (d[0] == '*' ? host.Contains(w) : ("." + host).Contains("." + w)) return true;
                }
                else if (host == d || host.EndsWith("." + d, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public Kind Of(string host)
        {
            if (host == null) return Kind.None;
            if (In(Exempt, host) || In(Allowed, host)) return Kind.Allowed;
            return In(Social, host) ? Kind.Social : Kind.Other;
        }

        // "eduroam 2" passt zu "eduroam"
        public bool IsSchool(string network)
        {
            string n = (network ?? "").ToLowerInvariant();
            foreach (string w in Wifi) if (n.Contains(w)) return true;
            return false;
        }

        // neue Eintraege der mitgelieferten Liste (zwischen den zwei Marken) in eine bestehende Liste uebernehmen
        public static List<string> Merge(List<string> mine, IEnumerable<string> shipped, string from, string to)
        {
            bool inside = false;
            var add = new List<string>();
            Sites have = Parse(mine);
            foreach (string raw in shipped)
            {
                string l = raw.Trim();
                if (l == from) inside = true;
                else if (l == to) inside = false;
                if (inside && l.Length > 0 && !have.Allowed.Contains(l) && !have.Social.Contains(l)) add.Add(l);
            }
            int at = mine.FindIndex(delegate(string x) { return x.Trim().ToLowerInvariant().StartsWith("[erlaubt"); });
            if (at < 0) { mine.Add("[Erlaubt]"); at = mine.Count - 1; }
            mine.InsertRange(at + 1, add);
            return mine;
        }

        // Titel normaler Browserfenster enthalten immer den Namen des Browsers, installierte Web-Apps nicht
        public static bool HasBrowserName(string title)
        {
            return Regex.IsMatch(title, @"\b(Brave|Chrome|Chromium|Edge|Firefox|Vivaldi|Opera|LibreWolf|Zen Browser)\b", RegexOptions.IgnoreCase);
        }

        // Seite, zu der ein App-Fenster gehoert, oder null.
        // byTitle nur fuer Web- und Store-Apps: Der Titel muss mit dem Namen der App beginnen ("Instagram - Feed").
        // Andere Programme zaehlen nur ueber ihren Programmnamen, damit "Instagram Analyse.docx" in Word offen bleibt.
        public string AppHost(string process, string title, bool byTitle)
        {
            string p = (process ?? "").ToLowerInvariant(), t = Regex.Replace((title ?? "").ToLowerInvariant(), @"^\(\d+\+?\)\s*", "").Trim(), best = null;
            foreach (string name in Apps.Keys)
            {
                bool hit = byTitle ? t == name || t.StartsWith(name + " ", StringComparison.Ordinal) : name.Length > 2 && p == name.Replace(" ", "");
                if (hit && (best == null || name.Length > best.Length)) best = name;
            }
            return best == null ? null : Apps[best];
        }

        // aktuelles WLAN in [WLAN] eintragen oder alle passenden Eintraege streichen
        public static List<string> SetWifi(IEnumerable<string> lines, string network, bool on)
        {
            var r = new List<string>();
            string n = network.Trim().ToLowerInvariant();
            bool inside = false, done = false;
            foreach (string raw in lines)
            {
                string l = raw.Trim().ToLowerInvariant();
                if (l.StartsWith("["))
                {
                    inside = l.StartsWith("[wlan");
                    r.Add(raw);
                    if (inside && on && !done) { r.Add(network); done = true; }
                    continue;
                }
                if (inside && l.Length > 0 && l[0] != '#' && n.Contains(l)) continue;
                r.Add(raw);
            }
            if (on && !done) { r.Add("[WLAN]"); r.Add(network); }
            return r;
        }

        // Seite in [Erlaubt] eintragen oder streichen, der Rest der Datei bleibt, wie er ist
        public static List<string> SetAllowed(IEnumerable<string> lines, string host, bool on)
        {
            return SetIn(lines, "[erlaubt", "[Erlaubt]", host, on, false);
        }

        // Seite in [Social Media] eintragen oder streichen; beim Streichen auch die Hauptadresse (m.youtube.com -> youtube.com)
        public static List<string> SetSocial(IEnumerable<string> lines, string host, bool on)
        {
            return SetIn(lines, "[social", "[Social Media]", host, on, true);
        }

        public static List<string> SetExempt(IEnumerable<string> lines, string host, bool on)
        {
            return SetIn(lines, "[ausgenommen", "[Ausgenommen]", host, on, false);
        }

        static List<string> SetIn(IEnumerable<string> lines, string section, string header, string host, bool on, bool parents)
        {
            var r = new List<string>();
            bool inside = false, done = false;
            foreach (string raw in lines)
            {
                string l = raw.Trim().ToLowerInvariant();
                if (l.StartsWith("["))
                {
                    inside = l.StartsWith(section);
                    r.Add(raw);
                    if (inside && on && !done) { r.Add(host); done = true; }
                    continue;
                }
                if (inside && l.Length > 0 && l[0] != '#' && l.IndexOf('*') < 0)
                {
                    string d = Host(l) ?? l;
                    if (d == host || (parents && !on && host.EndsWith("." + d, StringComparison.Ordinal))) continue;
                }
                r.Add(raw);
            }
            if (on && !done) { r.Add(header); r.Add(host); }
            return r;
        }

        // "tiktok", "www.tiktok.com/@x" -> "tiktok.com"; null, wenn es keine Seite ist
        public static string Typed(string text)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return null;
            return Host(t) ?? (t.IndexOf('.') < 0 && t.IndexOf(' ') < 0 ? Host(t + ".com") : null);
        }
    }

    // Wachzeiten eines Tages: 48 halbe Stunden
    public class Day
    {
        public readonly bool[] S = new bool[48];

        // neu: "0011..." (48 Zeichen); bis 1.2: "1;480-720;780-1020"
        public static Day Parse(string text)
        {
            var d = new Day();
            text = text ?? "";
            if (text.Length == 48 && text.IndexOf(';') < 0) { for (int i = 0; i < 48; i++) d.S[i] = text[i] == '1'; return d; }
            string[] p = text.Split(';');
            if (p[0] != "1") return d;
            for (int i = 1; i < p.Length; i++)
            {
                string[] q = p[i].Split('-');
                int a, b;
                if (q.Length == 2 && int.TryParse(q[0], out a) && int.TryParse(q[1], out b)) d.Set(a / 30, b / 30 - 1, true);
            }
            return d;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            foreach (bool b in S) sb.Append(b ? '1' : '0');
            return sb.ToString();
        }

        public void Set(int from, int to, bool on) { for (int i = Math.Max(0, from); i <= Math.Min(47, to); i++) S[i] = on; }
        public bool Any { get { return Array.IndexOf(S, true) >= 0; } }
        public bool Awake(int m) { return S[m / 30]; }

        // naechster Beginn heute, sonst -1
        public int Next(int m)
        {
            for (int i = m / 30 + 1; i < 48; i++) if (S[i]) return i * 30;
            return -1;
        }

        // Beginn des naechsten Zeitfensters nach der laufenden Zeit, sonst -1
        public int NextStart(int m)
        {
            for (int i = m / 30 + 1; i < 48; i++) if (S[i] && !S[i - 1]) return i * 30;
            return -1;
        }

        // Montag = 0
        public static int Index(DateTime d) { return ((int)d.DayOfWeek + 6) % 7; }
        public static string Text(int min) { return (min / 60).ToString("00") + ":" + (min % 60).ToString("00"); }
    }

    // 25 Minuten Fokus, 5 Minuten frei, bis man es ausschaltet
    public class Pomodoro
    {
        public const int Work = 25 * 60, Break = 5 * 60;
        public readonly bool Working;
        public readonly int Round, Left;        // Left = Sekunden bis zum Wechsel

        public Pomodoro(double seconds)
        {
            int s = (int)Math.Max(0, seconds), t = s % (Work + Break);
            Round = s / (Work + Break) + 1;
            Working = t < Work;
            Left = Working ? Work - t : Work + Break - t;
        }

        public string Clock { get { return Left / 60 + ":" + (Left % 60).ToString("00"); } }
    }

    // zaehlt, wie lange eine Seite im Vordergrund ist
    public class Counter
    {
        class Entry { public double Seconds; public DateTime Last; public bool Warned; }
        readonly Dictionary<string, Entry> all = new Dictionary<string, Entry>();
        const double Forget = 600;                  // nach 10 Minuten Abstand von vorn

        // 2 = jetzt schliessen, 1 = jetzt vorwarnen (einmal, 10 Sekunden vorher), 0 = nichts; limit in Sekunden, negativ = nie
        public int Tick(string host, Kind kind, DateTime now, double limit, bool warn)
        {
            if ((kind != Kind.Social && kind != Kind.Other) || limit < 0) return 0;
            if (warn) limit = Math.Max(limit, 12);
            Entry e;
            if (!all.TryGetValue(host, out e)) { e = new Entry { Last = now }; all[host] = e; return 0; }
            double gap = (now - e.Last).TotalSeconds;
            e.Last = now;
            if (gap > Forget || gap < 0) { e.Seconds = 0; e.Warned = false; return 0; }
            // Luecken (anderer Tab, Standby) zaehlen nicht
            if (gap <= 5) e.Seconds += gap;
            else if (limit < 15) { e.Seconds = 0; e.Warned = false; }
            if (e.Seconds >= limit) return 2;
            if (warn && !e.Warned && e.Seconds >= limit - 10) { e.Warned = true; return 1; }
            return 0;
        }

        public void Reset(string host) { all.Remove(host); }
        public void Clear() { all.Clear(); }
    }
}
