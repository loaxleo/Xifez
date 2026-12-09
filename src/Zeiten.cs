// Gemeinsame Zeiten von Etsik und Xifez (Datei ist in beiden Repos gleich).
// Stundenplan oder Arbeitszeiten liegen in %LOCALAPPDATA%\loaleo\zeiten.ini, ohne Konto und ohne Server:
// Was man in der einen App eintraegt oder verbindet, gilt sofort auch in der anderen.
//
//   woche0 ... woche6   Montag ... Sonntag, 48 Zeichen (halbe Stunden), 1 = Zeit
//   kalender            Abo-Link (ICS) von Google, Apple oder Outlook
//   kalendername        Google, Apple, Outlook oder Kalender
//   stand               letzter erfolgreicher Abruf (yyyy-MM-dd HH:mm)
//   tag-yyyy-MM-dd      Tage aus dem Kalender, 48 Zeichen; gehen vor der Woche
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LoaleoZeiten
{
    public static class Zeiten
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "loaleo");
        public static readonly string FilePath = Path.Combine(Dir, "zeiten.ini");
        public const int RefreshMinutes = 60;          // Kalender hoechstens einmal pro Stunde abrufen
        const int Days = 35;                           // ab Montag dieser Woche, fuenf Wochen

        static Dictionary<string, string> all;
        static DateTime loaded;
        static readonly object gate = new object();
        static DateTime lastTry = DateTime.MinValue;
        static int fetching;

        // beide Apps schreiben in dieselbe Datei: nie gleichzeitig
        static void Locked(Action a)
        {
            using (var m = new Mutex(false, "Local\\loaleoZeiten"))
            {
                bool own = false;
                try { own = m.WaitOne(5000); } catch (AbandonedMutexException) { own = true; }
                try { a(); } finally { if (own) m.ReleaseMutex(); }
            }
        }

        static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string l in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = l.IndexOf('=');
                    if (i > 0 && l[0] != '#') d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
                }
            }
            catch { }
            return d;
        }

        // liest neu, sobald die andere App die Datei geaendert hat
        static Dictionary<string, string> Data()
        {
            lock (gate)
            {
                DateTime t = DateTime.MinValue;
                try { if (File.Exists(FilePath)) t = File.GetLastWriteTimeUtc(FilePath); } catch { }
                if (all == null || t != loaded) { all = Read(); loaded = t; }
                return all;
            }
        }

        public static string Get(string key)
        {
            string v;
            lock (gate) return Data().TryGetValue(key, out v) && v.Length > 0 ? v : null;
        }

        // aendern = frisch lesen, aendern, ganz schreiben
        public static void Change(Action<Dictionary<string, string>> edit)
        {
            Locked(delegate
            {
                lock (gate)
                {
                    var d = Read();
                    edit(d);
                    Directory.CreateDirectory(Dir);
                    var keys = new List<string>(d.Keys);
                    keys.Sort(StringComparer.Ordinal);
                    var sb = new StringBuilder("# Zeiten fuer Etsik und Xifez\r\n");
                    foreach (string k in keys) if (d[k] != null) sb.Append(k).Append('=').Append(d[k]).Append("\r\n");
                    string tmp = FilePath + ".neu";
                    File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                    // die andere App liest vielleicht gerade: kurz warten und nochmals
                    for (int i = 0; ; i++)
                    {
                        try
                        {
                            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                            break;
                        }
                        catch (IOException) { if (i >= 9) { File.Copy(tmp, FilePath, true); File.Delete(tmp); break; } Thread.Sleep(50); }
                        catch (UnauthorizedAccessException) { if (i >= 9) throw; Thread.Sleep(50); }
                    }
                    all = null;
                }
            });
        }

        // --- die andere App -----------------------------------------------------------------
        static string Programs { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"); } }
        public static string EtsikExe { get { return Path.Combine(Programs, @"Etsik\etsik.exe"); } }
        public static string XifezExe { get { return Path.Combine(Programs, @"Xifez\Xifez.exe"); } }

        // --- gemeinsamer Look ----------------------------------------------------------------
        // "farbe:blau" (rot, orange, gelb, gruen, blau, violett, pink) oder "ruhe:weiss" / "ruhe:graphit".
        // Jede App merkt sich, welchen Stand sie zuletzt uebernommen hat; neuer Stand = uebernehmen.
        public static void SetLook(string look, out long stamp)
        {
            long t = DateTime.UtcNow.Ticks;
            stamp = t;
            try { Change(delegate(Dictionary<string, string> d) { d["look"] = look; d["lookstand"] = t.ToString(CultureInfo.InvariantCulture); }); }
            catch (Exception) { }
        }

        // neuer Look seit "mine", sonst null
        public static string NewLook(long mine, out long stamp)
        {
            long t;
            stamp = long.TryParse(Get("lookstand") ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out t) ? t : 0;
            return stamp > mine ? Get("look") : null;
        }

        public static bool HasWeek { get { for (int i = 0; i < 7; i++) if (Get("woche" + i) != null) return true; return false; } }

        // Montag = 0; null, wenn noch nie eingetragen
        public static bool[] Week(int i) { return Slots(Get("woche" + i)); }

        public static void SetWeek(int i, bool[] s) { Change(delegate(Dictionary<string, string> d) { d["woche" + i] = Text(s); }); }

        public static void SetWeeks(bool[][] w)
        {
            Change(delegate(Dictionary<string, string> d) { for (int i = 0; i < 7; i++) d["woche" + i] = Text(w[i] ?? new bool[48]); });
        }

        // Zeiten eines Datums: zuerst der Kalender, sonst die Woche; null = nichts bekannt
        public static bool[] On(DateTime date)
        {
            if (Calendar != null)
            {
                bool[] c = Slots(Get("tag-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                if (c != null) return c;
            }
            return Week(((int)date.DayOfWeek + 6) % 7);
        }

        // Liegt der Zeitpunkt in einer Zeit? null = nichts eingetragen
        public static bool? Now(DateTime t)
        {
            bool[] s = On(t.Date);
            return s == null ? (bool?)null : s[(t.Hour * 60 + t.Minute) / 30];
        }

        public static string Calendar { get { return Get("kalender"); } }
        public static string CalendarName { get { return Get("kalendername") ?? "Kalender"; } }

        public static DateTime? Fetched
        {
            get
            {
                DateTime t;
                return DateTime.TryParseExact(Get("stand") ?? "", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null;
            }
        }

        static bool[] Slots(string t)
        {
            if (t == null || t.Length != 48) return null;
            var s = new bool[48];
            for (int i = 0; i < 48; i++) s[i] = t[i] == '1';
            return s;
        }

        static string Text(bool[] s)
        {
            var sb = new StringBuilder(48);
            for (int i = 0; i < 48; i++) sb.Append(s != null && i < s.Length && s[i] ? '1' : '0');
            return sb.ToString();
        }

        public static void Disconnect()
        {
            Change(delegate(Dictionary<string, string> d)
            {
                foreach (string k in new List<string>(d.Keys))
                    if (k.StartsWith("tag-", StringComparison.OrdinalIgnoreCase) || k == "kalender" || k == "kalendername" || k == "stand") d.Remove(k);
            });
        }

        // --- Kalender ----------------------------------------------------------------

        // "webcal://..." -> "https://...", sonst null
        public static string CleanLink(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Match m = Regex.Match(text, @"(?i)\b(webcals?|https?)://[^\s""'<>]+");
            if (!m.Success) return null;
            string u = m.Value.TrimEnd('.', ',', ')', ';');
            if (u.StartsWith("webcal", StringComparison.OrdinalIgnoreCase)) u = "https" + u.Substring(u.IndexOf("://", StringComparison.Ordinal));
            return u;
        }

        public static string NameOf(string url)
        {
            string u = (url ?? "").ToLowerInvariant();
            if (u.Contains("google.com")) return "Google";
            if (u.Contains("icloud.com")) return "Apple";
            if (u.Contains("outlook.") || u.Contains("office365.com") || u.Contains("live.com") || u.Contains("office.com")) return "Outlook";
            return "Kalender";
        }

        // letzte Ursache, wenn etwas nicht ging (fuer das Protokoll der App)
        public static string LastError;

        static string Download(string url)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)(3072 | 12288); }   // TLS 1.2 und 1.3
            catch (NotSupportedException) { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = 20000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) loaleo-Zeiten";
            req.Accept = "text/calendar, text/plain, */*";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var res = (HttpWebResponse)req.GetResponse())
            using (var s = res.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                var buf = new byte[65536];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > 20 * 1024 * 1024) throw new IOException("Kalender zu gross");
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        // Link pruefen und speichern. Rueckgabe: null = ok, sonst ein Grund:
        // nolink, notfound (404), denied (401/403), offline, unreachable, notcal, unreadable
        public static string Connect(string text)
        {
            string url = CleanLink(text);
            if (url == null) return "nolink";
            string ics;
            try { ics = Download(url); }
            catch (WebException ex)
            {
                var res = ex.Response as HttpWebResponse;
                LastError = url.Split('?')[0].Substring(0, Math.Min(60, url.Length)) + " " + ex.Status + " " + (res != null ? ((int)res.StatusCode).ToString() : "") + " " + ex.Message;
                if (res == null) return ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.ConnectFailure || ex.Status == WebExceptionStatus.Timeout ? "offline" : "unreachable";
                int c = (int)res.StatusCode;
                return c == 404 || c == 410 ? "notfound" : c == 401 || c == 403 ? "denied" : "unreachable";
            }
            catch (Exception ex) { LastError = ex.GetType().Name + " " + ex.Message; return "unreachable"; }
            if (ics.IndexOf("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) < 0)
            {
                LastError = "kein VCALENDAR: " + ics.Substring(0, Math.Min(80, ics.Length)).Replace("\n", " ");
                return "notcal";
            }
            try { Store(url, ics); }
            catch (Exception ex) { LastError = ex.GetType().Name + " " + ex.Message; return "unreadable"; }
            return null;
        }

        // Rueckgabe: true = neu abgerufen
        public static bool Refresh(bool force)
        {
            string url = Calendar;
            if (url == null) return false;
            DateTime? f = Fetched;
            if (!force && ((f != null && DateTime.Now - f.Value < TimeSpan.FromMinutes(RefreshMinutes) && f.Value.Date == DateTime.Today)
                           || DateTime.Now - lastTry < TimeSpan.FromMinutes(10))) return false;
            lastTry = DateTime.Now;
            try { Store(url, Download(url)); return true; }
            catch (Exception) { return false; }                     // offline: alte Zeiten bleiben
        }

        // im Hintergrund, ohne zu warten
        public static void RefreshSoon()
        {
            if (Calendar == null || Interlocked.Exchange(ref fetching, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate { try { Refresh(false); } finally { Interlocked.Exchange(ref fetching, 0); } });
        }

        static void Store(string url, string ics)
        {
            DateTime now = DateTime.Now, from = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
            var days = new bool[Days][];
            for (int i = 0; i < Days; i++) days[i] = new bool[48];
            foreach (var ev in Ics.Events(ics, from, from.AddDays(Days))) Mark(days, from, ev.Key, ev.Value);
            Change(delegate(Dictionary<string, string> d)
            {
                foreach (string k in new List<string>(d.Keys)) if (k.StartsWith("tag-", StringComparison.OrdinalIgnoreCase)) d.Remove(k);
                for (int i = 0; i < Days; i++) d["tag-" + from.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)] = Text(days[i]);
                d["kalender"] = url;
                d["kalendername"] = NameOf(url);
                d["stand"] = now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            });
        }

        // jede halbe Stunde, die der Termin beruehrt
        static void Mark(bool[][] days, DateTime from, DateTime s, DateTime e)
        {
            for (DateTime t = new DateTime(s.Year, s.Month, s.Day, s.Hour, s.Minute < 30 ? 0 : 30, 0); t < e; t = t.AddMinutes(30))
            {
                int d = (int)(t.Date - from).TotalDays;
                if (d >= 0 && d < days.Length) days[d][(t.Hour * 60 + t.Minute) / 30] = true;
            }
        }

        // --- Tabelle (Excel oder CSV) ---------------------------------------------------

        // Rueckgabe: Anzahl Zeitbloecke, 0 = nichts erkannt
        public static int Import(string path)
        {
            List<string[]> rows = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? Table.Xlsx(path) : Table.Csv(path);
            var week = new bool[7][];
            for (int i = 0; i < 7; i++) week[i] = new bool[48];
            int n = Table.Read(rows, week);
            if (n > 0) { SetWeeks(week); Disconnect(); }
            return n;
        }
    }

    // --- Tabellen lesen -------------------------------------------------------------------
    // Zwei Formen: Zeilen "Mo | 08:00 | 12:00" oder ein Stundenplan mit Tagen als Spalten und Zeiten als Zeilen.
    public static class Table
    {
        static readonly string[][] Names =
        {
            new[] { "mo", "montag", "mon", "monday" }, new[] { "di", "dienstag", "tue", "tues", "tuesday" },
            new[] { "mi", "mittwoch", "wed", "wednesday" }, new[] { "do", "donnerstag", "thu", "thur", "thurs", "thursday" },
            new[] { "fr", "freitag", "fri", "friday" }, new[] { "sa", "samstag", "sat", "saturday" },
            new[] { "so", "sonntag", "sun", "sunday" },
        };

        public static int DayOf(string cell)
        {
            string c = Regex.Replace((cell ?? "").Trim().ToLowerInvariant(), @"[.,:]+$", "");
            for (int i = 0; i < 7; i++) foreach (string n in Names[i]) if (c == n) return i;
            return -1;
        }

        // "8:00", "08.15", "8 Uhr" -> Minuten; -1 = keine Zeit
        public static int Minutes(string cell)
        {
            Match m = Regex.Match((cell ?? "").Trim(), @"^(\d{1,2})(?:[:.h](\d{2}))?\s*(?:uhr)?$", RegexOptions.IgnoreCase);
            if (!m.Success) return -1;
            int h = int.Parse(m.Groups[1].Value), min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            if (!m.Groups[2].Success && cell.IndexOf("uhr", StringComparison.OrdinalIgnoreCase) < 0) return -1;
            return h <= 24 && min < 60 && h * 60 + min <= 1440 ? h * 60 + min : -1;
        }

        // "08:00-09:30" oder "8.00 – 9.30" in einer Zelle
        public static bool Range(string cell, out int a, out int b)
        {
            a = b = -1;
            string[] p = Regex.Split((cell ?? "").Trim(), @"\s*(?:-|–|—|bis|to)\s*", RegexOptions.IgnoreCase);
            if (p.Length != 2) return false;
            a = Minutes(p[0]); b = Minutes(p[1]);
            return a >= 0 && b > a;
        }

        static void Set(bool[] day, int a, int b) { for (int i = a / 30; i < 48 && i * 30 < b; i++) day[i] = true; }

        public static int Read(List<string[]> rows, bool[][] week)
        {
            int n = 0;
            // Stundenplan: eine Kopfzeile mit mindestens drei Tagen
            for (int r = 0; r < rows.Count; r++)
            {
                var cols = new Dictionary<int, int>();
                for (int c = 0; c < rows[r].Length; c++) { int d = DayOf(rows[r][c]); if (d >= 0) cols[c] = d; }
                if (cols.Count < 3) continue;
                for (int k = r + 1; k < rows.Count; k++)
                {
                    int a = -1, b = -1;
                    string[] row = rows[k];
                    for (int c = 0; c < row.Length && a < 0; c++)
                    {
                        if (cols.ContainsKey(c)) continue;
                        if (Range(row[c], out a, out b)) break;
                        int t = Minutes(row[c]);
                        if (t >= 0 && c + 1 < row.Length && !cols.ContainsKey(c + 1)) { int u = Minutes(row[c + 1]); if (u > t) { a = t; b = u; } }
                    }
                    if (a < 0) continue;
                    foreach (var kv in cols)
                        if (kv.Key < row.Length && row[kv.Key].Trim().Length > 0) { Set(week[kv.Value], a, b); n++; }
                }
                return n;
            }
            // Liste: Tag und zwei Zeiten in einer Zeile
            foreach (string[] row in rows)
            {
                int d = -1, a = -1, b = -1;
                foreach (string cell in row)
                {
                    if (d < 0) { d = DayOf(cell); if (d >= 0) continue; }
                    int x, y;
                    if (a < 0 && Range(cell, out x, out y)) { a = x; b = y; continue; }
                    int t = Minutes(cell);
                    if (t < 0) continue;
                    if (a < 0) a = t; else if (b < 0 && t > a) b = t;
                }
                if (d >= 0 && a >= 0 && b > a) { Set(week[d], a, b); n++; }
            }
            return n;
        }

        public static List<string[]> Csv(string path)
        {
            var rows = new List<string[]>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                char sep = line.IndexOf('\t') >= 0 ? '\t' : line.IndexOf(';') >= 0 ? ';' : ',';
                var cells = new List<string>();
                foreach (string c in line.Split(sep)) cells.Add(c.Trim().Trim('"').Trim());
                rows.Add(cells.ToArray());
            }
            return rows;
        }

        static string Xml(string s)
        {
            return s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");
        }

        static string Entry(ZipArchive z, string name)
        {
            ZipArchiveEntry e = z.GetEntry(name);
            if (e == null) return null;
            using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd();
        }

        // erstes Blatt einer Excel-Datei, Zeiten als "HH:MM"
        public static List<string[]> Xlsx(string path)
        {
            var rows = new List<string[]>();
            using (ZipArchive z = ZipFile.OpenRead(path))
            {
                var shared = new List<string>();
                string ss = Entry(z, "xl/sharedStrings.xml");
                if (ss != null)
                    foreach (Match si in Regex.Matches(ss, @"<si>(.*?)</si>", RegexOptions.Singleline))
                    {
                        var sb = new StringBuilder();
                        foreach (Match t in Regex.Matches(si.Groups[1].Value, @"<t(?:\s[^>]*)?>(.*?)</t>", RegexOptions.Singleline)) sb.Append(Xml(t.Groups[1].Value));
                        shared.Add(sb.ToString());
                    }
                string sheet = Entry(z, "xl/worksheets/sheet1.xml");
                if (sheet == null)
                    foreach (ZipArchiveEntry e in z.Entries)
                        if (e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)) { sheet = Entry(z, e.FullName); break; }
                if (sheet == null) return rows;
                foreach (Match row in Regex.Matches(sheet, @"<row\b[^>]*>(.*?)</row>", RegexOptions.Singleline))
                {
                    var cells = new List<string>();
                    foreach (Match c in Regex.Matches(row.Groups[1].Value, @"<c\b([^>]*?)(?:/>|>(.*?)</c>)", RegexOptions.Singleline))
                    {
                        string attr = c.Groups[1].Value, inner = c.Groups[2].Value;
                        Match r = Regex.Match(attr, @"\br=""([A-Z]+)\d+""");
                        int col = 0;
                        if (r.Success) foreach (char ch in r.Groups[1].Value) col = col * 26 + (ch - 'A' + 1);
                        col = col > 0 ? col - 1 : cells.Count;
                        while (cells.Count < col) cells.Add("");
                        string type = Regex.Match(attr, @"\bt=""(\w+)""").Groups[1].Value;
                        string v = Xml(Regex.Match(inner, @"<v>(.*?)</v>", RegexOptions.Singleline).Groups[1].Value), text = v;
                        int idx;
                        double num;
                        if (type == "s" && int.TryParse(v, out idx) && idx < shared.Count) text = shared[idx];
                        else if (type == "inlineStr") text = Xml(Regex.Match(inner, @"<t(?:\s[^>]*)?>(.*?)</t>", RegexOptions.Singleline).Groups[1].Value);
                        else if ((type == "" || type == "n") && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out num) && num > 0 && num < 1)
                        {
                            int m = (int)Math.Round(num * 1440);
                            text = (m / 60).ToString("00") + ":" + (m % 60).ToString("00");     // Excel speichert Uhrzeiten als Bruchteil eines Tages
                        }
                        if (cells.Count == col) cells.Add(text); else cells[col] = text;
                    }
                    rows.Add(cells.ToArray());
                }
            }
            return rows;
        }
    }

    // --- ICS (iCalendar) -------------------------------------------------------------------
    // Genug fuer Google, Apple und Outlook: einzelne und wiederkehrende Termine (taeglich, woechentlich,
    // monatlich, jaehrlich), Ausnahmen und verschobene Termine. Ganztaegige Termine zaehlen nicht.
    public static class Ics
    {
        class Prop { public string Name, Value; public Dictionary<string, string> Par = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }

        class Ev
        {
            public string Uid, Rule, Zone, Status;
            public DateTime Start, End;        // in der Zone des Termins
            public bool Utc, AllDay;
            public DateTime? Recurrence;       // lokal
            public List<DateTime> Except = new List<DateTime>();   // lokal
            public List<DateTime> ExceptDays = new List<DateTime>(); // ganze Tage
        }

        static Prop Parse(string line)
        {
            // Name;Param=Wert;Param="Wert:mit:Doppelpunkt":Wert
            bool quote = false;
            int colon = -1;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') quote = !quote;
                else if (line[i] == ':' && !quote) { colon = i; break; }
            }
            if (colon < 0) return null;
            var p = new Prop { Value = line.Substring(colon + 1) };
            string[] head = Regex.Split(line.Substring(0, colon), @";(?=(?:[^""]*""[^""]*"")*[^""]*$)");
            p.Name = head[0].Trim().ToUpperInvariant();
            for (int i = 1; i < head.Length; i++)
            {
                int eq = head[i].IndexOf('=');
                if (eq > 0) p.Par[head[i].Substring(0, eq).Trim()] = head[i].Substring(eq + 1).Trim('"');
            }
            return p;
        }

        // "20261209T080000Z", "20261209T080000", "20261209"
        static bool Time(string v, out DateTime t, out bool utc, out bool date)
        {
            v = (v ?? "").Trim();
            utc = v.EndsWith("Z", StringComparison.OrdinalIgnoreCase);
            date = v.Length == 8;
            string s = utc ? v.Substring(0, v.Length - 1) : v;
            return DateTime.TryParseExact(s, date ? "yyyyMMdd" : s.Length == 13 ? "yyyyMMdd'T'HHmm" : "yyyyMMdd'T'HHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        static readonly Dictionary<string, string> Iana = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Europe/London", "GMT Standard Time" }, { "Europe/Dublin", "GMT Standard Time" }, { "Europe/Lisbon", "GMT Standard Time" },
            { "Europe/Helsinki", "FLE Standard Time" }, { "Europe/Athens", "GTB Standard Time" }, { "Europe/Istanbul", "Turkey Standard Time" },
            { "Europe/Moscow", "Russian Standard Time" }, { "America/New_York", "Eastern Standard Time" }, { "America/Chicago", "Central Standard Time" },
            { "America/Denver", "Mountain Standard Time" }, { "America/Los_Angeles", "Pacific Standard Time" }, { "Asia/Tokyo", "Tokyo Standard Time" },
            { "UTC", "UTC" }, { "Etc/UTC", "UTC" }, { "GMT", "UTC" }, { "Etc/GMT", "UTC" },
        };

        static TimeZoneInfo FindZone(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
            string win;
            if (!Iana.TryGetValue(id, out win))
            {
                // Mitteleuropa (Zuerich, Wien, Berlin, ...) wie Westeuropa
                if (id.StartsWith("Europe/", StringComparison.OrdinalIgnoreCase)) win = "W. Europe Standard Time";
                else return null;
            }
            try { return TimeZoneInfo.FindSystemTimeZoneById(win); } catch { return null; }
        }

        // Zeit in der Zone des Termins -> Ortszeit dieses PCs
        static DateTime Local(DateTime t, bool utc, string zone)
        {
            if (utc) return DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime();
            TimeZoneInfo z = FindZone(zone);
            if (z == null) return t;                                    // unbekannt: so, wie es steht
            try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(t, DateTimeKind.Unspecified), z, TimeZoneInfo.Local); }
            catch { return t; }
        }

        // "PT1H30M", "P1D", "PT45M"
        static TimeSpan Duration(string v)
        {
            Match m = Regex.Match(v ?? "", @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$");
            if (!m.Success) return TimeSpan.Zero;
            Func<int, int> g = delegate(int i) { return m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0; };
            var d = new TimeSpan(g(2) * 7 + g(3), g(4), g(5), g(6));
            return m.Groups[1].Value == "-" ? -d : d;
        }

        static List<Ev> Read(string text)
        {
            var list = new List<Ev>();
            string all = text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n ", "").Replace("\n\t", "");
            Ev ev = null;
            bool hasEnd = false;
            TimeSpan dur = TimeSpan.Zero;
            foreach (string line in all.Split('\n'))
            {
                Prop p = Parse(line);
                if (p == null) continue;
                if (p.Name == "BEGIN" && p.Value.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase)) { ev = new Ev(); hasEnd = false; dur = TimeSpan.Zero; continue; }
                if (ev == null) continue;
                if (p.Name == "END" && p.Value.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hasEnd) ev.End = ev.Start + dur;
                    if (ev.Start != DateTime.MinValue && !ev.AllDay && ev.End > ev.Start && ev.Status != "CANCELLED") list.Add(ev);
                    else if (ev.Status == "CANCELLED" && ev.Recurrence != null) { ev.End = ev.Start; list.Add(ev); }   // abgesagter Einzeltermin einer Serie
                    ev = null;
                    continue;
                }
                DateTime t; bool utc, date;
                string zone;
                p.Par.TryGetValue("TZID", out zone);
                switch (p.Name)
                {
                    case "UID": ev.Uid = p.Value.Trim(); break;
                    case "STATUS": ev.Status = p.Value.Trim().ToUpperInvariant(); break;
                    case "RRULE": ev.Rule = p.Value.Trim(); break;
                    case "DURATION": dur = Duration(p.Value.Trim()); break;
                    case "DTSTART":
                        if (Time(p.Value, out t, out utc, out date)) { ev.Start = t; ev.Utc = utc; ev.Zone = zone; ev.AllDay = date; }
                        break;
                    case "DTEND":
                        if (Time(p.Value, out t, out utc, out date)) { ev.End = t; hasEnd = true; }
                        break;
                    case "RECURRENCE-ID":
                        if (Time(p.Value, out t, out utc, out date)) ev.Recurrence = Local(t, utc, zone);
                        break;
                    case "EXDATE":
                        foreach (string v in p.Value.Split(','))
                            if (Time(v, out t, out utc, out date)) { if (date) ev.ExceptDays.Add(t.Date); else ev.Except.Add(Local(t, utc, zone)); }
                        break;
                }
            }
            return list;
        }

        static Dictionary<string, string> Rule(string r)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in (r ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) d[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim().ToUpperInvariant();
            }
            return d;
        }

        static readonly string[] Wd = { "MO", "TU", "WE", "TH", "FR", "SA", "SU" };

        // Anfangszeiten einer Serie in der Zone des Termins
        static IEnumerable<DateTime> Starts(Ev e, DateTime until)
        {
            if (e.Rule == null) { yield return e.Start; yield break; }
            var r = Rule(e.Rule);
            string freq, v;
            r.TryGetValue("FREQ", out freq);
            int interval = r.TryGetValue("INTERVAL", out v) && int.TryParse(v, out interval) && interval > 0 ? interval : 1;
            int count = r.TryGetValue("COUNT", out v) && int.TryParse(v, out count) ? count : int.MaxValue;
            DateTime end = until;
            if (r.TryGetValue("UNTIL", out v))
            {
                DateTime u; bool utc, date;
                if (Time(v, out u, out utc, out date))
                {
                    if (date) u = u.AddDays(1).AddTicks(-1);
                    else if (utc && !e.Utc) { DateTime loc = DateTime.SpecifyKind(u, DateTimeKind.Utc).ToLocalTime(); TimeZoneInfo z = FindZone(e.Zone); u = z == null ? loc : TimeZoneInfo.ConvertTime(loc, TimeZoneInfo.Local, z); }
                    if (u < end) end = u;
                }
            }
            var days = new List<int>();
            if (r.TryGetValue("BYDAY", out v))
                foreach (string d in v.Split(','))
                {
                    int i = Array.IndexOf(Wd, Regex.Replace(d, @"^[+-]?\d+", ""));
                    if (i >= 0 && !days.Contains(i)) days.Add(i);
                }
            days.Sort();
            int n = 0, guard = 0;
            switch (freq)
            {
                case "DAILY":
                    for (DateTime t = e.Start; t <= end && n < count && guard++ < 20000; t = t.AddDays(interval))
                        if (days.Count == 0 || days.Contains(((int)t.DayOfWeek + 6) % 7)) { n++; yield return t; }
                    break;
                case "WEEKLY":
                    if (days.Count == 0) days.Add(((int)e.Start.DayOfWeek + 6) % 7);
                    DateTime week = e.Start.Date.AddDays(-(((int)e.Start.DayOfWeek + 6) % 7)) + e.Start.TimeOfDay;
                    for (; week <= end && n < count && guard++ < 5000; week = week.AddDays(7 * interval))
                        foreach (int d in days)
                        {
                            DateTime t = week.AddDays(d);
                            if (t < e.Start) continue;
                            if (t > end || n >= count) yield break;
                            n++;
                            yield return t;
                        }
                    break;
                case "MONTHLY":
                    for (int k = 0; n < count && guard++ < 2000; k += interval)
                    {
                        DateTime t = e.Start.AddMonths(k);
                        if (t > end) break;
                        if (t.Day == e.Start.Day) { n++; yield return t; }
                    }
                    break;
                case "YEARLY":
                    for (int k = 0; n < count && guard++ < 200; k += interval)
                    {
                        DateTime t = e.Start.AddYears(k);
                        if (t > end) break;
                        n++;
                        yield return t;
                    }
                    break;
                default: yield return e.Start; break;
            }
        }

        // alle Termine zwischen from und to, als Ortszeit
        public static List<KeyValuePair<DateTime, DateTime>> Events(string text, DateTime from, DateTime to)
        {
            var result = new List<KeyValuePair<DateTime, DateTime>>();
            List<Ev> all = Read(text);
            // verschobene oder abgesagte Einzeltermine: UID -> Anfangszeiten, die ersetzt werden
            var moved = new Dictionary<string, List<DateTime>>();
            foreach (Ev e in all)
                if (e.Recurrence != null && e.Uid != null)
                {
                    List<DateTime> l;
                    if (!moved.TryGetValue(e.Uid, out l)) moved[e.Uid] = l = new List<DateTime>();
                    l.Add(e.Recurrence.Value);
                }
            foreach (Ev e in all)
            {
                try { Add(e, moved, from, to, result); }
                catch (Exception) { }                                   // ein seltsamer Termin bricht nicht alles ab
            }
            return result;
        }

        static void Add(Ev e, Dictionary<string, List<DateTime>> moved, DateTime from, DateTime to, List<KeyValuePair<DateTime, DateTime>> result)
        {
            {
                if (e.Status == "CANCELLED") return;
                TimeSpan len = e.End - e.Start;
                List<DateTime> skip;
                if (e.Recurrence != null || e.Uid == null || !moved.TryGetValue(e.Uid, out skip)) skip = null;
                // Serie in der eigenen Zone durchgehen, damit Sommerzeit stimmt; etwas Reserve fuer Zeitzonen
                foreach (DateTime st in Starts(e, to.AddDays(2)))
                {
                    DateTime s = Local(st, e.Utc, e.Zone), en = Local(st + len, e.Utc, e.Zone);
                    if (en <= from) continue;
                    if (s >= to) { if (e.Rule != null && st > to.AddDays(1)) break; continue; }
                    if (Near(e.Except, s) || e.ExceptDays.Contains(s.Date) || (skip != null && Near(skip, s))) continue;
                    result.Add(new KeyValuePair<DateTime, DateTime>(s, en));
                }
            }
        }

        static bool Near(List<DateTime> list, DateTime t)
        {
            foreach (DateTime x in list)
                if (Math.Abs((x - t).TotalMinutes) < 1) return true;
            return false;
        }
    }
}
