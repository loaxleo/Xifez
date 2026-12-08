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
        public readonly List<string> Wifi = new List<string>(), Allowed = new List<string>(), Social = new List<string>();

        public static Sites Parse(IEnumerable<string> lines)
        {
            var s = new Sites();
            List<string> cur = null;
            foreach (string raw in lines)
            {
                string l = raw.Trim().ToLowerInvariant();
                if (l.Length == 0 || l[0] == '#') continue;
                if (l[0] == '[')
                {
                    cur = l.StartsWith("[wlan") ? s.Wifi : l.StartsWith("[erlaubt") ? s.Allowed : l.StartsWith("[social") ? s.Social : null;
                    continue;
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
                if (host == d || host.EndsWith("." + d, StringComparison.Ordinal)) return true;
            return false;
        }

        public Kind Of(string host)
        {
            if (host == null) return Kind.None;
            if (In(Allowed, host)) return Kind.Allowed;
            return In(Social, host) ? Kind.Social : Kind.Other;
        }

        // "eduroam 2" passt zu "eduroam"
        public bool IsSchool(string network)
        {
            string n = (network ?? "").ToLowerInvariant();
            foreach (string w in Wifi) if (n.Contains(w)) return true;
            return false;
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
            var r = new List<string>();
            bool inside = false, done = false;
            foreach (string raw in lines)
            {
                string l = raw.Trim().ToLowerInvariant();
                if (l.StartsWith("["))
                {
                    inside = l.StartsWith("[erlaubt");
                    r.Add(raw);
                    if (inside && on && !done) { r.Add(host); done = true; }
                    continue;
                }
                if (inside && l.Length > 0 && l[0] != '#' && (Host(l) ?? l) == host) continue;
                r.Add(raw);
            }
            if (on && !done) { r.Add("[Erlaubt]"); r.Add(host); }
            return r;
        }
    }

    // Wachzeiten eines Tages in Minuten seit Mitternacht, bis zu drei Zeitfenster
    public class Day
    {
        public bool On = true;
        public readonly List<int[]> Spans = new List<int[]>();

        public static Day Parse(string text)
        {
            var d = new Day();
            string[] p = (text ?? "").Split(';');
            d.On = p[0] == "1";
            for (int i = 1; i < p.Length && d.Spans.Count < 3; i++)
            {
                string[] q = p[i].Split('-');
                int a, b;
                if (q.Length == 2 && int.TryParse(q[0], out a) && int.TryParse(q[1], out b) && a >= 0 && a < b && b <= 1440) d.Spans.Add(new[] { a, b });
            }
            return d;
        }

        public override string ToString()
        {
            var sb = new StringBuilder(On ? "1" : "0");
            foreach (int[] s in Spans) sb.Append(';').Append(s[0]).Append('-').Append(s[1]);
            return sb.ToString();
        }

        public bool Awake(int m)
        {
            if (On) foreach (int[] s in Spans) if (m >= s[0] && m < s[1]) return true;
            return false;
        }

        // naechster Beginn heute, sonst -1
        public int Next(int m)
        {
            if (On) foreach (int[] s in Spans) if (s[0] > m) return s[0];
            return -1;
        }

        // Anfang (end = 0) oder Ende (1) um halbe Stunden schieben; Fenster ueberlappen nie
        public void Shift(int i, int end, int dir)
        {
            int lo = end == 1 ? Spans[i][0] + 30 : i == 0 ? 0 : Spans[i - 1][1];
            int hi = end == 0 ? Spans[i][1] - 30 : i == Spans.Count - 1 ? 1440 : Spans[i + 1][0];
            int v = Spans[i][end] + dir * 30;
            if (v >= lo && v <= hi) Spans[i][end] = v;
        }

        public bool CanAdd { get { return Spans.Count < 3 && (Spans.Count == 0 || Spans[Spans.Count - 1][1] <= 1410); } }

        public void Add()
        {
            if (!CanAdd) return;
            int a = Spans.Count == 0 ? 480 : Math.Min(1410, Spans[Spans.Count - 1][1] + 60);
            Spans.Add(new[] { a, Math.Min(1440, a + 120) });
        }

        // Montag = 0
        public static int Index(DateTime d) { return ((int)d.DayOfWeek + 6) % 7; }
        public static string Text(int min) { return (min / 60).ToString("00") + ":" + (min % 60).ToString("00"); }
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
