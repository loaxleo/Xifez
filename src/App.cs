// Xifez (Zefix rueckwaerts) - ein Kreuz rollt herein und schliesst Tabs, die nichts mit Schule oder Studium zu tun haben.
// Wird beim Installieren auf dem PC gebaut (C# 5, .NET Framework 4).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;
using LoaleoZeiten;

[assembly: AssemblyTitle("Xifez")]
[assembly: AssemblyProduct("Xifez")]
[assembly: AssemblyCompany("loaleo")]

namespace XifezApp
{
    static class App
    {
        public const string Version = "1.9.0";
        public const string Name = "Xifez";
        public const string Repo = "loaxleo/Xifez";
        public static readonly string Exe = Application.ExecutablePath;
        public static readonly string Dir = Path.GetDirectoryName(Application.ExecutablePath);
        public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
        public static string InDir(string f) { return Path.Combine(Dir, f); }
        public static string InData(string f) { return Path.Combine(Data, f); }

        static readonly object logLock = new object();
        public static void Log(string where, Exception ex)
        {
            try
            {
                lock (logLock)
                {
                    Directory.CreateDirectory(Data);
                    string f = InData("protokoll.txt");
                    if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + where + ": " + ex.GetType().Name + " " + ex.Message + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    static class Settings
    {
        static Dictionary<string, string> all;
        static readonly object gate = new object();
        static string FilePath { get { return App.InData("einstellungen.ini"); } }

        static void Load()
        {
            if (all != null) return;
            all = new Dictionary<string, string>();
            try
            {
                foreach (string l in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = l.IndexOf('=');
                    if (i > 0) all[l.Substring(0, i)] = l.Substring(i + 1);
                }
            }
            catch { }
        }

        public static string Get(string key, string def)
        {
            lock (gate) { Load(); string v; return all.TryGetValue(key, out v) ? v : def; }
        }

        public static int Int(string key, int def) { int v; return int.TryParse(Get(key, ""), out v) ? v : def; }

        public static void Set(string key, string value)
        {
            lock (gate)
            {
                Load();
                all[key] = value;
                try
                {
                    Directory.CreateDirectory(App.Data);
                    var sb = new StringBuilder();
                    foreach (var kv in all) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                    File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("einstellungen", ex); }
            }
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        static readonly uint Me = (uint)Process.GetCurrentProcess().Id;
        public static bool Mine(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p == Me; }

        // vorderstes Fenster; liegt Xifez selbst vorne, zaehlt das Fenster dahinter
        public static IntPtr Front()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero || !Mine(h)) return h;
            for (int i = 0; i < 500 && h != IntPtr.Zero; i++)
            {
                h = GetWindow(h, 2);
                if (h == IntPtr.Zero || Mine(h) || !IsWindowVisible(h) || IsIconic(h) || Title(h).Length == 0) continue;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) continue;
                return h;
            }
            return IntPtr.Zero;
        }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);

        // alle sichtbaren Fenster mit Titel, ausser Xifez, vorderstes zuerst
        public static List<IntPtr> Windows()
        {
            var r = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                int cloaked;
                if (IsWindowVisible(h) && !Mine(h) && Title(h).Length > 0 && !(DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0)) r.Add(h);
                return r.Count < 40;
            }, IntPtr.Zero);
            return r;
        }
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        // zweiter Bildschirm oder Beamer, auch wenn er nur dupliziert
        public static bool Beamer { get { try { uint p, m; return GetDisplayConfigBufferSizes(2, out p, out m) == 0 && p > 1; } catch (Exception) { return false; } } }
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int Size, Width, Height; public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }

        public static string Title(IntPtr h)
        {
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
    }

    // ==========================================================================
    // Browser: Adresse lesen, Tab finden, Tab schliessen (Windows-Bedienungshilfen)
    // ==========================================================================
    class Page
    {
        public IntPtr Window;
        public string Host, Title, Url;
        public AutomationElement Tab;
        public bool App;                            // ganzes Programmfenster statt Tab
        public Kind Kind;
    }

    class Browser
    {
        static readonly HashSet<string> Known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "brave", "chrome", "msedge", "firefox", "vivaldi", "opera", "chromium", "zen", "librewolf" };

        IntPtr window;
        AutomationElement address;
        string lastTitle, lastHost, lastUrl;
        DateTime nextSearch = DateTime.MinValue;

        static string ProcessName(IntPtr h)
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch (Exception) { return ""; }
        }

        IntPtr appWindow;
        bool appHasTabs;

        // Programmfenster einer Social-Media-App oder null
        Page AsApp(IntPtr h, string process, string title, bool browser)
        {
            if (title.Length == 0 || (browser && Sites.HasBrowserName(title))) return null;
            bool store = process.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) || process.Equals("WWAHost", StringComparison.OrdinalIgnoreCase);
            Sites s = Guard.LoadSites();
            string host = s.AppHost(process, title, browser || store);
            if (host == null || s.Of(host) != Kind.Social) return null;
            if (browser)
            {
                // zur Sicherheit: Ein Fenster mit Tabs ist nie eine App
                if (h != appWindow) { appHasTabs = Find(AutomationElement.FromHandle(h), ControlType.TabItem).Count > 0; appWindow = h; }
                if (appHasTabs) return null;
            }
            return new Page { Window = h, Host = host, Title = title, App = true };
        }

        // Elemente der Browser-Leiste, ohne in die Webseite selbst hineinzugehen
        static List<AutomationElement> Find(AutomationElement root, ControlType type)
        {
            var found = new List<AutomationElement>();
            var queue = new Queue<KeyValuePair<AutomationElement, int>>();
            queue.Enqueue(new KeyValuePair<AutomationElement, int>(root, 0));
            TreeWalker walk = TreeWalker.ControlViewWalker;
            int seen = 0;
            while (queue.Count > 0 && seen < 900)
            {
                var item = queue.Dequeue();
                AutomationElement c;
                try { c = walk.GetFirstChild(item.Key); } catch (Exception) { continue; }
                while (c != null && seen < 900)
                {
                    seen++;
                    try
                    {
                        ControlType t = c.Current.ControlType;
                        if (t == type) found.Add(c);
                        if (t != ControlType.Document && t != ControlType.TabItem && item.Value < 16)
                            queue.Enqueue(new KeyValuePair<AutomationElement, int>(c, item.Value + 1));
                    }
                    catch (Exception) { }
                    try { c = walk.GetNextSibling(c); } catch (Exception) { c = null; }
                }
            }
            return found;
        }

        static string Value(AutomationElement e)
        {
            object p;
            return e.TryGetCurrentPattern(ValuePattern.Pattern, out p) ? ((ValuePattern)p).Current.Value : null;
        }

        // Seiten und Apps, die gerade offen sind: aktiver Tab jedes Browserfensters und bekannte Apps
        public static List<string> OpenHosts()
        {
            var r = new List<string>();
            Sites s = Guard.LoadSites();
            foreach (IntPtr h in Native.Windows())
            {
                string process = ProcessName(h), title = Native.Title(h), host = null;
                bool browser = Known.Contains(process);
                bool store = process.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) || process.Equals("WWAHost", StringComparison.OrdinalIgnoreCase);
                if (!browser || !Sites.HasBrowserName(title)) host = s.AppHost(process, title, browser || store);
                if (host == null && browser)
                    try
                    {
                        AutomationElement best = null;
                        double width = 0;
                        foreach (AutomationElement e in Find(AutomationElement.FromHandle(h), ControlType.Edit))
                        {
                            System.Windows.Rect b = e.Current.BoundingRectangle;
                            if (!b.IsEmpty && b.Width > width) { width = b.Width; best = e; }
                        }
                        if (best != null) host = Sites.Host(Value(best));
                    }
                    catch (Exception) { }
                if (host != null && !r.Contains(host)) r.Add(host);
                if (r.Count >= 8) break;
            }
            return r;
        }

        // Seite im Vordergrund oder null
        public Page Current()
        {
            IntPtr h = Native.Front();
            if (h == IntPtr.Zero) return null;
            string process = ProcessName(h);
            bool browser = Known.Contains(process);
            Page app = AsApp(h, process, Native.Title(h), browser);
            if (app != null || !browser) return app;
            if (h != window) { window = h; address = null; lastHost = null; lastTitle = null; nextSearch = DateTime.MinValue; }
            string title = Native.Title(h), host = null;
            // mit Browser-Erweiterung: der Browser sagt selbst, welcher Tab offen ist
            string ext = Bridge.Url(process);
            if (ext != null) { lastUrl = ext; lastTitle = title; lastHost = Sites.Host(ext); return new Page { Window = h, Host = lastHost, Title = title, Url = ext }; }
            bool typing = false, read = false;
            try
            {
                if (address == null && DateTime.Now >= nextSearch)
                {
                    nextSearch = DateTime.Now.AddSeconds(3);
                    double best = 0;
                    foreach (AutomationElement e in Find(AutomationElement.FromHandle(h), ControlType.Edit))
                    {
                        System.Windows.Rect r = e.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Width > best) { best = r.Width; address = e; }     // die Adressleiste ist das breiteste Feld
                    }
                }
                if (address != null)
                {
                    typing = address.Current.HasKeyboardFocus;
                    if (!typing) { lastUrl = Value(address); host = Sites.Host(lastUrl); read = true; }
                }
            }
            catch (Exception) { address = null; }
            // Vollbild oder Cursor in der Adressleiste: solange der Titel gleich ist, ist es dieselbe Seite
            if (!read) host = title == lastTitle ? lastHost : null;
            else { lastTitle = title; lastHost = host; }
            return new Page { Window = h, Host = host, Title = title, Url = lastUrl };
        }

        public static AutomationElement ActiveTab(IntPtr h)
        {
            try
            {
                foreach (AutomationElement e in Find(AutomationElement.FromHandle(h), ControlType.TabItem))
                {
                    object p;
                    if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p) && ((SelectionItemPattern)p).Current.IsSelected) return e;
                }
            }
            catch (Exception ex) { App.Log("tab", ex); }
            return null;
        }

        public static bool Alive(AutomationElement tab)
        {
            try { return !tab.Current.BoundingRectangle.IsEmpty; } catch (Exception) { return false; }
        }

        // Schliesst genau diesen Tab. Nur, wenn er noch aktiv ist und das Fenster vorne liegt.
        // "same" prueft die Adresse, nicht den Titel: "(1) Instagram" aendert sich staendig.
        public static void Close(IntPtr h, AutomationElement tab, Func<bool> same, string host)
        {
            if (Native.Front() != h || !same()) return;
            if (Bridge.Close(host))
            {
                for (int i = 0; i < 10; i++) { Thread.Sleep(80); if (!same()) return; }
            }
            if (tab != null)
            {
                try
                {
                    object p;
                    if (!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p) || !((SelectionItemPattern)p).Current.IsSelected) return;
                    // der Knopf ganz rechts im Tab ist das Schliessen-Kreuz (links davon kann der Ton-Knopf sein)
                    AutomationElement button = null;
                    double right = 0;
                    foreach (AutomationElement b in Find(tab, ControlType.Button))
                    {
                        System.Windows.Rect r = b.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Right > right) { right = r.Right; button = b; }
                    }
                    System.Windows.Rect tr = tab.Current.BoundingRectangle;
                    if (button != null && tr.Width > tr.Height * 2.5 && right > tr.Right - tr.Height && button.TryGetCurrentPattern(InvokePattern.Pattern, out p))
                    {
                        ((InvokePattern)p).Invoke();
                        for (int i = 0; i < 8; i++)
                        {
                            Thread.Sleep(80);
                            if (!Alive(tab) || !same()) return;
                        }
                    }
                }
                catch (Exception ex) { App.Log("schliessen", ex); if (!Alive(tab)) return; }
            }
            // Ersatzweg: Strg+W, aber nur ins richtige Fenster mit derselben Seite
            if (Native.Front() != h || !same()) return;
            if (Native.GetForegroundWindow() != h) { Native.SetForegroundWindow(h); Thread.Sleep(120); }
            if (Native.GetForegroundWindow() != h) return;
            Native.keybd_event(0x11, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0x57, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0x57, 0, 2, UIntPtr.Zero);
            Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }
    }

    // ==========================================================================
    // WLAN-Name ueber die Windows-Netzwerkliste (braucht keine Standort-Freigabe)
    // ==========================================================================
    static class Net
    {
        public static List<string> Connected()
        {
            var r = new List<string>();
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
                dynamic m = Activator.CreateInstance(t);
                foreach (dynamic n in m.GetNetworks(1)) r.Add((string)n.GetName());
            }
            catch (Exception ex) { App.Log("netzwerk", ex); }
            return r;
        }
    }

    // ==========================================================================
    // Die Buehne: ein durchsichtiges Fenster ueber allem, durch das man hindurchklickt
    // ==========================================================================
    class Stage : Form
    {
        const int Cell = 180;                       // Bildgroesse im Bogen (10 x 10)
        public int Act;
        public Rectangle Tab, Screen0;              // in Bildschirmpunkten
        public Rectangle Cover;                     // der echte Tab, kann schmaler sein (eingeklappt)
        public Bitmap Picture;                      // Bild des Tabs
        public Color Strip = Color.Empty;           // deckt den echten Tab zu, bis er weg ist
        public Action OnImpact;                     // schliesst den echten Tab
        double zoom = 1;                            // klein, normal, riesig
        Bitmap sheet, canvas;
        IntPtr dib, dc, old;
        Rectangle dirty;

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000;   // LAYERED, TRANSPARENT, TOPMOST, TOOLWINDOW, NOACTIVATE
                return p;
            }
        }

        Stage()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        // spielt eine Aktion in einem eigenen Thread und wartet, bis sie fertig ist
        public static void Play(int act, Rectangle tab, Rectangle cover, Rectangle screen, Bitmap picture, Color strip, Action onImpact)
        {
            var th = new Thread(delegate()
            {
                try
                {
                    using (var s = new Stage { Act = act, Tab = tab, Cover = cover, Screen0 = screen, Picture = picture, Strip = strip, OnImpact = onImpact }) s.Run();
                }
                catch (Exception ex) { App.Log("buehne", ex); }
            });
            th.SetApartmentState(ApartmentState.STA);
            th.IsBackground = true;
            th.Start();
            th.Join();
        }

        // Platz und Richtung: kommt von der naeheren Seite. Ist dort kein Platz zum Stehen,
        // rutscht der Tab ein Stueck in die Seite hinein.
        static Space MakeSpace(Rectangle tab, Rectangle scr, double k, out bool mirror, out double shift, int act)
        {
            double left = (tab.Left - scr.Left) / k, right = (scr.Right - tab.Right) / k;
            const double need = 92;
            mirror = right < left;
            if (mirror) { double h = left; left = right; right = h; }
            shift = Math.Max(0, need - left);
            var s = new Space { W = tab.Width / k };
            s.Left = s.L - left - shift;
            s.Right = s.R + right - shift;
            return s;
        }

        void Run()
        {
            zoom = new[] { 0.7, 1, 1.8 }[Math.Max(0, Math.Min(2, Settings.Int("groesse", 1)))];
            double k = Math.Max(0.7, Tab.Height / 32.0) * zoom;
            bool mirror; double shift;
            int wide = (int)(Tab.Width * zoom);
            Space sp = MakeSpace(new Rectangle(Tab.Left + (Tab.Width - wide) / 2, Tab.Top, wide, Tab.Height), Screen0, k, out mirror, out shift, Act);
            // oben zu wenig Platz (Fenster maximiert): der Tab plumpst zuerst ein Stueck herunter
            double above = (Tab.Bottom - Screen0.Top) / k;
            double drop = Math.Max(0, Acts.Head[Act] - above);
            sp.Below = (Screen0.Bottom - Tab.Bottom) / k - drop;
            double ground = Tab.Bottom + drop * k, mid = Tab.Left + Tab.Width / 2.0 + (mirror ? -shift : shift) * k;

            using (var img = new Bitmap(App.InDir("xifez.png")))
            {
                sheet = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(sheet)) Theme.Tint(g, img, new Rectangle(0, 0, img.Width, img.Height), new Rectangle(0, 0, img.Width, img.Height));
            }
            MakeCanvas(Screen0.Width, Screen0.Height);
            Location = Screen0.Location;
            IntPtr hwnd = Handle;
            bool shown = false, hit = false;
            double start = Acts.Start(Act, sp), hitTime = 0;
            Stopwatch w = Stopwatch.StartNew();
            while (true)
            {
                double t = start + w.Elapsed.TotalSeconds;
                Pose p = Acts.At(Act, t, sp);
                if (!hit && t >= Acts.Impact[Act])
                {
                    hit = true; hitTime = t;
                    if (OnImpact != null) { Action a = OnImpact; ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch (Exception ex) { App.Log("treffer", ex); } }); }
                }
                if (Acts.Done(Act, t, p, sp, above + drop)) break;
                using (Graphics g = Graphics.FromImage(canvas)) Draw(g, p, t, k, drop, shift, mirror, ground, mid, sp, !hit || t < hitTime + 0.35);
                Push(hwnd);
                if (!shown) { Show(); shown = true; }
                Application.DoEvents();
                if (Native.DwmFlush() != 0) Thread.Sleep(12);
            }
        }

        void Draw(Graphics g, Pose p, double t, double k, double drop, double shift, bool mirror, double ground, double mid, Space sp, bool cover)
        {
            g.ResetTransform();
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var none = new SolidBrush(Color.FromArgb(0, 0, 0, 0))) if (!dirty.IsEmpty) g.FillRectangle(none, dirty);
            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF box = RectangleF.Empty;
            int dir = mirror ? -1 : 1;
            float ox = Screen0.Left, oy = Screen0.Top;

            // der Tab faellt auf den Boden, mit kleinem Huepfer
            double fall = Math.Max(0, Math.Min(1, (t - 0.05) / 0.4));
            double bounce = fall < 0.6 ? (fall / 0.6) * (fall / 0.6) : 1 - 0.12 * Math.Sin(Math.PI * (fall - 0.6) / 0.4);
            bool moved = t > 0.05;

            if (cover && moved && Strip != Color.Empty && Act != Acts.Peek)
            {
                var r = new RectangleF(Cover.Left - ox, Cover.Top - oy, Cover.Width, Cover.Height);
                using (var b = new SolidBrush(Strip)) g.FillRectangle(b, r);
                box = r;
            }
            if (p.Tab.On && (moved || Strip == Color.Empty))
            {
                double cx = mid + dir * (p.Tab.X - shift * (1 - fall)) * k;
                float grow = (float)(1 + (zoom - 1) * fall), tw = Tab.Width * grow, th = Tab.Height * grow;
                double cy = ground - (p.Tab.Y + drop * (1 - bounce)) * k - th / 2 * p.Tab.SY;
                g.TranslateTransform((float)cx - ox, (float)cy - oy);
                g.RotateTransform((float)(dir * p.Tab.R));
                g.ScaleTransform((float)p.Tab.SX, (float)p.Tab.SY);
                // eingeklappter Tab: klappt beim Herausrutschen auf
                float part = fall < 1 && Cover.Width < Tab.Width ? (Cover.Width + (Tab.Width - Cover.Width) * (float)fall) / Tab.Width : 1;
                float from = Cover.Left > Tab.Left ? 1 - part : 0;
                g.DrawImage(Picture, new RectangleF(-tw / 2 + tw * from, -th / 2, tw * part, th),
                            new RectangleF(Picture.Width * from, 0, Picture.Width * part, Picture.Height), GraphicsUnit.Pixel);
                g.ResetTransform();
                float rad = (float)Math.Sqrt(tw * tw * p.Tab.SX * p.Tab.SX + th * th) / 2 + 2;
                float vy = Math.Abs(p.Tab.R) < 0.01 ? th / 2 + 2 : rad;
                box = Union(box, new RectangleF((float)cx - ox - rad, (float)cy - oy - vy, rad * 2, vy * 2));
            }
            foreach (Sprite s in p.Sprites)
            {
                if (s.X < sp.Left - 60 || s.X > sp.Right + 60) continue;
                float x = (float)(mid + dir * (s.X - sp.C) * k) - ox, y = (float)(ground - s.Y * s.SY * k) - oy, c = (float)(100 * k);
                g.TranslateTransform(x, y);
                g.RotateTransform((float)(dir * s.R));
                g.ScaleTransform((float)(dir * s.M * s.SX * s.S), (float)(s.SY * s.S));
                g.DrawImage(sheet, new RectangleF(-c / 2, -c / 2, c, c), new RectangleF(s.F % 10 * Cell, s.F / 10 * Cell, Cell, Cell), GraphicsUnit.Pixel);
                g.ResetTransform();
                float q = (float)(c * 0.75 * s.S * Math.Max(s.SX, s.SY));
                box = Union(box, new RectangleF(x - q, y - q, q * 2, q * 2));
            }
            foreach (Speck s in p.Specks)
            {
                float x = (float)(mid + dir * (s.X - sp.C) * k) - ox, y = (float)(ground - s.Y * k) - oy, c = (float)(6 * k);
                g.TranslateTransform(x, y);
                g.RotateTransform((float)s.R);
                using (var b = new SolidBrush(Color.FromArgb(98, 101, 109))) g.FillRectangle(b, -c / 2, -c / 2, c, c);
                g.ResetTransform();
                box = Union(box, new RectangleF(x - c, y - c, c * 2, c * 2));
            }
            Rectangle now = Rectangle.Intersect(Rectangle.Ceiling(box), new Rectangle(0, 0, canvas.Width, canvas.Height));
            if (now.Width < 1 || now.Height < 1) now = new Rectangle(0, 0, 1, 1);
            now.Inflate(2, 2);
            dirty = Rectangle.Intersect(now, new Rectangle(0, 0, canvas.Width, canvas.Height));
        }

        static RectangleF Union(RectangleF a, RectangleF b) { return a.IsEmpty ? b : RectangleF.Union(a, b); }

        void MakeCanvas(int w, int h)
        {
            var bi = new Native.BITMAPINFOHEADER { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
            IntPtr bits, screen = Native.GetDC(IntPtr.Zero);
            dc = Native.CreateCompatibleDC(screen);
            dib = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
            Native.ReleaseDC(IntPtr.Zero, screen);
            if (dib == IntPtr.Zero) throw new Exception("Kein Speicher fuer die Buehne");
            old = Native.SelectObject(dc, dib);
            canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        }

        // zeigt nur den Ausschnitt, in dem etwas passiert
        void Push(IntPtr hwnd)
        {
            var pos = new Native.POINT(Screen0.Left + dirty.Left, Screen0.Top + dirty.Top);
            var size = new Native.SIZE(dirty.Width, dirty.Height);
            var src = new Native.POINT(dirty.Left, dirty.Top);
            var blend = new Native.BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref pos, ref size, dc, ref src, 0, ref blend, 2);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (canvas != null) canvas.Dispose();
                if (sheet != null) sheet.Dispose();
                if (dc != IntPtr.Zero) { Native.SelectObject(dc, old); Native.DeleteDC(dc); dc = IntPtr.Zero; }
                if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            }
            base.Dispose(disposing);
        }
    }

    // ==========================================================================
    // Der Waechter: schaut jede Sekunde, welche Seite vorne ist
    // ==========================================================================
    static class Guard
    {
        public static volatile string State = "Schläft", Hint = "Nicht im Lern-WLAN";
        public static Action<Page> Closed;                       // eine andere Seite wurde geschlossen: "Doch wichtig" anbieten
        public static volatile bool Awake;
        // von Hand: Klick auf das Kreuz. Wach gilt ueberall bis zum naechsten Klick (spaetestens 4 Uhr frueh),
        // Schlafen bis zum naechsten Zeitfenster. Pomodoro laeuft, bis man es ausschaltet.
        static DateTime wakeUntil, sleepUntil, pomodoro = DateTime.MaxValue, lastUpdate = DateTime.Now;
        static bool working;
        static List<string> nets = new List<string>();
        static readonly object stateLock = new object();
        public static Action<string> Say;                        // kleine Meldung beim Wechsel
        public static volatile bool Pomo, Off;                   // Off = schlaeft von Hand

        public static void Click()
        {
            lock (stateLock)
            {
                DateTime now = DateTime.Now;
                bool sleep = Pomo || Awake;
                pomodoro = DateTime.MaxValue;
                wakeUntil = sleepUntil = DateTime.MinValue;
                if (sleep)
                {
                    int n = On(now).NextStart(now.Hour * 60 + now.Minute);
                    sleepUntil = now.Date.AddMinutes(n < 0 ? 1440 : n);
                }
                else wakeUntil = now.Date.AddHours(now.Hour < 4 ? 4 : 28);
            }
            Refresh();
        }

        // Etsik-Fokus an oder aus (Schalter in Etsik): wach bis zum Ausschalten, danach wieder nach Plan
        public static void External(bool on)
        {
            lock (stateLock)
            {
                DateTime now = DateTime.Now;
                sleepUntil = DateTime.MinValue;
                wakeUntil = on ? now.Date.AddHours(now.Hour < 4 ? 4 : 28) : DateTime.MinValue;
            }
            Refresh();
        }

        // Schalter "Etsik-Fokus mitschalten": wach = Etsik stumm, sonst nicht
        static bool? sentEtsik;
        static void TellEtsik()
        {
            bool want = Awake && Flag("etsik");
            if (sentEtsik == null && !want) { sentEtsik = false; return; }   // nichts ausschalten, was wir nicht eingeschaltet haben
            if (sentEtsik == want) return;
            sentEtsik = want;
            if (!File.Exists(Zeiten.EtsikExe)) return;
            try { Process.Start(new ProcessStartInfo(Zeiten.EtsikExe, "--fokus " + (want ? "on" : "off")) { UseShellExecute = false, CreateNoWindow = true }); }
            catch (Exception ex) { App.Log("etsik", ex); }
        }

        public static void TogglePomodoro()
        {
            lock (stateLock)
            {
                bool start = pomodoro == DateTime.MaxValue;
                pomodoro = start ? DateTime.Now : DateTime.MaxValue;
                working = start;
                wakeUntil = sleepUntil = DateTime.MinValue;
            }
            Refresh();
        }

        // rechnet aus, ob Xifez gerade wacht
        public static void Refresh()
        {
            string say = null;
            lock (stateLock)
            {
                DateTime now = DateTime.Now;
                Sites s = LoadSites();
                string school = null;
                foreach (string n in nets) if (s.IsSchool(n)) { school = n; break; }
                Network = school ?? (nets.Count > 0 ? nets[0] : null);
                string where = school ?? (Everywhere ? "überall" : null);
                int m = now.Hour * 60 + now.Minute;
                Day today = On(now);
                // Laptop war laenger zugeklappt: Pomodoro ist vorbei
                if (Math.Abs((now - lastUpdate).TotalMinutes) > 10) pomodoro = DateTime.MaxValue;
                lastUpdate = now;
                bool on = false, off = false;
                Pomo = pomodoro != DateTime.MaxValue;
                if (Pomo)
                {
                    var p = new Pomodoro((now - pomodoro).TotalSeconds);
                    on = p.Working;
                    State = (on ? "Fokus  " : "Pause  ") + p.Clock;
                    Hint = "Runde " + p.Round;
                    if (on != working) { working = on; say = on ? "Weiter geht's, 25 Minuten Fokus" : "5 Minuten frei"; }
                }
                else if (now < sleepUntil) { State = "Schläft"; Hint = sleepUntil.Date > now.Date ? "bis morgen" : "bis " + sleepUntil.ToString("HH:mm"); off = true; }
                else if (now < wakeUntil) { State = "Wacht"; Hint = "bis du klickst"; on = true; }
                else if (where == null) { State = "Schläft"; Hint = "Nicht im Lern-WLAN"; }
                else if (!Flag("beamer") && Native.Beamer) { State = "Schläft"; Hint = "Zweiter Bildschirm"; }
                else if (FreeToday) { State = "Freizeit"; Hint = "den ganzen Tag"; }
                else if (today.Awake(m)) { State = "Wacht"; Hint = where; on = true; }
                else { State = "Freizeit"; int n = today.Next(m); Hint = n < 0 ? "heute fertig" : "bis " + Day.Text(n); }
                Off = off;
                Awake = on;
            }
            if (say != null && Say != null) Say(say);
            TellEtsik();
        }

        static Sites sites = new Sites();
        static DateTime sitesStamp;
        static readonly Random rnd = new Random();
        static readonly object playLock = new object(), fileLock = new object();
        static int last = -1;

        public static string SitesFile { get { return App.InData("seiten.txt"); } }

        // Plan pro Tag, Montag = 0
        public static Day Standard(int i) { return Day.Parse(i < 5 ? "1;480-720;780-1020" : ""); }
        // Woche und Kalender liegen in der gemeinsamen Datei mit Etsik (Zeiten.cs)
        public static Day Plan(int i) { return Make(Zeiten.Week(i)) ?? Standard(i); }
        public static void SavePlan(int i, Day d) { Zeiten.SetWeek(i, d.S); }
        // ein bestimmter Tag: aus dem Kalender, sonst aus der Woche
        public static Day On(DateTime t) { return Make(Zeiten.On(t.Date)) ?? Standard(Day.Index(t)); }
        static Day Make(bool[] s)
        {
            if (s == null) return null;
            var d = new Day();
            Array.Copy(s, d.S, 48);
            return d;
        }

        // nur fuer heute
        static string Today { get { return DateTime.Now.ToString("yyyy-MM-dd"); } }
        public static bool FreeToday
        {
            get { return Settings.Get("frei", "") == Today; }
            set { Settings.Set("frei", value ? Today : ""); if (value) lock (stateLock) wakeUntil = DateTime.MinValue; }
        }
        public static bool Everywhere { get { return Settings.Get("ueberall", "") == "1"; } set { Settings.Set("ueberall", value ? "1" : "0"); } }
        public static bool Flag(string key) { return Settings.Get(key, "") == "1"; }
        public static void Flip(string key) { Settings.Set(key, Flag(key) ? "0" : "1"); }
        public static volatile string Network;                   // aktuelles Netzwerk

        // Grenzen in Sekunden
        public static readonly int[] Social = { 2, 60, 300 }, Other = { 60, 120, 180, 240, 300, 420, 600, 900, -1 };
        public static int SocialIndex { get { return Math.Max(0, Math.Min(Social.Length - 1, Settings.Int("social", 0))); } }
        public static int OtherIndex { get { return Math.Max(0, Math.Min(Other.Length - 1, Settings.Int("andere", 2))); } }

        // Aktionen an oder aus; mindestens eine bleibt an
        public static bool ActOn(int a) { return Settings.Get("aktion" + a, "1") == "1"; }
        public static void FlipAct(int a)
        {
            int n = 0;
            for (int i = 0; i < Acts.Names.Length; i++) if (ActOn(i)) n++;
            if (ActOn(a) && n == 1) return;
            Settings.Set("aktion" + a, ActOn(a) ? "0" : "1");
        }

        public static Sites LoadSites()
        {
            lock (fileLock)
            {
                try
                {
                    if (!File.Exists(SitesFile)) { Directory.CreateDirectory(App.Data); File.Copy(App.InDir("seiten.txt"), SitesFile); }
                    DateTime d = File.GetLastWriteTimeUtc(SitesFile);
                    if (d != sitesStamp) { sites = Sites.Parse(File.ReadAllLines(SitesFile, Encoding.UTF8)); sitesStamp = d; }
                }
                catch (Exception ex) { App.Log("seiten", ex); }
                return sites;
            }
        }

        public static void Allow(string host, bool on)
        {
            LoadSites();
            lock (fileLock)
            {
                try { File.WriteAllLines(SitesFile, Sites.SetAllowed(File.ReadAllLines(SitesFile, Encoding.UTF8), host, on).ToArray(), new UTF8Encoding(false)); }
                catch (Exception ex) { App.Log("erlauben", ex); }
            }
        }

        // neue Hochschul- und Lernseiten in die bestehende Liste uebernehmen
        public static void MergeSites()
        {
            LoadSites();
            lock (fileLock)
            {
                try
                {
                    var mine = new List<string>(File.ReadAllLines(SitesFile, Encoding.UTF8));
                    File.WriteAllLines(SitesFile, Sites.Merge(mine, File.ReadAllLines(App.InDir("seiten.txt"), Encoding.UTF8), Settings.Int("liste", 1) < 3 ? "# Hochschulen" : "# Lernplattformen", "# Schule").ToArray(), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("seiten", ex); }
            }
        }

        // Abschnitt [Apps] an eine bestehende Liste anhaengen
        public static void MergeApps()
        {
            if (LoadSites().Apps.Count > 0) return;
            lock (fileLock)
            {
                try
                {
                    string all = File.ReadAllText(App.InDir("seiten.txt"), Encoding.UTF8);
                    int at = all.IndexOf("[Apps]", StringComparison.Ordinal);
                    if (at >= 0) File.AppendAllText(SitesFile, "\r\n" + all.Substring(at), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("apps", ex); }
            }
        }

        // Spieleseiten zu Social Media dazunehmen, ausser sie sind schon eingeordnet
        public static void MergeGames()
        {
            bool inside = false;
            foreach (string raw in File.ReadAllLines(App.InDir("seiten.txt"), Encoding.UTF8))
            {
                string l = raw.Trim();
                if (l == "# Spiele") inside = true;
                else if (l.StartsWith("[")) inside = false;
                else if (inside && l.Length > 0 && LoadSites().Of(l) == Kind.Other) AddSocial(l);
            }
        }

        public static void AddSocial(string host)
        {
            lock (fileLock)
            {
                try
                {
                    var l = new List<string>(File.ReadAllLines(SitesFile, Encoding.UTF8));
                    int at = l.FindIndex(delegate(string x) { return x.Trim().ToLowerInvariant().StartsWith("[social"); });
                    if (at < 0) { l.Add("[Social Media]"); at = l.Count - 1; }
                    l.Insert(at + 1, host);
                    File.WriteAllLines(SitesFile, l.ToArray(), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("social", ex); }
            }
        }

        public static void AllowWifi(string network, bool on)
        {
            LoadSites();
            lock (fileLock)
            {
                try { File.WriteAllLines(SitesFile, Sites.SetWifi(File.ReadAllLines(SitesFile, Encoding.UTF8), network, on).ToArray(), new UTF8Encoding(false)); }
                catch (Exception ex) { App.Log("wlan", ex); }
            }
        }

        // Klick auf eine Seite: geht sofort zu -> geht nach x Min zu -> bleibt offen -> ...
        // (Social Media = sofort, sonst die Zeit fuer andere Seiten; "nie" faellt aus der Runde)
        public static Kind Next(string host)
        {
            Kind k = LoadSites().Of(host);
            bool timed = Other[OtherIndex] >= 0;
            Kind to = k == Kind.Social ? (timed ? Kind.Other : Kind.Allowed) : k == Kind.Other && timed ? Kind.Allowed : Kind.Social;
            SetKind(host, to);
            return LoadSites().Of(host);
        }

        public static void SetKind(string host, Kind k)
        {
            LoadSites();
            lock (fileLock)
            {
                try
                {
                    List<string> l = Sites.SetAllowed(File.ReadAllLines(SitesFile, Encoding.UTF8), host, k == Kind.Allowed);
                    l = Sites.SetSocial(l, host, k == Kind.Social);
                    l = Sites.SetExempt(l, host, false);
                    File.WriteAllLines(SitesFile, l.ToArray(), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("seite", ex); }
            }
        }

        // eingetippt oder aus den offenen Fenstern: zuoberst in die Liste, neu dazu = geht sofort zu
        public static void AddSite(string host)
        {
            if (LoadSites().Of(host) == Kind.Other) SetKind(host, Kind.Social);
            Remember(host);
        }

        // zuletzt geschlossene Seiten, neueste zuerst
        public static List<string> Recent()
        {
            return new List<string>(Settings.Get("zuletzt", "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static void Keep(string host) { Remember(host); }

        // "−": zaehlt nie mehr (falsch erkannt, falsche Gruppe), verschwindet aus der Liste
        public static void Exempt(string host, bool on)
        {
            LoadSites();
            lock (fileLock)
            {
                try
                {
                    List<string> l = Sites.SetExempt(File.ReadAllLines(SitesFile, Encoding.UTF8), host, on);
                    if (on) l = Sites.SetSocial(l, host, false);
                    File.WriteAllLines(SitesFile, l.ToArray(), new UTF8Encoding(false));
                }
                catch (Exception ex) { App.Log("ausnehmen", ex); }
            }
            List<string> r = Recent();
            r.Remove(host);
            if (!on) r.Insert(0, host);
            if (r.Count > 4) r.RemoveRange(4, r.Count - 4);
            Settings.Set("zuletzt", string.Join(";", r.ToArray()));
        }

        static void Remember(string host)
        {
            List<string> r = Recent();
            r.Remove(host);
            r.Insert(0, host);
            if (r.Count > 4) r.RemoveRange(4, r.Count - 4);
            Settings.Set("zuletzt", string.Join(";", r.ToArray()));
        }

        // zufaellig, nie zweimal dieselbe hintereinander; mit Steigerung: bei jedem Mal auf derselben Seite brutaler
        static readonly Dictionary<string, int> again = new Dictionary<string, int>();
        static int NextAct(string host)
        {
            var on = new List<int>();
            foreach (int i in Acts.Rising) if (ActOn(i)) on.Add(i);
            if (on.Count == 0) on.Add(0);
            if (host != null && Flag("steigerung")   /* immer fieser */)
            {
                int n;
                again.TryGetValue(host, out n);
                again[host] = n + 1;
                return last = on[Math.Min(n, on.Count - 1)];
            }
            if (on.Count > 1) on.Remove(last);
            return last = on[rnd.Next(on.Count)];
        }

        public static void Start()
        {
            var th = new Thread(Loop) { IsBackground = true, Name = "Waechter" };
            th.SetApartmentState(ApartmentState.MTA);
            th.Start();
        }

        static void Loop()
        {
            var browser = new Browser();
            var counter = new Counter();
            var snooze = new Dictionary<string, DateTime>();
            DateTime netCheck = DateTime.MinValue;
            while (true)
            {
                Thread.Sleep(1000);
                try
                {
                    DateTime now = DateTime.Now;
                    Sites s = LoadSites();
                    if (now >= netCheck || now < netCheck.AddMinutes(-1))
                    {
                        netCheck = now.AddSeconds(10);
                        List<string> found = Net.Connected();
                        lock (stateLock) nets = found;
                        Zeiten.RefreshSoon();               // Kalender, hoechstens einmal pro Stunde
                    }
                    Refresh();
                    if (!Awake) { counter.Clear(); continue; }

                    Page p = browser.Current();
                    if (p == null || p.Host == null) continue;
                    DateTime until;
                    if (snooze.TryGetValue(p.Host, out until) && now < until) continue;
                    Kind kind = s.Of(p.Host);
                    int what = counter.Tick(p.Host, kind, now, kind == Kind.Social ? (Pomo ? Social[0] : Social[SocialIndex]) : Other[OtherIndex], Flag("warnung"));
                    if (what == 0) continue;
                    if (what == 1) { Warn(p); continue; }
                    counter.Reset(p.Host);
                    Remember(p.Host);
                    p.Kind = kind;
                    Attack(p, browser);
                    // bleibt die Seite trotzdem offen ("Seite verlassen?"), eine Minute Ruhe geben
                    Thread.Sleep(800);
                    Page after = browser.Current();
                    if (after != null && after.Window == p.Window && after.Host == p.Host && (p.App || (p.Tab != null ? Browser.Alive(p.Tab) : after.Title == p.Title))) snooze[p.Host] = DateTime.Now.AddMinutes(1);
                    else if (p.Kind == Kind.Other && Closed != null) Closed(p);
                }
                catch (Exception ex) { App.Log("waechter", ex); }
            }
        }

        // sucht den Tab auf dem Bildschirm und fotografiert ihn
        static Bitmap Locate(Page p, out AutomationElement tab, out Rectangle scr, out Rectangle r, out Rectangle cover, out Color strip)
        {
            scr = Screen.FromHandle(p.Window).Bounds;
            if (p.App)
            {
                // App: ein gezeichneter Tab mit ihrem Namen auf der Titelleiste
                Native.RECT w;
                Native.GetWindowRect(p.Window, out w);
                float z0 = Theme.Scale;
                var size = new Size((int)(200 * z0), (int)(34 * z0));
                int x = Math.Max(scr.Left + (int)(8 * z0), Math.Min(scr.Right - size.Width, w.L + (int)(48 * z0)));
                r = cover = new Rectangle(x, Math.Max(scr.Top + (int)(4 * z0), w.T), size.Width, size.Height);
                strip = Color.Empty;
                tab = null;
                return Picture.Make(size, p.Title);
            }
            tab = Browser.ActiveTab(p.Window);
            r = Rectangle.Empty;
            if (tab != null)
            {
                try
                {
                    System.Windows.Rect b = tab.Current.BoundingRectangle;
                    if (!b.IsEmpty) r = new Rectangle((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);
                }
                catch (Exception) { }
            }
            r = Rectangle.Intersect(r, scr);
            cover = r;
            Bitmap pic;
            strip = Color.Empty;
            if (r.Width > 14 && r.Height > 16 && r.Height < 120)
            {
                Native.RECT win;
                Native.GetWindowRect(p.Window, out win);
                bool pill = r.Top - win.T > r.Height;                     // senkrechte Tabs sind rundum abgerundet
                if (r.Width < r.Height * 2.5)
                {
                    // eingeklappt oder sehr schmal: nur das Symbol ist zu sehen, der Titel kommt dazu
                    int w = (int)(r.Height * 5.2);
                    pic = Picture.Unfold(r, w, p.Title, pill, out strip);
                    r = new Rectangle(r.Left + w <= scr.Right ? r.Left : r.Right - w, r.Top, w, r.Height);
                }
                else pic = Picture.Grab(r, pill, out strip);
            }
            else
            {
                // keine Tab-Leiste zu sehen (Vollbild): ein gezeichneter Tab oben links
                App.Log("tab", new Exception("nicht gefunden, " + (tab == null ? "kein Element" : "Rahmen " + r)));
                float z = Theme.Scale;
                r = new Rectangle(scr.Left + (int)(160 * z), scr.Top + (int)(8 * z), (int)(200 * z), (int)(34 * z));
                cover = r;
                pic = Picture.Make(r.Size, p.Host);
            }
            return pic;
        }

        static void Attack(Page p, Browser browser)
        {
            lock (playLock)
            {
                AutomationElement tab; Rectangle scr, r, cover; Color strip;
                using (Bitmap pic = Locate(p, out tab, out scr, out r, out cover, out strip))
                    Stage.Play(NextAct(p.Host), r, cover, scr, pic, strip, delegate
                    {
                        p.Tab = tab;
                        Func<bool> same = delegate { Page q = browser.Current(); return q != null && q.Window == p.Window && q.Host == p.Host && q.App == p.App; };
                        if (!Awake) return;
                        if (!p.App) Browser.Close(p.Window, tab, same, p.Host);
                        else if (same()) Native.PostMessage(p.Window, 0x10, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE, nie abschiessen
                    });
            }
        }

        // lugt herein, ohne etwas zu schliessen; der Waechter zaehlt inzwischen weiter
        static void Warn(Page p)
        {
            AutomationElement tab; Rectangle scr, r, cover; Color strip;
            Bitmap pic = Locate(p, out tab, out scr, out r, out cover, out strip);
            ThreadPool.QueueUserWorkItem(delegate
            {
                using (pic)
                {
                    if (!Monitor.TryEnter(playLock)) return;
                    try { Stage.Play(Acts.Peek, r, cover, scr, pic, strip, null); }
                    finally { Monitor.Exit(playLock); }
                }
            });
        }

        // Klick auf das Kreuz im Fenster: eine Vorfuehrung mit einem gezeichneten Tab
        public static void Demo(Rectangle scr, int act)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (!Monitor.TryEnter(playLock)) return;
                try
                {
                    float z = Theme.Scale;
                    var r = new Rectangle(scr.Left + scr.Width / 2 - (int)(200 * z), scr.Top + (int)(scr.Height * 0.4), (int)(200 * z), (int)(36 * z));
                    using (Bitmap b = Picture.Make(r.Size, "Vorführung")) Stage.Play(act < 0 ? NextAct(null) : act, r, r, scr, b, Color.Empty, null);
                }
                catch (Exception ex) { App.Log("vorfuehrung", ex); }
                finally { Monitor.Exit(playLock); }
            });
        }
    }

    static class Picture
    {
        static GraphicsPath TabShape(Size s, bool pill)
        {
            if (pill) return Theme.Round(new RectangleF(0, 0, s.Width, s.Height), s.Height * 0.2f);
            float d = s.Height * 0.5f;
            var p = new GraphicsPath();
            p.AddArc(0, 0, d, d, 180, 90);
            p.AddArc(s.Width - d, 0, d, d, 270, 90);
            p.AddLine(s.Width, s.Height, 0, s.Height);
            p.CloseFigure();
            return p;
        }

        // fotografiert den echten Tab und merkt sich die Farbe der Leiste daneben
        public static Bitmap Grab(Rectangle r, bool pill, out Color strip)
        {
            using (var raw = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(raw)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                strip = Color.FromArgb(255, raw.GetPixel(0, 0));
                var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(b))
                using (var t = new TextureBrush(raw))
                using (GraphicsPath p = TabShape(r.Size, pill))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(t, p);
                }
                return b;
            }
        }

        // eingeklappter Tab: Symbol fotografieren, daneben den Titel schreiben
        public static Bitmap Unfold(Rectangle r, int width, string title, bool pill, out Color strip)
        {
            var size = new Size(width, r.Height);
            int cut = title.LastIndexOf(" - ", StringComparison.Ordinal);      // " - Brave"
            if (cut > 0) title = title.Substring(0, cut);
            using (var raw = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(raw)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                strip = Color.FromArgb(255, raw.GetPixel(0, 0));
                Color back = Color.FromArgb(255, raw.GetPixel(r.Width / 2, Math.Max(2, r.Height / 8)));
                Color ink = back.GetBrightness() > 0.55f ? Color.FromArgb(28, 28, 26) : Color.White;
                var b = new Bitmap(width, r.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(b))
                using (GraphicsPath p = TabShape(size, pill))
                using (var f = new Font("Segoe UI", r.Height * 0.34f, GraphicsUnit.Pixel))
                using (var fill = new SolidBrush(back))
                using (var text = new SolidBrush(ink))
                using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.FillPath(fill, p);
                    int m = Math.Max(2, r.Height / 6);                          // ohne den Rand des Tabs
                    if (r.Width > 2 * m) g.DrawImage(raw, new Rectangle(m, m, r.Width - 2 * m, r.Height - 2 * m), new Rectangle(m, m, r.Width - 2 * m, r.Height - 2 * m), GraphicsUnit.Pixel);
                    g.DrawString(title, f, text, new RectangleF(r.Width, 0, width - r.Width - r.Height * 0.3f, r.Height), fmt);
                }
                return b;
            }
        }

        public static Bitmap Make(Size s, string text)
        {
            var b = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (GraphicsPath p = TabShape(s, false))
            using (var f = new Font("Segoe UI", s.Height * 0.36f, GraphicsUnit.Pixel))
            using (var fill = new SolidBrush(Color.FromArgb(98, 101, 109)))
            using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var pen = new Pen(Color.White, s.Height / 22f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.FillPath(fill, p);
                float m = s.Height * 0.36f, x = s.Width - s.Height * 0.5f, y = s.Height / 2f, d = s.Height * 0.11f;
                g.DrawString(text, f, Brushes.White, new RectangleF(m, 0, s.Width - s.Height - m, s.Height), fmt);
                g.DrawLine(pen, x - d, y - d, x + d, y + d);
                g.DrawLine(pen, x - d, y + d, x + d, y - d);
            }
            return b;
        }
    }

    // ==========================================================================
    // Updates von GitHub
    // ==========================================================================
    static class Updater
    {
        public static volatile string Available;
        static string Url { get { return "https://github.com/" + App.Repo + "/releases/latest/download/Xifez.zip"; } }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
            var w = new WebClient { Encoding = Encoding.UTF8 };
            w.Headers.Add("User-Agent", "Xifez");
            return w;
        }

        // neuere Version oder null
        public static string Check()
        {
            string json;
            try { using (WebClient w = Client()) json = w.DownloadString("https://api.github.com/repos/" + App.Repo + "/releases/latest"); }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return Available = null;   // noch kein Release
                throw;
            }
            Match m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"");
            Version a, b = new Version(App.Version);
            return Available = m.Success && Version.TryParse(m.Groups[1].Value, out a) && a > b ? m.Groups[1].Value : null;
        }

        public static void Install()
        {
            string temp = Path.Combine(Path.GetTempPath(), "Xifez-Update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string zip = Path.Combine(temp, "Xifez.zip"), dir = Path.Combine(temp, "x");
            using (WebClient w = Client()) w.DownloadFile(Url, zip);
            ZipFile.ExtractToDirectory(zip, dir);
            string setup = Path.Combine(Path.Combine(dir, "src"), "Setup.ps1");
            if (!File.Exists(setup)) throw new FileNotFoundException("Setup.ps1");
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + setup + "\" -Update -Temp \"" + temp + "\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        }
    }

    static class Autostart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool On
        {
            get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue(App.Name) != null; }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                    if (value) k.SetValue(App.Name, "\"" + App.Exe + "\" --still"); else k.DeleteValue(App.Name, false);
            }
        }
    }

    // ==========================================================================
    // Aussehen
    // ==========================================================================
    class Palette
    {
        public string Key;
        public Color Bg, Face, FaceOn, Off, Text, Muted, Accent, Knob;
        public Palette(string key, string bg, string face, string faceOn, string off, string text, string muted, string accent, string knob)
        {
            Key = key; Bg = C(bg); Face = C(face); FaceOn = C(faceOn); Off = C(off); Text = C(text); Muted = C(muted); Accent = C(accent); Knob = C(knob);
        }
        static Color C(string h) { return ColorTranslator.FromHtml(h); }
    }

    static class Theme
    {
        // Fenster, wenn es wacht: sanfter Ton passend zur Kreuzfarbe, wie im loaleo PC Tool
        static readonly Palette[] Awake =
        {
            new Palette("rot", "#DDC6C8", "#E4CDCF", "#D6BEC1", "#BFA7AA", "#2A1E1F", "#674E4F", "#C63A36", "#FFFFFF"),
            new Palette("orange", "#D7CABA", "#DED1C1", "#D0C3B2", "#B9AC9B", "#262118", "#605440", "#BA6826", "#FFFFFF"),
            new Palette("gelb", "#D0CEBA", "#D7D5C1", "#C8C6B2", "#B1AF9B", "#232218", "#595641", "#877600", "#FFFFFF"),
            new Palette("gruen", "#C7D0BE", "#CED7C5", "#C0C9B6", "#A9B29F", "#1E241B", "#4E5A47", "#48823B", "#FFFFFF"),
            new Palette("blau", "#BECFDC", "#C5D6E3", "#B6C8D6", "#9FB1BF", "#1B232A", "#465867", "#2580C1", "#FFFFFF"),
            new Palette("violett", "#CFC9DB", "#D6D0E3", "#C7C2D5", "#B0ABBE", "#242029", "#5A5165", "#825EB9", "#FFFFFF"),
            new Palette("pink", "#D9C6D2", "#E0CDD9", "#D2BECB", "#BBA7B4", "#281E25", "#624E5C", "#AA4C93", "#FFFFFF"),
        };
        static readonly Color[] Cross =
        {
            ColorTranslator.FromHtml("#FF4A3D"), ColorTranslator.FromHtml("#FF8A1F"), ColorTranslator.FromHtml("#FFCD1E"), ColorTranslator.FromHtml("#3DBB4E"),
            ColorTranslator.FromHtml("#2F8CFF"), ColorTranslator.FromHtml("#8D5CF0"), ColorTranslator.FromHtml("#FF5FA8"),
        };
        // Fenster, wenn es schlaeft oder Freizeit ist
        static readonly Palette[] Calm =
        {
            new Palette("weiss",   "#F1F1EE", "#F8F8F6", "#ECECE8", "#CBCBC5", "#1C1C1A", "#62625D", "#1C1C1A", "#FFFFFF"),
            new Palette("graphit", "#26272A", "#2C2D31", "#232427", "#45474D", "#F0EEE8", "#9A9890", "#F0EEE8", "#26272A"),
        };
        static int cross, calm;
        public static Palette P { get { return Guard.Awake ? Awake[cross] : Calm[calm]; } }
        public static Color CrossColor { get { return Cross[cross]; } }
        // Farbpunkt oben: sanfter Ton der Farbe, wie in Etsik
        public static Color CrossSoft { get { return Awake[cross].Off; } }

        public static void NextColor() { cross = (cross + 1) % Cross.Length; Settings.Set("kreuz", Awake[cross].Key); Share("farbe:" + Awake[cross].Key); }
        public static void ToggleCalm() { calm = 1 - calm; Settings.Set("ruhe", Calm[calm].Key); Share("ruhe:" + Calm[calm].Key); }

        // gleicher Look in Etsik (Zeiten.cs): Farbe und Weiss/Graphit
        static void Share(string look)
        {
            long t;
            Zeiten.SetLook(look, out t);
            Settings.Set("lookstand", t.ToString());
        }

        // Look aus Etsik uebernehmen, wenn er neuer ist; true = geaendert
        public static bool TakeShared()
        {
            long mine, t;
            long.TryParse(Settings.Get("lookstand", "0"), out mine);
            string look = Zeiten.NewLook(mine, out t);
            if (look == null) return false;
            Settings.Set("lookstand", t.ToString());
            string[] p = look.Split(':');
            if (p.Length != 2) return false;
            if (p[0] == "farbe") { for (int i = 0; i < Awake.Length; i++) if (Awake[i].Key == p[1]) { cross = i; Settings.Set("kreuz", p[1]); return true; } }
            else if (p[0] == "ruhe" && (p[1] == "weiss" || p[1] == "graphit")) { calm = p[1] == "graphit" ? 1 : 0; Settings.Set("ruhe", p[1]); return true; }
            return false;
        }

        // faerbt das rote Kreuz um; Schwarz, Weiss und Grau bleiben, wie sie sind
        public static void Tint(Graphics g, Image img, Rectangle to, Rectangle from)
        {
            if (cross == 0) { g.DrawImage(img, to, from, GraphicsUnit.Pixel); return; }
            Color c = CrossColor;
            float r = (c.R - 67.5f) / 187.5f, n = (c.G - 67.5f) / 187.5f, b = (c.B - 67.5f) / 187.5f;
            var m = new ColorMatrix(new[]
            {
                new[] { r, n, b, 0f, 0f },
                new[] { (1 - r) / 2, (1 - n) / 2, (1 - b) / 2, 0f, 0f },
                new[] { (1 - r) / 2, (1 - n) / 2, (1 - b) / 2, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            using (var a = new ImageAttributes())
            {
                a.SetColorMatrix(m);
                g.DrawImage(img, to, from.X, from.Y, from.Width, from.Height, GraphicsUnit.Pixel, a);
            }
        }

        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static Font Normal, Bold, Small, SmallBold, Title;

        public static void Load()
        {
            string key = Settings.Get("kreuz", "rot"), quiet = Settings.Get("ruhe", Settings.Get("farbe", ""));
            for (int i = 0; i < Awake.Length; i++) if (Awake[i].Key == key) cross = i;
            if (quiet == "graphit") calm = 1;
            else if (quiet != "weiss")
            {
                // erster Start: wie Windows
                try { object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1); if (v is int && (int)v == 0) calm = 1; }
                catch (Exception) { }
            }
            Normal = Make("Segoe UI", 13); Bold = Make("Segoe UI Semibold", 13);
            Small = Make("Segoe UI", 11); SmallBold = Make("Segoe UI Semibold", 11);
            Title = Make("Segoe UI Semibold", 15);
        }
        static Font Make(string name, float px) { return new Font(name, px * Scale, GraphicsUnit.Pixel); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ==========================================================================
    // Das Fenster. Alles wird selbst gezeichnet; "Spot" ist eine Stelle zum Klicken.
    // ==========================================================================
    // kleine Meldung unten rechts, nimmt den Fokus nicht weg und verschwindet von selbst
    class Notice : Form
    {
        readonly string text, action;
        bool hover;

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x8000000; return p; } }

        public Notice(string text, string action, Action click)
        {
            this.text = Tx.T(text); this.action = Tx.T(action);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            ClientSize = new Size(Theme.S(300), Theme.S(64));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Theme.S(12), wa.Bottom - Height - Theme.S(12));
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
            MouseClick += delegate { Close(); click(); };
            var t = new System.Windows.Forms.Timer { Interval = 9000 };
            t.Tick += delegate { if (!hover) Close(); };
            FormClosed += delegate { t.Dispose(); };
            t.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; Native.DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int m = Theme.S(18), w = TextRenderer.MeasureText(e.Graphics, action, Theme.Bold, Size.Empty, f).Width + Theme.S(4);
            TextRenderer.DrawText(e.Graphics, text, Theme.Normal, new Rectangle(m, 0, Width - 2 * m - w - Theme.S(10), Height), p.Text, f);
            TextRenderer.DrawText(e.Graphics, action, Theme.Bold, new Rectangle(Width - m - w, 0, w, Height), hover ? p.Text : p.Accent, f | TextFormatFlags.Right);
        }
    }

    class Spot { public bool Repeat; public Rectangle R; public Action Do; public string Id; }

    // Deutsch oder Englisch. Im Code steht Deutsch; hier die englischen Texte dazu.
    static class Tx
    {
        public static bool En = Settings.Get("sprache", System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en") == "en";

        static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "Schläft", "Asleep" }, { "Wacht", "Awake" }, { "Freizeit", "Free time" }, { "Nicht im Lern-WLAN", "Not on study Wi-Fi" },
            { "bis du klickst", "until you click" }, { "bis morgen", "until tomorrow" }, { "heute fertig", "done for today" },
            { "den ganzen Tag", "all day" }, { "Zweiter Bildschirm", "Second screen" }, { "überall", "everywhere" },
            { "Zeiten", "Times" }, { "Mehr", "More" }, { "Kalender", "Calendar" }, { "Wo", "Where" }, { "Wie streng", "How strict" },
            { "Animationen", "Animations" }, { "Seiten", "Sites" }, { "Ausgenommen", "Exempt" }, { "Offene Fenster", "Open windows" },
            { "Sprache", "Language" }, { "Zeit eintippen", "Type in times" }, { "Lern-WLAN", "Study Wi-Fi" }, { "verbunden", "connected" },
            { "Etsik-Fokus mitschalten", "Switch Etsik focus too" }, { "Auch von loaleo: Etsik, für einen ruhigen Laptop ›", "Also by loaleo: Etsik, for a calm laptop ›" },
            { "Überall wachen", "Awake everywhere" }, { "Kein Netzwerk", "No network" }, { "Am Beamer schlafen", "Sleep on a projector" },
            { "Mit Windows starten", "Start with Windows" }, { "Social Media", "Social media" }, { "Andere Seiten", "Other sites" },
            { "10 Sekunden vorher warnen", "Warn 10 seconds before" }, { "Grösse", "Size" }, { "Reihenfolge", "Order" },
            { "immer fieser", "ever meaner" }, { "zufällig", "random" }, { "klein", "small" }, { "riesig", "huge" }, { "nie", "never" }, { "sofort", "instantly" },
            { "Starren", "Stare" }, { "Bohrer", "Drill" }, { "Ameisen", "Ants" }, { "Pingpong", "Ping-pong" },
            { "Heute frei", "Day off" }, { "Eintippen", "Type in" }, { "Zurücksetzen", "Reset" }, { "Ziehen = Zeit, nochmal ziehen = frei", "Drag = time, drag again = free" },
            { "Zeit", "time" }, { "frei", "free" }, { "Hinzufügen", "Add" }, { "Noch keine Zeiten", "No times yet" },
            { "Von, z. B. 08:15", "From, e.g. 08:15" }, { "Bis, z. B. 12:00", "Until, e.g. 12:00" }, { "Uhrzeit wie 08:15", "Time like 08:15" },
            { "Bis muss nach Von sein", "Until must be after from" }, { "Mindestens einen Tag wählen", "Pick at least one day" },
            { "Di", "Tu" }, { "Mi", "We" }, { "Do", "Th" }, { "So", "Su" },
            { "Abo-Link des Kalenders kopieren, dann hier einfügen. Ohne Konto, gilt auch für Etsik.", "Copy the calendar's subscription link, then paste it here. No account, also used by Etsik." },
            { "Google: Einstellungen › Kalender › Privatadresse im iCal-Format", "Google: Settings › your calendar › Secret address in iCal format" },
            { "Apple: iCloud-Kalender teilen › Öffentlicher Kalender › Link kopieren", "Apple: share iCloud calendar › Public Calendar › copy link" },
            { "Outlook: Einstellungen › Kalender › Freigegebene Kalender › Kalender veröffentlichen › ICS", "Outlook: Settings › Calendar › Shared calendars › Publish a calendar › ICS" },
            { "Am besten ein eigener Kalender nur für Stundenplan oder Arbeit.", "Best: a separate calendar just for your timetable or work." },
            { "oder Tabelle laden (Excel, CSV)", "or load a table (Excel, CSV)" }, { "Link einfügen", "Paste link" }, { "Aktualisieren", "Refresh" }, { "Trennen", "Disconnect" },
            { "Neue Termine kommen von selbst, etwa jede Stunde. Etsik nutzt dieselben Zeiten.", "New events come by themselves, about every hour. Etsik uses the same times." },
            { "noch nie abgerufen", "never fetched yet" }, { "Zuerst den Link kopieren", "Copy the link first" }, { "Link nicht gefunden", "Link not found" },
            { "Kein Zugriff, geheimen Link nehmen", "No access, use the secret link" }, { "Keine Verbindung", "No connection" }, { "Kein Kalender-Link", "Not a calendar link" },
            { "Kalender nicht lesbar", "Calendar not readable" }, { "Link geht nicht auf", "Link does not open" }, { "Verbinde …", "Connecting …" },
            { "Keine Zeiten erkannt", "No times found" }, { "Woche aus Tabelle", "Week from a table" }, { "Tabelle (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt", "Table (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt" },
            { "Seite eintippen, z. B. tiktok.com", "Type a site, e.g. tiktok.com" }, { "Noch nichts geschlossen", "Nothing closed yet" },
            { "bleibt offen", "stays open" }, { "geht sofort zu", "closes instantly" }, { "Keine Seite erkannt", "No site recognised" },
            { "Steht in «Alle Seiten» als Gruppe", "Listed as a group in «All sites»" }, { "Alle Seiten", "All sites" },
            { "Nichts ausgenommen. Mit «−» bei einer Seite zählt sie nie mehr.", "Nothing exempt. With «−» a site never counts again." },
            { "zurückholen", "bring back" }, { "Sucht …", "Searching …" }, { "Keine Seite offen", "No site open" },
            { "Verbunden. Xifez sieht Tabs jetzt direkt im Browser, auch eingeklappt und im Vollbild.", "Connected. Xifez now sees tabs right in the browser, also collapsed and in full screen." },
            { "Entfernen: auf der Erweiterungsseite bei «Xifez» auf «Entfernen».", "To remove: on the extensions page, click «Remove» at «Xifez»." },
            { "2   Oben rechts den Schalter «Entwicklermodus» einschalten.", "2   Top right: turn on «Developer mode»." },
            { "3   Oben links auf «Entpackte Erweiterung laden» klicken.", "3   Top left: click «Load unpacked»." },
            { "4   Im Fenster oben in die Adresszeile klicken, Strg+V, Enter, dann «Ordner auswählen».", "4   In the window, click the address bar at the top, Ctrl+V, Enter, then «Select Folder»." },
            { "5   Fertig: Hier steht nach ein paar Sekunden «Verbunden».", "5   Done: after a few seconds this says «Connected»." },
            { "Los", "Go" }, { "Pfad kopiert", "Path copied" },
            { "Weiter geht's, 25 Minuten Fokus", "Back to it, 25 minutes focus" }, { "5 Minuten frei", "5 minutes off" }, { "Doch wichtig", "Needed after all" },
            { "Öffnen", "Open" }, { "Wach", "Awake" }, { "Beenden", "Quit" },
            { "Suche …", "Searching …" }, { "Neueste Version", "Latest version" }, { "Lädt …", "Loading …" },
        };

        // Texte mit Zahlen oder Namen darin
        static readonly KeyValuePair<Regex, Func<Match, string>>[] Patterns =
        {
            P(@"^bis (.+)$", m => "until " + T(m.Groups[1].Value)),
            P(@"^Wachen in (.+)$", m => "Awake on " + m.Groups[1].Value),
            P(@"^Runde (\d+)$", m => "Round " + m.Groups[1].Value),
            P(@"^Fokus (.+)$", m => "Focus " + m.Groups[1].Value),
            P(@"^Pause (.+)$", m => "Break " + m.Groups[1].Value),
            P(@"^(\d+) Min$", m => m.Groups[1].Value + " min"),
            P(@"^geht nach (.+) zu$", m => "closes after " + T(m.Groups[1].Value)),
            P(@"^Social Media nach (.+)$", m => "Social media after " + T(m.Groups[1].Value)),
            P(@"^Social Media (.+)$", m => "Social media " + T(m.Groups[1].Value)),
            P(@"^(\d+) von (\d+)$", m => m.Groups[1].Value + " of " + m.Groups[2].Value),
            P(@"^Diese Woche aus (.+)$", m => "This week from " + T(m.Groups[1].Value)),
            P(@"^(.+)-Kalender$", m => m.Groups[1].Value + " Calendar"),
            P(@"^(.+) verbunden$", m => T(m.Groups[1].Value) + " connected"),
            P(@"^abgerufen heute (.+)$", m => "fetched today " + m.Groups[1].Value),
            P(@"^abgerufen (.+)$", m => "fetched " + m.Groups[1].Value),
            P(@"^(.+) ist zu$", m => m.Groups[1].Value + " is closed"),
            P(@"^(\d+) Zeiten übernommen$", m => m.Groups[1].Value + " times taken over"),
            P(@"^(.+) installieren$", m => "Install " + m.Groups[1].Value),
            P(@"^(.+) eintippen$", m => "Type " + m.Groups[1].Value),
            P(@"^Freiwillig, für (.+) und andere Chromium-Browser \(nicht Firefox\)\. Nichts verlässt den PC\.$", m => "Optional, for " + m.Groups[1].Value + " and other Chromium browsers (not Firefox). Nothing leaves the PC."),
            P(@"^1   Unten auf «Los» klicken\. (.+) öffnet die Erweiterungen, der Ordnerpfad ist kopiert\.$", m => "1   Click «Go» below. " + m.Groups[1].Value + " opens its extensions, the folder path is copied."),
        };

        static KeyValuePair<Regex, Func<Match, string>> P(string re, Func<Match, string> f) { return new KeyValuePair<Regex, Func<Match, string>>(new Regex(re), f); }

        public static string T(string de)
        {
            if (!En || string.IsNullOrEmpty(de)) return de;
            string en;
            if (Words.TryGetValue(de, out en)) return en;
            foreach (var p in Patterns) { Match m = p.Key.Match(de); if (m.Success) return p.Value(m); }
            return de;
        }
    }

    class MainForm : Form
    {
        const TextFormatFlags Base = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        const TextFormatFlags Lft = Base | TextFormatFlags.Left | TextFormatFlags.EndEllipsis, Rgt = Base | TextFormatFlags.Right, Mid = Base | TextFormatFlags.HorizontalCenter;
        readonly List<Spot> spots = new List<Spot>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 };
        readonly Bitmap[] faces = new Bitmap[4];            // Augen offen ohne Pupillen, halb zu, fast zu, schlafend
        Bitmap mini;                                        // kleines Kreuz fuer die Seitenliste
        readonly TextBox typer = new TextBox(), from = new TextBox(), till = new TextBox();
        List<string> open;                                  // gerade offene Seiten, null = sucht noch
        double lookX, lookY;                                // Blick, -1 bis 1
        readonly NotifyIcon tray = new NotifyIcon();
        string page = "", hover, down, version = "v" + App.Version, lastState, lastHint;
        int face = -1;
        Notice notice;
        DateTime held = DateTime.MaxValue;                  // Pfeil gedrueckt halten
        IntPtr trayHandle;
        bool quit, startHidden, round, checking, lastAwake, fired;
        DateTime blink = DateTime.Now.AddSeconds(3), versionReset = DateTime.MaxValue, nextUpdate = DateTime.Now.AddMinutes(1);

        static int S(float v) { return Theme.S(v); }
        static string T(string de) { return Tx.T(de); }

        // alle Texte laufen durch die Uebersetzung (Deutsch oder Englisch)
        static void Draw(Graphics g, string text, Font f, Rectangle r, Color c, TextFormatFlags fl) { TextRenderer.DrawText(g, T(text), f, r, c, fl); }
        static Size Measure(Graphics g, string text, Font f, Size s, TextFormatFlags fl) { return TextRenderer.MeasureText(g, T(text), f, s, fl); }

        // Sprache gewechselt: Menue und Hinweise in den Feldern neu
        void Relabel()
        {
            foreach (ToolStripItem i in tray.ContextMenuStrip.Items) if (i.Tag is string) i.Text = T((string)i.Tag);
            foreach (TextBox t in new[] { typer, from, till }) if (t.IsHandleCreated && t.Tag is string) Native.SendMessage(t.Handle, 0x1501, (IntPtr)1, T((string)t.Tag));
            Invalidate();
        }

        public MainForm(bool hidden)
        {
            startHidden = hidden;
            Text = App.Name;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            ClientSize = new Size(S(300), S(380));
            try { Icon = new Icon(App.InDir("xifez.ico"), S(24), S(24)); } catch (Exception ex) { App.Log("logo", ex); }
            Place();
            LoadFaces();

            tray.Text = App.Name;
            TrayIcon();
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Open(); };
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add(T("Öffnen"), null, delegate { Open(); }).Tag = "Öffnen";
            var wake = new ToolStripMenuItem(T("Wach")) { Tag = "Wach" };
            wake.Click += delegate { Guard.Click(); };
            var pomo = new ToolStripMenuItem("Pomodoro") { Tag = "Pomodoro" };
            pomo.Click += delegate { Guard.TogglePomodoro(); };
            tray.ContextMenuStrip.Items.Add(wake);
            tray.ContextMenuStrip.Items.Add(pomo);
            tray.ContextMenuStrip.Opening += delegate { wake.Checked = Guard.Awake; pomo.Checked = Guard.Pomo; };
            tray.ContextMenuStrip.Items.Add(T("Beenden"), null, delegate { quit = true; Close(); }).Tag = "Beenden";
            tray.Visible = true;

            // Seite eintippen (nur auf "Seiten" sichtbar)
            typer.BorderStyle = BorderStyle.None;
            typer.Font = Theme.Normal;
            typer.Visible = false;
            typer.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTyped(); }
            };
            Hint(typer, "Seite eintippen, z. B. tiktok.com");   // grauer Hinweis
            Controls.Add(typer);
            foreach (TextBox t in new[] { from, till })
            {
                t.BorderStyle = BorderStyle.None;
                t.Font = Theme.Normal;
                t.Visible = false;
                t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (o == from) till.Focus(); else AddTime(); } };
                Controls.Add(t);
            }
            Hint(from, "Von, z. B. 08:15");
            Hint(till, "Bis, z. B. 12:00");

            Guard.Say = delegate(string t) { OnUi(delegate { ShowNotice(new Notice(t, "", Open)); }); };
            Guard.Closed = delegate(Page q) { OnUi(delegate { Offer(q); }); };
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        // Autostart: ohne Fenster beginnen
        protected override void SetVisibleCore(bool value)
        {
            if (startHidden) { startHidden = false; if (!IsHandleCreated) CreateHandle(); value = false; }
            base.SetVisibleCore(value);
        }

        // Symbol bei der Uhr in der Farbe des Kreuzes
        void TrayIcon()
        {
            try
            {
                using (var ico = new Icon(App.InDir("xifez.ico"), SystemInformation.SmallIconSize))
                using (Bitmap raw = ico.ToBitmap())
                using (var b = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb))
                {
                    var all = new Rectangle(0, 0, raw.Width, raw.Height);
                    using (Graphics g = Graphics.FromImage(b)) Theme.Tint(g, raw, all, all);
                    IntPtr h = b.GetHicon();
                    tray.Icon = Icon.FromHandle(h);
                    if (trayHandle != IntPtr.Zero) Native.DestroyIcon(trayHandle);
                    trayHandle = h;
                }
            }
            catch (Exception ex) { App.Log("logo", ex); }
        }

        void LoadFaces()
        {
            try
            {
                if (mini != null) mini.Dispose();
                mini = new Bitmap(S(24), S(24), PixelFormat.Format32bppPArgb);
                using (var sheet = new Bitmap(App.InDir("xifez.png")))
                using (Graphics g = Graphics.FromImage(mini))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    Theme.Tint(g, sheet, new Rectangle(0, 0, S(24), S(24)), new Rectangle(34, 4 * 180 + 34, 112, 112));
                }
                using (var sheet = new Bitmap(App.InDir("gesicht.png")))
                    for (int i = 0; i < 4; i++)
                    {
                        if (faces[i] != null) faces[i].Dispose();
                        faces[i] = new Bitmap(S(250), S(250), PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(faces[i]))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            int c = sheet.Height;
                            Theme.Tint(g, sheet, new Rectangle(0, 0, S(250), S(250)), new Rectangle(i * c, 0, c, c));
                        }
                    }
            }
            catch (Exception ex) { App.Log("bilder", ex); }
        }

        void Place()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            var pos = new Point(wa.Right - Width - S(12), wa.Bottom - Height - S(12));
            string[] xy = Settings.Get("fenster", "").Split(';');
            int x, y;
            if (xy.Length == 2 && int.TryParse(xy[0], out x) && int.TryParse(xy[1], out y))
                foreach (Screen s in Screen.AllScreens)
                    if (s.WorkingArea.Contains(new Rectangle(x, y, S(120), S(80)))) pos = new Point(x, y);
            Location = pos;
        }

        public void Open()
        {
            if (!Visible) Settings.Set("geoeffnet", (Settings.Int("geoeffnet", 0) + 1).ToString());
            page = "";
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Visible) Settings.Set("fenster", Left + ";" + Top);
            if (!quit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            else tray.Visible = false;
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; round = Native.DwmSetWindowAttribute(Handle, 33, ref v, 4) == 0; } catch (Exception) { }
        }

        DateTime nextLook = DateTime.MinValue;
        bool lastBridge;

        void Tick()
        {
            if (DateTime.Now > nextUpdate) { nextUpdate = DateTime.Now.AddHours(3); Check(false); }
            if (DateTime.Now > nextLook)
            {
                nextLook = DateTime.Now.AddSeconds(2);
                if (Theme.TakeShared()) { LoadFaces(); TrayIcon(); Invalidate(); }
                if (Bridge.Connected != lastBridge) { lastBridge = Bridge.Connected; Invalidate(); }   // "Verbunden" sofort zeigen
            }
            if (!Visible) return;
            if (DateTime.Now > versionReset) { version = "v" + App.Version; versionReset = DateTime.MaxValue; Invalidate(); }
            if (down != null && DateTime.Now > held)
            {
                held = DateTime.Now.AddMilliseconds(90);
                foreach (Spot q in spots) if (q.Id == down && q.Repeat) { q.Do(); fired = true; Invalidate(); break; }
            }
            if (Guard.Awake != lastAwake) { lastAwake = Guard.Awake; Invalidate(); }
            if (page != "") return;
            // Augen: schlafen, blinzeln oder der Maus nachschauen, in alle Richtungen
            int f = 3;
            Point c = new Point(Left + FaceRect.X + FaceRect.Width / 2, Top + FaceRect.Y + FaceRect.Height / 2), q0 = Cursor.Position;
            if (!Guard.State.StartsWith("Schläft"))
            {
                double ms = (DateTime.Now - blink).TotalMilliseconds;
                if (ms > 200) blink = DateTime.Now.AddSeconds(4);
                f = ms < 0 || ms > 200 ? 0 : ms < 60 || ms > 140 ? 1 : 2;
                double dx = q0.X - c.X, dy = q0.Y - c.Y, len = Math.Sqrt(dx * dx + dy * dy), far = len / (len + S(70));
                double tx = len < 1 ? 0 : dx / len * far, ty = len < 1 ? 0 : dy / len * far;
                double nx = lookX + (tx - lookX) * 0.45, ny = lookY + (ty - lookY) * 0.45;
                if (Math.Abs(nx - lookX) + Math.Abs(ny - lookY) > 0.004) { lookX = nx; lookY = ny; Invalidate(EyeRect); }
            }
            else if (hover == "kreuz") f = 2;               // blinzelt hervor, wenn man es wecken will
            if (f != face) { face = f; Invalidate(FaceRect); }
            if (Guard.State != lastState || Guard.Hint != lastHint) { lastState = Guard.State; lastHint = Guard.Hint; Invalidate(); }
        }

        void Say(string text, int seconds)
        {
            version = text;
            versionReset = seconds > 0 ? DateTime.Now.AddSeconds(seconds) : DateTime.MaxValue;
            Invalidate();
        }

        // fuer den automatischen Test: alle Seiten als Bilder
        public void Pictures(string dir)
        {
            Directory.CreateDirectory(dir);
            face = 0;
            foreach (bool awake in new[] { false, true })
            {
                Guard.Awake = awake; Guard.State = awake ? "Wacht" : "Schläft"; Guard.Hint = awake ? "eduroam" : "Nicht im Lern-WLAN";
                foreach (string n in new[] { "", "Zeiten", "Zeit eintippen", "Kalender", "Mehr", "Wo", "Wie streng", "Animationen", "Seiten", "Ausgenommen", "Offene Fenster", "Browser" })
                {
                    page = n;
                    using (var b = new Bitmap(Width, Height))
                    {
                        DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                        b.Save(Path.Combine(dir, (awake ? "wach-" : "ruhe-") + (n == "" ? "Start" : n) + ".png"), ImageFormat.Png);
                    }
                }
                if (!awake) for (int i = 0; i < 4; i++) Theme.NextColor();
                LoadFaces();
            }
            for (int i = 0; i < 3; i++) Theme.NextColor();
            tray.Visible = false;
        }

        // falsch geschlossen: Seite erlauben und wieder oeffnen
        void Offer(Page q)
        {
            ShowNotice(new Notice(q.Host + " ist zu", "Doch wichtig", delegate
            {
                Guard.Allow(q.Host, true);
                string u = q.Url ?? q.Host;
                if (u.IndexOf("://", StringComparison.Ordinal) < 0) u = "https://" + u;
                Uri uri;
                if (!Uri.TryCreate(u, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https")) return;
                try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); } catch (Exception ex) { App.Log("oeffnen", ex); }
            }));
        }

        void ShowNotice(Notice n)
        {
            if (notice != null && !notice.IsDisposed) notice.Close();
            notice = n;
            n.Show();
        }

        void OnUi(Action a) { try { BeginInvoke(a); } catch (Exception) { } }

        void Check(bool byHand)
        {
            if (checking) return;
            checking = true;
            if (byHand) Say("Suche …", 0);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = "Neueste Version";
                try { if (Updater.Check() != null) text = null; }
                catch (Exception ex) { App.Log("update", ex); text = "Keine Verbindung"; }
                OnUi(delegate
                {
                    checking = false;
                    if (byHand && text == null) Install();
                    else if (byHand) Say(text, 3);
                    else Invalidate();
                });
            });
        }

        void Install()
        {
            if (checking) return;
            checking = true;
            Say("Lädt …", 0);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Updater.Install(); }
                catch (Exception ex) { App.Log("update", ex); OnUi(delegate { checking = false; Say("Keine Verbindung", 3); }); }
            });
        }

        // --- Zeichnen ---------------------------------------------------------------
        Rectangle EyeRect { get { Rectangle f = FaceRect; return new Rectangle(f.X + S(80), f.Y + S(95), S(90), S(60)); } }

        Rectangle FaceRect { get { return new Rectangle(S(25), S(38), S(250), S(250)); } }

        bool Add(string id, Rectangle r, Action a)
        {
            spots.Add(new Spot { Id = id, R = r, Do = a });
            return hover == id;
        }

        void Link(Graphics g, string text, Rectangle r, Action a, bool main)
        {
            Palette p = Theme.P;
            bool h = Add("l" + text, r, a);
            if (down == "l" + text) r.Offset(0, 1);
            Draw(g, text, Theme.Bold, r, main ? (h ? Theme.Mix(p.Accent, p.Text, 0.35f) : p.Accent) : h ? p.Text : p.Muted, Mid);
        }

        void Switch(Graphics g, int right, int mid, bool on)
        {
            Palette p = Theme.P;
            var r = new RectangleF(right - S(40), mid - S(11), S(40), S(22));
            using (GraphicsPath q = Theme.Round(r, S(11))) using (var b = new SolidBrush(on ? p.Accent : p.Off)) g.FillPath(b, q);
            using (var b = new SolidBrush(on ? p.Knob : p.Face)) g.FillEllipse(b, on ? r.Right - S(19) : r.X + S(3), r.Y + S(3), S(16), S(16));
        }

        // Wert mit < und >, liefert die linke Kante
        int Stepper(Graphics g, string id, int right, int mid, int width, string text, Action<int> change)
        {
            Palette p = Theme.P;
            int a = S(22), h = S(40);
            var rr = new Rectangle(right - a, mid - h / 2, a, h);
            var rl = new Rectangle(right - width, mid - h / 2, a, h);
            Draw(g, "›", Theme.Title, rr, Add(id + "+", rr, delegate { change(1); }) ? p.Text : p.Muted, Mid);
            Draw(g, "‹", Theme.Title, rl, Add(id + "-", rl, delegate { change(-1); }) ? p.Text : p.Muted, Mid);
            spots[spots.Count - 1].Repeat = spots[spots.Count - 2].Repeat = true;
            Draw(g, text, Theme.Normal, new Rectangle(rl.Right, rl.Top, rr.Left - rl.Right, h), p.Text, Mid);
            return rl.Left;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = Theme.P;
            g.Clear(p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            spots.Clear();
            int m = S(20), w = ClientSize.Width, head = S(30), top = S(16);

            // Kopf
            bool x = Add("close", new Rectangle(w - m - S(20), top + S(2), S(26), S(26)), Close);
            Color quiet = Theme.Mix(p.Bg, p.Muted, 0.67f);
            float cx = w - m - S(7), cy = top + head / 2f, d = S(4.5f);
            using (var pen = new Pen(x ? p.Text : quiet, Math.Max(1f, 1.5f * Theme.Scale)))
            {
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
            }
            if (page == "")
            {
                int lw = Measure(g, "loaleo", Theme.Bold, Size.Empty, Base).Width;
                Draw(g, "loaleo", Theme.Bold, new Rectangle(m, top, lw + S(4), head), p.Text, Lft);
                float q = 6.5f * Theme.Scale, my = top + S(15);
                // wie in Etsik: links der Halbkreis (Weiss/Graphit), rechts der Farbpunkt in sanftem Ton; beide immer da
                var r = new Rectangle(m + lw + S(4), top + S(2), S(26), S(26));
                float mx = r.X + r.Width / 2f;
                Color c = Add("farbe", r, delegate { Theme.ToggleCalm(); Invalidate(); }) ? p.Text : quiet;
                using (var b = new SolidBrush(c)) g.FillPie(b, mx - q, my - q, 2 * q, 2 * q, 90, 180);
                using (var pen = new Pen(c, Math.Max(1f, 1.5f * Theme.Scale))) g.DrawEllipse(pen, mx - q, my - q, 2 * q, 2 * q);
                r.Offset(S(26), 0);
                mx += S(26);
                bool hc = Add("kreuzfarbe", r, delegate { Theme.NextColor(); LoadFaces(); TrayIcon(); Invalidate(); });
                using (var b = new SolidBrush(Theme.CrossSoft)) g.FillEllipse(b, mx - q, my - q, 2 * q, 2 * q);
                using (var pen = new Pen(hc ? p.Text : quiet, Math.Max(1f, 1.5f * Theme.Scale))) g.DrawEllipse(pen, mx - q, my - q, 2 * q, 2 * q);
                string v = Updater.Available != null && !checking && versionReset == DateTime.MaxValue ? Updater.Available + " installieren" : version;
                bool news = v.EndsWith("installieren");
                int vw = Measure(g, v, Theme.Small, Size.Empty, Base).Width + S(6);
                var vr = new Rectangle(w - m - S(24) - vw, top, vw, head);
                bool vh = Add("version", vr, delegate { if (Updater.Available != null) Install(); else Check(true); });
                Draw(g, v, news ? Theme.SmallBold : Theme.Small, vr, vh ? p.Text : news ? p.Accent : p.Muted, Rgt);
                Home(g, w);
            }
            else
            {
                var r = new Rectangle(m - S(2), top, S(160), head);
                bool h = Add("back", r, GoBack);
                Draw(g, "‹  " + T(page).ToUpperInvariant(), Theme.SmallBold, r, h ? p.Text : p.Muted, Lft);
                if (version != "v" + App.Version)
                {
                    // kurze Meldung (Verbinde …, Fehler) auch auf den Unterseiten, links vom ×
                    var vr = new Rectangle(m + S(110), top, w - 2 * m - S(134), head);
                    Draw(g, version, Theme.Small, vr, p.Muted, Rgt | TextFormatFlags.EndEllipsis);
                }
                else if (page == "Zeiten")
                {
                    // oben rechts: Kalender verbinden oder der verbundene Kalender
                    string k = Linked ? Zeiten.CalendarName : "Kalender";
                    int kw = Measure(g, k, Theme.Small, Size.Empty, Base).Width + S(6);
                    var kr = new Rectangle(w - m - S(24) - kw, top, kw, head);   // links vom ×
                    Draw(g, k, Theme.SmallBold, kr, Add("kal", kr, delegate { Go("Kalender"); }) ? p.Text : p.Muted, Rgt);
                }
                switch (page)
                {
                    case "Zeiten": Times(g, m, w); break;
                    case "Zeit eintippen": TypePage(g, m, w); break;
                    case "Kalender": CalendarPage(g, m, w); break;
                    case "Offene Fenster": OpenPage(g, m, w); break;
                    case "Ausgenommen": ExemptPage(g, m, w); break;
                    case "Browser": BrowserPage(g, m, w); break;
                    case "Mehr": More(g, m, w); break;
                    case "Wo": Where(g, m, w); break;
                    case "Wie streng": Strict(g, m, w); break;
                    case "Animationen": ActsPage(g, m, w); break;
                    default: SitesPage(g, m, w); break;
                }
            }
            if (!round) using (var pen = new Pen(p.Off)) g.DrawRectangle(pen, 0, 0, w - 1, ClientSize.Height - 1);
        }

        void Home(Graphics g, int w)
        {
            Palette p = Theme.P;
            Rectangle f = FaceRect;
            var body = new Rectangle(f.X + f.Width / 2 - S(75), f.Y + f.Height / 2 - S(75), S(150), S(150));
            Add("kreuz", body, Guard.Click);
            if (down == "kreuz") f.Offset(0, S(2));
            if (face >= 0 && faces[face] != null) g.DrawImageUnscaled(faces[face], f.Location);
            if (face == 0) Pupils(g, f);
            Draw(g, Guard.State, Theme.Title, new Rectangle(0, S(268), w, S(26)), p.Text, Mid);
            var hr = new Rectangle(S(60), S(290), w - S(120), S(26));
            bool hh = Guard.State == "Schläft" && !Guard.Off && Add("wo", hr, delegate { Go("Wo"); });
            Draw(g, Guard.Hint, Theme.Small, hr, hh ? p.Text : p.Muted, Mid | TextFormatFlags.EndEllipsis);
            int y = ClientSize.Height - S(46), c = (w - S(30)) / 3;
            Link(g, "Pomodoro", new Rectangle(S(15), y, c, S(30)), Guard.TogglePomodoro, Guard.Pomo);
            Link(g, "Zeiten", new Rectangle(S(15) + c, y, c, S(30)), delegate { Go("Zeiten"); }, false);
            Link(g, "Mehr", new Rectangle(S(15) + 2 * c, y, c, S(30)), delegate { Go("Mehr"); }, false);
        }

        // Pupillen auf zwei Kugeln, Masse aus dem 3D-Modell (1 Einheit = 100 Punkte bei 250)
        void Pupils(Graphics g, Rectangle f)
        {
            float u = f.Width / 2.5f, cx = f.X + f.Width / 2f, cy = f.Y + f.Height / 2f - 0.009f * u;
            double len = Math.Min(1, Math.Sqrt(lookX * lookX + lookY * lookY)), a = len * 42 * Math.PI / 180;
            float dir = (float)(Math.Atan2(lookY, lookX) * 180 / Math.PI), off = (float)(0.1505 * Math.Sin(a)) * u, r = 0.0885f * u, flat = r * (float)Math.Cos(a);
            using (var b = new SolidBrush(Color.FromArgb(23, 23, 26)))
                for (int i = -1; i <= 1; i += 2)
                {
                    GraphicsState keep = g.Save();
                    float ex = cx + i * 0.165f * u, er = 0.165f * u;
                    using (var eye = new GraphicsPath())
                    {
                        eye.AddEllipse(ex - er, cy - er, 2 * er, 2 * er);
                        g.SetClip(eye, CombineMode.Intersect);
                        g.TranslateTransform(ex, cy);
                        g.RotateTransform(dir);
                        g.FillEllipse(b, off - flat, -r, 2 * flat, 2 * r);
                    }
                    g.Restore(keep);
                }
        }

        void Go(string name)
        {
            page = name; hover = null;
            typer.Visible = name == "Seiten";
            from.Visible = till.Visible = name == "Zeit eintippen";
            if (name != "Seiten") typer.Text = "";
            if (name != "Zeit eintippen") from.Text = till.Text = "";
            ActiveControl = null;
            Invalidate();
        }

        // grauer Hinweis im leeren Feld, in der gewaehlten Sprache
        void Hint(TextBox t, string text)
        {
            t.Tag = text;
            if (t.IsHandleCreated) Native.SendMessage(t.Handle, 0x1501, (IntPtr)1, T(text));
            else t.HandleCreated += delegate { Native.SendMessage(t.Handle, 0x1501, (IntPtr)1, T((string)t.Tag)); };
        }

        void GoBack()
        {
            switch (page)
            {
                case "Wo": case "Wie streng": case "Animationen": case "Seiten": Go("Mehr"); break;
                case "Offene Fenster": case "Ausgenommen": Go("Seiten"); break;
                case "Zeit eintippen": Go("Zeiten"); break;
                case "Browser": Go("Mehr"); break;
                case "Kalender": Go("Zeiten"); break;
                default: Go(""); break;
            }
        }

        // --- Zeilen ---------------------------------------------------------------
        void Label(Graphics g, string text, int m, int y, int width, bool muted)
        {
            Draw(g, text, Theme.Normal, new Rectangle(m, y - S(20), width, S(40)), muted ? Theme.P.Muted : Theme.P.Text, Lft);
        }

        void Toggle(Graphics g, string text, int m, int w, int y, bool on, Action flip)
        {
            Add("t" + text, new Rectangle(m, y - S(20), w - 2 * m, S(40)), flip);
            Label(g, text, m, y, w - 2 * m - S(50), false);
            Switch(g, w - m, y, on);
        }

        void Choice(Graphics g, string text, int m, int w, int y, string value, Action<int> change)
        {
            Label(g, text, m, y, w - 2 * m - S(130), false);
            Stepper(g, text, w - m + S(6), y, S(130), value, change);
        }

        // Zeile wie "Open", aber der Klick aendert direkt (z. B. Sprache)
        void Pick(Graphics g, string text, int m, int w, int y, string value, Action a)
        {
            Palette p = Theme.P;
            var r = new Rectangle(m - S(10), y - S(20), w - 2 * m + S(20), S(40));
            if (Add("o" + text, r, a))
                using (GraphicsPath q = Theme.Round(r, S(12))) using (var b = new SolidBrush(down == "o" + text ? p.FaceOn : p.Face)) g.FillPath(b, q);
            Label(g, text, m, y, S(120), false);
            Draw(g, value, Theme.Small, new Rectangle(w - m - S(130), y - S(20), S(130), S(40)), p.Muted, Rgt | TextFormatFlags.EndEllipsis);
        }

        void Open(Graphics g, string text, int m, int w, int y, string value)
        {
            Palette p = Theme.P;
            var r = new Rectangle(m - S(10), y - S(20), w - 2 * m + S(20), S(40));
            if (Add("o" + text, r, delegate { Go(text); }))
                using (GraphicsPath q = Theme.Round(r, S(12))) using (var b = new SolidBrush(down == "o" + text ? p.FaceOn : p.Face)) g.FillPath(b, q);
            Label(g, text, m, y, S(120), false);
            Draw(g, value, Theme.Small, new Rectangle(w - m - S(130), y - S(20), S(130), S(40)), p.Muted, Rgt | TextFormatFlags.EndEllipsis);
        }

        // --- Seiten ---------------------------------------------------------------
        // --- Woche zum Ziehen -------------------------------------------------------
        // Spalten = Tage (Mo links), Zeilen = Uhrzeit (oben frueh). Auf leer beginnen malt, auf voll beginnen radiert.
        static readonly string[] Days = { "Mo", "Di", "Mi", "Do", "Fr", "Sa", "So" };
        const int First = 12;                               // ab 06:00
        Point dragFrom = new Point(-1, 0), dragTo;          // X = halbe Stunde, Y = Tag
        bool dragOn;

        RectangleF Grid { get { return new RectangleF(S(50), S(84), ClientSize.Width - S(70), S(196)); } }
        float Col { get { return Grid.Width / 7f; } }

        Point Slot(Point q)
        {
            RectangleF r = Grid;
            int i = First + (int)Math.Floor((q.Y - r.Y) / r.Height * (48 - First)), d = (int)Math.Floor((q.X - r.X) / Col);
            return new Point(Math.Max(First, Math.Min(47, i)), Math.Max(0, Math.Min(6, d)));
        }

        bool Dragged(int d, int i)
        {
            return dragFrom.X >= 0 && d >= Math.Min(dragFrom.Y, dragTo.Y) && d <= Math.Max(dragFrom.Y, dragTo.Y) && i >= Math.Min(dragFrom.X, dragTo.X) && i <= Math.Max(dragFrom.X, dragTo.X);
        }

        void Times(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            RectangleF r = Grid;
            float c = r.Height / (48 - First), cw = Col;
            for (int h = 6; h <= 24; h += 3)
                Draw(g, h.ToString(), Theme.Small, new Rectangle(m - S(4), (int)(r.Y + (h * 2 - First) * c) - S(10), S(26), S(20)), p.Muted, Rgt);
            int today = Day.Index(DateTime.Now);
            bool linked = Linked;
            DateTime monday = DateTime.Today.AddDays(-today);
            for (int d = 0; d < 7; d++)
            {
                int n = d;
                float x = r.X + d * cw;
                // mit Kalender: diese Woche, wie sie im Kalender steht (nur anschauen)
                Day plan = linked ? Guard.On(monday.AddDays(d)) : Guard.Plan(d);
                // Name des Tages oben: Klick leert den Tag oder fuellt ihn mit 8-12 und 13-17
                var lr = new Rectangle((int)x, S(58), (int)cw, S(24));
                bool hv = !linked && Add("tag" + d, lr, delegate { Guard.SavePlan(n, plan.Any ? new Day() : Guard.Standard(0)); });
                Draw(g, Days[d], d == today ? Theme.Bold : Theme.Normal, lr, hv || d == today ? p.Text : p.Muted, Mid);
                var col = new RectangleF(x + S(3), r.Y, cw - S(6), r.Height);
                using (GraphicsPath q = Theme.Round(col, S(5))) using (var b = new SolidBrush(p.FaceOn)) g.FillPath(b, q);
                for (int i = First; i < 48; i++)
                {
                    if (!(Dragged(d, i) ? dragOn : plan.S[i])) continue;
                    int e = i;
                    while (e + 1 < 48 && (Dragged(d, e + 1) ? dragOn : plan.S[e + 1])) e++;
                    using (GraphicsPath q = Theme.Round(new RectangleF(col.X, r.Y + (i - First) * c + 0.5f, col.Width, (e - i + 1) * c - 1), S(5)))
                    using (var b = new SolidBrush(p.Accent)) g.FillPath(b, q);
                    i = e;
                }
            }
            string text = linked ? "Diese Woche aus " + CalName : "Ziehen = Zeit, nochmal ziehen = frei";
            if (dragFrom.X >= 0)
            {
                int a = Math.Min(dragFrom.Y, dragTo.Y), b = Math.Max(dragFrom.Y, dragTo.Y);
                text = T(Days[a]) + (b > a ? "–" + T(Days[b]) : "") + "  " + Day.Text(Math.Min(dragFrom.X, dragTo.X) * 30) + "–" + Day.Text((Math.Max(dragFrom.X, dragTo.X) + 1) * 30) + "  " + T(dragOn ? "Zeit" : "frei");
            }
            Draw(g, text, dragFrom.X >= 0 ? Theme.Bold : Theme.Small, new Rectangle(m, S(288), w - 2 * m, S(24)), dragFrom.X >= 0 ? p.Text : p.Muted, Mid);
            int y = ClientSize.Height - S(46), k = (w - S(30)) / 3;
            if (linked) { Link(g, "Heute frei", new Rectangle(m, y, w - 2 * m, S(30)), delegate { Guard.FreeToday = !Guard.FreeToday; }, Guard.FreeToday); return; }
            Link(g, "Heute frei", new Rectangle(S(15), y, k, S(30)), delegate { Guard.FreeToday = !Guard.FreeToday; }, Guard.FreeToday);
            Link(g, "Eintippen", new Rectangle(S(15) + k, y, k, S(30)), delegate { Go("Zeit eintippen"); }, false);
            Link(g, "Zurücksetzen", new Rectangle(S(15) + 2 * k, y, k, S(30)), delegate { for (int i = 0; i < 7; i++) Guard.SavePlan(i, Guard.Standard(i)); }, false);
        }

        static string CalName { get { string n = Zeiten.CalendarName; return n == "Kalender" ? "Kalender" : n + "-Kalender"; } }

        // --- Zeiten eintippen: Von, Bis, Tage waehlen; darunter alle Zeiten als Zeilen ----------
        readonly bool[] pick = { true, true, true, true, true, false, false };

        void TypePage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            // zwei Felder: Von und Bis
            int fw = (w - 2 * m - S(30)) / 2;
            Field(g, from, new Rectangle(m - S(10), S(56), fw + S(10), S(36)));
            Draw(g, "–", Theme.Normal, new Rectangle(m + fw, S(56), S(30), S(36)), p.Muted, Mid);
            Field(g, till, new Rectangle(m + fw + S(30), S(56), fw + S(10), S(36)));
            // Tage als Kreise, mehrere waehlbar
            float cw = (w - 2 * m + S(20)) / 7f;
            for (int d = 0; d < 7; d++)
            {
                int n = d;
                var r = new Rectangle((int)(m - S(10) + d * cw), S(102), (int)cw, S(34));
                bool h = Add("t" + d, r, delegate { pick[n] = !pick[n]; });
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = S(14);
                using (var b = new SolidBrush(pick[d] ? p.Accent : h ? p.FaceOn : p.Face)) g.FillEllipse(b, cx - rad, cy - rad, 2 * rad, 2 * rad);
                Draw(g, Days[d], Theme.SmallBold, r, pick[d] ? p.Knob : p.Text, Mid);
            }
            // vorhandene Zeiten: Zeile = Uhrzeit + Tage, "−" nimmt sie weg
            int y = S(166);
            List<Block> all = Blocks();
            if (all.Count == 0) Draw(g, "Noch keine Zeiten", Theme.Small, new Rectangle(m, y - S(12), w - 2 * m, S(24)), p.Muted, Lft);
            foreach (Block b in all)
            {
                if (y > ClientSize.Height - S(70)) break;
                Block bb = b;
                var minus = new Rectangle(m - S(10), y - S(16), S(30), S(32));
                Draw(g, "−", Theme.Title, minus, Add("bx" + b.From + b.To + b.DaysText, minus, delegate { Remove(bb); }) ? p.Text : p.Muted, Mid);
                Draw(g, Day.Text(b.From) + "–" + Day.Text(b.To), Theme.Normal, new Rectangle(m + S(18), y - S(16), S(110), S(32)), p.Text, Lft);
                Draw(g, b.DaysText, Theme.Small, new Rectangle(m + S(128), y - S(16), w - 2 * m - S(128), S(32)), p.Muted, Rgt);
                y += S(32);
            }
            Link(g, "Hinzufügen", new Rectangle(m, ClientSize.Height - S(50), w - 2 * m, S(40)), AddTime, true);
        }

        void Field(Graphics g, TextBox t, Rectangle box)
        {
            Palette p = Theme.P;
            using (GraphicsPath q = Theme.Round(box, S(12))) using (var b = new SolidBrush(p.Face)) g.FillPath(b, q);
            if (t.BackColor != p.Face) t.BackColor = p.Face;
            if (t.ForeColor != p.Text) t.ForeColor = p.Text;
            int th = t.PreferredHeight;
            var tb = new Rectangle(box.X + S(10), box.Y + (box.Height - th) / 2, box.Width - S(20), th);
            if (t.Bounds != tb) t.Bounds = tb;
        }

        class Block { public int From, To; public List<int> Days = new List<int>(); public string DaysText; }

        // Zeitbloecke der Woche, gleiche Uhrzeit an mehreren Tagen = eine Zeile
        List<Block> Blocks()
        {
            var list = new List<Block>();
            for (int d = 0; d < 7; d++)
            {
                Day plan = Guard.Plan(d);
                for (int i = 0; i < 48; i++)
                {
                    if (!plan.S[i]) continue;
                    int e = i;
                    while (e + 1 < 48 && plan.S[e + 1]) e++;
                    Block b = list.Find(delegate(Block x) { return x.From == i * 30 && x.To == (e + 1) * 30; });
                    if (b == null) { b = new Block { From = i * 30, To = (e + 1) * 30 }; list.Add(b); }
                    b.Days.Add(d);
                    i = e;
                }
            }
            list.Sort(delegate(Block a, Block b) { return a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To); });
            foreach (Block b in list) b.DaysText = DayRange(b.Days);
            return list;
        }

        // Mo, Di, Mi, Do, Fr -> "Mo–Fr"; Mo, Mi -> "Mo, Mi"
        string DayRange(List<int> d)
        {
            var parts = new List<string>();
            for (int i = 0; i < d.Count; i++)
            {
                int j = i;
                while (j + 1 < d.Count && d[j + 1] == d[j] + 1) j++;
                parts.Add(j - i >= 2 ? T(Days[d[i]]) + "–" + T(Days[d[j]]) : j > i ? T(Days[d[i]]) + ", " + T(Days[d[j]]) : T(Days[d[i]]));
                i = j;
            }
            return string.Join(", ", parts.ToArray());
        }

        void Remove(Block b)
        {
            foreach (int d in b.Days)
            {
                Day plan = Guard.Plan(d);
                plan.Set(b.From / 30, b.To / 30 - 1, false);
                Guard.SavePlan(d, plan);
            }
            Guard.Refresh();
        }

        // "8", "8:15", "08.15", "815" -> Minuten; -1 = keine Uhrzeit
        static int Clock(string text)
        {
            Match t = Regex.Match((text ?? "").Trim(), @"^(\d{1,2})(?:[:.h ]?(\d{2}))?$");
            if (!t.Success) return -1;
            int h = int.Parse(t.Groups[1].Value), mi = t.Groups[2].Success ? int.Parse(t.Groups[2].Value) : 0;
            return h <= 24 && mi < 60 && h * 60 + mi <= 1440 ? h * 60 + mi : -1;
        }

        void AddTime()
        {
            int a = Clock(from.Text), b = Clock(till.Text);
            if (a < 0 || b < 0) { Say("Uhrzeit wie 08:15", 4); return; }
            if (b <= a) { Say("Bis muss nach Von sein", 4); return; }
            if (Array.IndexOf(pick, true) < 0) { Say("Mindestens einen Tag wählen", 4); return; }
            for (int d = 0; d < 7; d++)
            {
                if (!pick[d]) continue;
                Day plan = Guard.Plan(d);
                plan.Set(a / 30, (b + 29) / 30 - 1, true);      // jede angebrochene halbe Stunde zaehlt
                Guard.SavePlan(d, plan);
            }
            from.Text = till.Text = "";
            from.Focus();
            Guard.Refresh();
            Invalidate();
        }

        // --- Kalender ----------------------------------------------------------------
        // Gilt auch fuer Etsik: beide lesen dieselbe Datei. Kein Konto, nur der Abo-Link des Kalenders.
        static bool Linked { get { return Zeiten.Calendar != null; } }
        bool linking;

        void CalendarPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            const TextFormatFlags wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int bottom = ClientSize.Height - S(50);
            if (Linked)
            {
                string name = Zeiten.CalendarName;
                Label(g, (name == "Kalender" ? "Kalender" : name + "-Kalender") + " verbunden", m, S(80), w - 2 * m, false);
                DateTime? f = Zeiten.Fetched;
                string when = f == null ? "noch nie abgerufen" : "abgerufen " + (f.Value.Date == DateTime.Today ? "heute " : f.Value.ToString("dd.MM. ")) + f.Value.ToString("HH:mm");
                Draw(g, when, Theme.Small, new Rectangle(m, S(98), w - 2 * m, S(24)), p.Muted, Lft);
                Draw(g, "Neue Termine kommen von selbst, etwa jede Stunde. Etsik nutzt dieselben Zeiten.",
                    Theme.Small, new Rectangle(m, S(134), w - 2 * m, S(60)), p.Muted, wrap);
                Link(g, "Aktualisieren", new Rectangle(m, bottom, w / 2 - m, S(40)), delegate { Link(Zeiten.Calendar); }, false);
                Link(g, "Trennen", new Rectangle(w / 2, bottom, w / 2 - m, S(40)), delegate { Zeiten.Disconnect(); Invalidate(); }, false);
                return;
            }
            // Texte untereinander, jede Hoehe gemessen, damit nichts uebereinander liegt oder abgeschnitten wird
            string[] lines =
            {
                "Abo-Link des Kalenders kopieren, dann hier einfügen. Ohne Konto, gilt auch für Etsik.",
                "Google: Einstellungen › Kalender › Privatadresse im iCal-Format",
                "Apple: iCloud-Kalender teilen › Öffentlicher Kalender › Link kopieren",
                "Outlook: Einstellungen › Kalender › Freigegebene Kalender › Kalender veröffentlichen › ICS",
                "Am besten ein eigener Kalender nur für Stundenplan oder Arbeit.",
            };
            int y = S(64), tw = w - 2 * m;
            for (int i = 0; i < lines.Length; i++)
            {
                int h = Measure(g, lines[i], Theme.Small, new Size(tw, 1000), wrap).Height;
                Draw(g, lines[i], Theme.Small, new Rectangle(m, y, tw, h + S(2)), i == 0 ? p.Text : p.Muted, wrap);
                y += h + S(i == 0 ? 12 : 8);
            }
            // selten gebraucht: Woche aus einer Tabelle, darum nur klein
            var tr = new Rectangle(m, bottom - S(26), w - 2 * m, S(22));
            Draw(g, "oder Tabelle laden (Excel, CSV)", Theme.Small, tr, Add("tabelle", tr, OpenTable) ? p.Text : p.Muted, Mid);
            Link(g, "Link einfügen", new Rectangle(m, bottom, w - 2 * m, S(40)), delegate
            {
                string t = null;
                try { t = Clipboard.GetText(); } catch (Exception) { }
                Link(t);
            }, true);
        }

        void Link(string text)
        {
            if (linking) return;
            if (Zeiten.CleanLink(text) == null) { Say("Zuerst den Link kopieren", 5); return; }
            linking = true;
            Say("Verbinde …", 0);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                try { err = Zeiten.Connect(text); } catch (Exception ex) { Zeiten.LastError = ex.Message; err = "unreadable"; }
                if (err != null) App.Log("kalender " + err, new Exception(Zeiten.LastError));
                OnUi(delegate
                {
                    linking = false;
                    Say(err == null ? Zeiten.CalendarName + " verbunden" : Problem(err), 6);
                    Guard.Refresh();
                    if (err == null && page == "Kalender") Go("Zeiten");
                });
            });
        }

        static string Problem(string code)
        {
            switch (code)
            {
                case "nolink": return "Zuerst den Link kopieren";
                case "notfound": return "Link nicht gefunden";
                case "denied": return "Kein Zugriff, geheimen Link nehmen";
                case "offline": return "Keine Verbindung";
                case "notcal": return "Kein Kalender-Link";
                case "unreadable": return "Kalender nicht lesbar";
                default: return "Link geht nicht auf";
            }
        }

        void OpenTable()
        {
            using (var d = new OpenFileDialog { Filter = T("Tabelle (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt"), Title = T("Woche aus Tabelle") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                int n = 0;
                try { n = Zeiten.Import(d.FileName); } catch (Exception ex) { App.Log("tabelle", ex); }
                Say(n > 0 ? n + " Zeiten übernommen" : "Keine Zeiten erkannt", 4);
                Guard.Refresh();
                if (n > 0) Go("Zeiten");
            }
        }

        static string Limit(int s) { return s < 0 ? "nie" : s < 60 ? "sofort" : s / 60 + " Min"; }
        static readonly string[] Sizes = { "klein", "normal", "riesig" };
        static int Size0 { get { return Math.Max(0, Math.Min(2, Settings.Int("groesse", 1))); } }

        void More(Graphics g, int m, int w)
        {
            int y = S(76), gap = S(44), n = 0;
            for (int i = 0; i < Acts.Names.Length; i++) if (Guard.ActOn(i)) n++;
            Open(g, "Wo", m, w, y, Guard.Everywhere ? "überall" : "Lern-WLAN");
            Open(g, "Wie streng", m, w, y + gap, "Social Media " + (Guard.SocialIndex == 0 ? "" : "nach ") + Limit(Guard.Social[Guard.SocialIndex]));
            Open(g, "Animationen", m, w, y + 2 * gap, n + " von " + Acts.Names.Length);
            Open(g, "Seiten", m, w, y + 3 * gap, "");
            Open(g, "Browser", m, w, y + 4 * gap, Bridge.Connected ? "verbunden" : "");
            Pick(g, "Sprache", m, w, y + 5 * gap, Tx.En ? "English" : "Deutsch", delegate { Tx.En = !Tx.En; Settings.Set("sprache", Tx.En ? "en" : "de"); Relabel(); });
            if (File.Exists(Zeiten.EtsikExe))
                Toggle(g, "Etsik-Fokus mitschalten", m, w, y + 6 * gap, Guard.Flag("etsik"), delegate { Guard.Flip("etsik"); Guard.Refresh(); });
            else if (Settings.Int("geoeffnet", 0) <= 5)
            {
                // die ersten paar Male: leise Hinweis auf die andere App
                var r = new Rectangle(m, ClientSize.Height - S(44), w - 2 * m, S(30));
                Draw(g, "Auch von loaleo: Etsik, für einen ruhigen Laptop ›", Theme.Small, r,
                    Add("etsik", r, delegate { Web("https://github.com/loaxleo/Etsik#readme"); }) ? Theme.P.Text : Theme.P.Muted, Mid);
            }
        }

        static void Web(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { App.Log("web", ex); }
        }

        // Browser-Erweiterung: freiwillig, erkennt Tabs sicherer (auch eingeklappt, Vollbild).
        // "Los" kopiert den Ordnerpfad und oeffnet die Erweiterungsseite des Standardbrowsers.
        static string[] ExtBrowser()
        {
            string prog = "";
            try { prog = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice", "ProgId", "") as string ?? ""; }
            catch (Exception) { }
            prog = prog.ToLowerInvariant();
            if (prog.StartsWith("brave")) return new[] { "Brave", "brave.exe", "brave://extensions" };
            if (prog.StartsWith("msedge")) return new[] { "Edge", "msedge.exe", "edge://extensions" };
            if (prog.StartsWith("opera")) return new[] { "Opera", "opera.exe", "opera://extensions" };
            if (prog.StartsWith("vivaldi")) return new[] { "Vivaldi", "vivaldi.exe", "vivaldi://extensions" };
            return new[] { "Chrome", "chrome.exe", "chrome://extensions" };
        }

        void ExtStart()
        {
            string[] b = ExtBrowser();
            try { Clipboard.SetText(App.InDir("erweiterung")); } catch (Exception ex) { App.Log("pfad", ex); }
            try { Process.Start(new ProcessStartInfo(b[1], b[2]) { UseShellExecute = true }); Say("Pfad kopiert", 6); }
            catch (Exception ex) { App.Log("browser", ex); Say(b[2] + " eintippen", 8); }
        }

        void BrowserPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            const TextFormatFlags wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            string name = ExtBrowser()[0];
            string[] lines = Bridge.Connected
                ? new[] { "Verbunden. Xifez sieht Tabs jetzt direkt im Browser, auch eingeklappt und im Vollbild.", "Entfernen: auf der Erweiterungsseite bei «Xifez» auf «Entfernen»." }
                : new[]
                {
                    "Freiwillig, für " + name + " und andere Chromium-Browser (nicht Firefox). Nichts verlässt den PC.",
                    "1   Unten auf «Los» klicken. " + name + " öffnet die Erweiterungen, der Ordnerpfad ist kopiert.",
                    "2   Oben rechts den Schalter «Entwicklermodus» einschalten.",
                    "3   Oben links auf «Entpackte Erweiterung laden» klicken.",
                    "4   Im Fenster oben in die Adresszeile klicken, Strg+V, Enter, dann «Ordner auswählen».",
                    "5   Fertig: Hier steht nach ein paar Sekunden «Verbunden».",
                };
            int y = S(60), tw = w - 2 * m;
            for (int i = 0; i < lines.Length; i++)
            {
                int h = Measure(g, lines[i], Theme.Small, new Size(tw, 1000), wrap).Height;
                Draw(g, lines[i], Theme.Small, new Rectangle(m, y, tw, h + S(2)), i == 0 ? p.Text : p.Muted, wrap);
                y += h + S(i == 0 ? 10 : 6);
            }
            if (!Bridge.Connected) Link(g, "Los", new Rectangle(m, ClientSize.Height - S(50), w - 2 * m, S(40)), ExtStart, true);
        }

        void Where(Graphics g, int m, int w)
        {
            int y = S(76), gap = S(44);
            Toggle(g, "Überall wachen", m, w, y, Guard.Everywhere, delegate { Guard.Everywhere = !Guard.Everywhere; });
            string net = Guard.Network;
            if (net == null) Label(g, "Kein Netzwerk", m, y + gap, w - 2 * m, true);
            else
            {
                bool on = Guard.LoadSites().IsSchool(net);
                Toggle(g, "Wachen in " + net, m, w, y + gap, on, delegate { Guard.AllowWifi(net, !on); });
            }
            Toggle(g, "Am Beamer schlafen", m, w, y + 2 * gap, !Guard.Flag("beamer"), delegate { Guard.Flip("beamer"); });
            bool auto = Autostart.On;
            Toggle(g, "Mit Windows starten", m, w, y + 3 * gap, auto, delegate { Autostart.On = !auto; });
        }

        void Strict(Graphics g, int m, int w)
        {
            int y = S(76), gap = S(44);
            Choice(g, "Social Media", m, w, y, Limit(Guard.Social[Guard.SocialIndex]), delegate(int d) { Settings.Set("social", Math.Max(0, Math.Min(Guard.Social.Length - 1, Guard.SocialIndex + d)).ToString()); });
            Choice(g, "Andere Seiten", m, w, y + gap, Limit(Guard.Other[Guard.OtherIndex]), delegate(int d) { Settings.Set("andere", Math.Max(0, Math.Min(Guard.Other.Length - 1, Guard.OtherIndex + d)).ToString()); });
            Toggle(g, "10 Sekunden vorher warnen", m, w, y + 2 * gap, Guard.Flag("warnung"), delegate { Guard.Flip("warnung"); });
        }

        // Dreieck oder Name anklicken = vorfuehren, Schalter = an oder aus
        void ActsPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            for (int i = 0; i < Acts.Names.Length; i++)
            {
                int n = i, y = S(66) + i * S(27);
                var r = new Rectangle(m, y - S(13), w - 2 * m - S(50), S(27));
                bool h = Add("v" + i, r, delegate { Guard.Demo(Screen.FromControl(this).Bounds, n); });
                using (var b = new SolidBrush(h ? p.Accent : p.Muted))
                    g.FillPolygon(b, new[] { new PointF(m, y - S(5)), new PointF(m + S(9), y), new PointF(m, y + S(5)) });
                Draw(g, Acts.Names[i], h ? Theme.Bold : Theme.Normal, new Rectangle(m + S(20), r.Y, r.Width - S(20), r.Height), p.Text, Lft);
                Add("w" + i, new Rectangle(w - m - S(46), y - S(13), S(52), S(27)), delegate { Guard.FlipAct(n); });
                Switch(g, w - m, y, Guard.ActOn(i));
            }
            Choice(g, "Grösse", m, w, S(300), Sizes[Size0], delegate(int d) { Settings.Set("groesse", Math.Max(0, Math.Min(2, Size0 + d)).ToString()); });
            Choice(g, "Reihenfolge", m, w, S(338), Guard.Flag("steigerung") ? "immer fieser" : "zufällig", delegate { Guard.Flip("steigerung"); });
        }

        // Eintippen oder ein offenes Fenster waehlen; Klick auf eine Zeile wechselt:
        // geht sofort zu -> geht nach x Min zu -> bleibt offen
        void SitesPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            // Eingabefeld oben, mit "+" daneben
            var box = new Rectangle(m - S(10), S(56), w - 2 * m - S(24), S(36));
            using (GraphicsPath q = Theme.Round(box, S(12))) using (var b = new SolidBrush(p.Face)) g.FillPath(b, q);
            if (typer.BackColor != p.Face) typer.BackColor = p.Face;
            if (typer.ForeColor != p.Text) typer.ForeColor = p.Text;
            int th = typer.PreferredHeight;
            Rectangle tb = new Rectangle(box.X + S(10), box.Y + (box.Height - th) / 2, box.Width - S(20), th);
            if (typer.Bounds != tb) typer.Bounds = tb;
            var plus = new Rectangle(box.Right, box.Y, w - m + S(10) - box.Right, box.Height);
            Draw(g, "+", Theme.Title, plus, Add("plus", plus, AddTyped) ? p.Text : p.Muted, Mid);

            List<string> recent = Guard.Recent();
            int y = S(122);
            if (recent.Count == 0) Draw(g, "Noch nichts geschlossen", Theme.Normal, new Rectangle(m, y - S(20), w - 2 * m, S(40)), p.Muted, Lft);
            foreach (string host in recent) { SiteRow(g, host, m, w, y); y += S(44); }
            int bottom = ClientSize.Height - S(50);
            Link(g, "Offene Fenster", new Rectangle(m, bottom, w / 2 - m, S(40)), FindOpen, true);
            Link(g, "Ausgenommen", new Rectangle(w / 2, bottom, w / 2 - m, S(40)), delegate { Go("Ausgenommen"); }, false);
        }

        // Seiten, die nie zaehlen; Klick holt eine zurueck in die Liste
        void ExemptPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            List<string> list = Guard.LoadSites().Exempt;
            int y = S(76);
            if (list.Count == 0)
                Draw(g, "Nichts ausgenommen. Mit «−» bei einer Seite zählt sie nie mehr.", Theme.Small,
                    new Rectangle(m, S(60), w - 2 * m, S(48)), p.Muted, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            foreach (string host in list)
            {
                if (y > ClientSize.Height - S(80)) break;
                string site = host, id = "a" + site;
                var r = new Rectangle(m - S(10), y - S(20), w - 2 * m + S(20), S(40));
                if (Add(id, r, delegate { Guard.Exempt(site, false); }))
                    using (GraphicsPath q = Theme.Round(r, S(12))) using (var b = new SolidBrush(down == id ? p.FaceOn : p.Face)) g.FillPath(b, q);
                Label(g, site, m, y, w - 2 * m - S(90), false);
                Draw(g, "zurückholen", Theme.Small, new Rectangle(w - m - S(90), y - S(20), S(90), S(40)), p.Muted, Rgt);
                y += S(44);
            }
            Link(g, "Alle Seiten", new Rectangle(m, ClientSize.Height - S(50), w - 2 * m, S(40)), delegate
            {
                try { Process.Start("notepad.exe", "\"" + Guard.SitesFile + "\""); } catch (Exception ex) { App.Log("liste", ex); }
            }, false);
        }

        // eine Seite: Name, was mit ihr passiert, Kreuz oder Haken; Klick wechselt
        void SiteRow(Graphics g, string site, int m, int w, int y)
        {
            Palette p = Theme.P;
            Kind kind = Guard.LoadSites().Of(site);
            int limit = kind == Kind.Social ? Guard.Social[Guard.SocialIndex] : Guard.Other[Guard.OtherIndex];
            bool open = kind == Kind.Allowed || limit < 0;
            string id = "s" + site, what = open ? "bleibt offen" : limit < 60 ? "geht sofort zu" : "geht nach " + Limit(limit) + " zu";
            var r = new Rectangle(m - S(10), y - S(20), w - 2 * m + S(20), S(40));
            if (Add(id, r, delegate
            {
                if (page == "Offene Fenster") Guard.Keep(site);         // gewaehlt: kommt in die Liste unter "Seiten"
                Kind want = Guard.Next(site);
                if (want == kind) Say("Steht in «Alle Seiten» als Gruppe", 5);    // z. B. von "uni-*" erlaubt
            }))
                using (GraphicsPath q = Theme.Round(r, S(12))) using (var b = new SolidBrush(down == id ? p.FaceOn : p.Face)) g.FillPath(b, q);
            int icon = w - m - S(24), tw = Measure(g, what, Theme.Small, Size.Empty, Base).Width + S(2);
            Draw(g, what, Theme.Small, new Rectangle(icon - S(8) - tw, y - S(20), tw, S(40)), open ? p.Muted : p.Text, Rgt);
            // "−": zaehlt nie mehr (falsch erkannt, falsche Gruppe)
            var minus = new Rectangle(m - S(10), y - S(20), S(30), S(40));
            Draw(g, "−", Theme.Title, minus, Add("x" + site, minus, delegate { Guard.Exempt(site, true); if (this.open != null) this.open.Remove(site); }) ? p.Text : p.Muted, Mid);
            Label(g, site, m + S(18), y, icon - S(34) - tw - m, false);
            if (!open && mini != null) g.DrawImageUnscaled(mini, icon, y - S(12));
            else if (open)
                using (var pen = new Pen(p.Muted, 2f * Theme.Scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(icon + S(6), y + S(0.5f)), new PointF(icon + S(10.5f), y + S(5)), new PointF(icon + S(18), y - S(5)) });
        }

        void AddTyped()
        {
            string host = Sites.Typed(typer.Text);
            if (host == null) { if (typer.Text.Trim().Length > 0) Say("Keine Seite erkannt", 4); return; }
            Guard.AddSite(host);
            typer.Text = "";
            Invalidate();
        }

        // offene Fenster lesen dauert einen Moment: im Hintergrund
        void FindOpen()
        {
            open = null;
            Go("Offene Fenster");
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> found;
                try
                {
                    // Bedienungshilfen brauchen einen eigenen Thread ohne Fenster
                    found = new List<string>();
                    var t = new Thread(delegate() { try { found = Browser.OpenHosts(); } catch (Exception ex) { App.Log("offen", ex); } });
                    t.SetApartmentState(ApartmentState.MTA);
                    t.Start();
                    t.Join(15000);
                }
                catch (Exception ex) { App.Log("offen", ex); found = new List<string>(); }
                OnUi(delegate { open = found; Invalidate(); });
            });
        }

        void OpenPage(Graphics g, int m, int w)
        {
            Palette p = Theme.P;
            if (open == null) { Draw(g, "Sucht …", Theme.Normal, new Rectangle(m, S(56), w - 2 * m, S(40)), p.Muted, Lft); return; }
            if (open.Count == 0) { Draw(g, "Keine Seite offen", Theme.Normal, new Rectangle(m, S(56), w - 2 * m, S(40)), p.Muted, Lft); return; }
            int y = S(76);
            foreach (string host in open)
            {
                if (y > ClientSize.Height - S(40)) break;
                SiteRow(g, host, m, w, y);
                y += S(44);
            }
        }

        // --- Maus und Tasten ----------------------------------------------------------
        Spot At(Point q)
        {
            for (int i = spots.Count - 1; i >= 0; i--) if (spots[i].R.Contains(q)) return spots[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragFrom.X >= 0) { Point q = Slot(e.Location); if (q != dragTo) { dragTo = q; Invalidate(); } return; }
            Spot s = At(e.Location);
            string id = s == null ? null : s.Id;
            if (page == "Zeiten" && !Linked && Grid.Contains(e.Location)) { hover = null; Cursor = Cursors.Cross; return; }
            if (id != hover || Cursor == Cursors.Cross) { hover = id; Cursor = s == null ? Cursors.Default : Cursors.Hand; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Spot s = At(e.Location);
                if (page == "Zeiten" && !Linked && Grid.Contains(e.Location))
                {
                    dragFrom = dragTo = Slot(e.Location);
                    dragOn = !Guard.Plan(dragFrom.Y).S[dragFrom.X];
                    Invalidate();
                }
                else if (s == null) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }   // Fenster verschieben
                else { down = s.Id; held = DateTime.Now.AddMilliseconds(450); fired = false; Invalidate(); }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragFrom.X >= 0)
            {
                for (int d = Math.Min(dragFrom.Y, dragTo.Y); d <= Math.Max(dragFrom.Y, dragTo.Y); d++)
                {
                    Day plan = Guard.Plan(d);
                    plan.Set(Math.Min(dragFrom.X, dragTo.X), Math.Max(dragFrom.X, dragTo.X), dragOn);
                    Guard.SavePlan(d, plan);
                }
                dragFrom.X = -1;
                Invalidate();
                return;
            }
            string was = down;
            bool repeated = fired;
            down = null;
            Spot s = At(e.Location);
            Invalidate();
            if (e.Button == MouseButtons.Left && s != null && s.Id == was && !repeated) { s.Do(); Invalidate(); }
            base.OnMouseUp(e);
        }

        // keine Tastenkuerzel: alles per Klick, wie in Etsik
    }

    static class Program
    {
        // Einstellungen aus 1.0 uebernehmen
        static void MoveSettings()
        {
            // neu installiert: ueberall wachen, denn nicht jede Schule hat eduroam. Die Liste ist schon aktuell.
            if (Settings.Get("liste", "") == "") { Guard.Everywhere = true; Guard.LoadSites(); Settings.Set("liste", "6"); }
            if (Settings.Int("liste", 1) < 2) { Guard.Allow("uzh.ch", true); Settings.Set("liste", "2"); }
            if (Settings.Int("liste", 1) < 3) { Guard.MergeSites(); Settings.Set("liste", "3"); }
            // Instagram steht in keiner Liste mehr: wieder zu Social Media
            if (Settings.Int("liste", 1) < 4) { if (Guard.LoadSites().Of("instagram.com") == Kind.Other) Guard.AddSocial("instagram.com"); Settings.Set("liste", "4"); }
            if (Settings.Int("liste", 1) < 5) { Guard.MergeApps(); Settings.Set("liste", "5"); }
            if (Settings.Int("liste", 1) < 6) { Guard.MergeSites(); Guard.MergeGames(); Settings.Set("liste", "6"); }
            if (Settings.Get("am1", "") + Settings.Get("am2", "") + Settings.Get("pm1", "") + Settings.Get("pm2", "") != "" && Settings.Get("plan0", "") == "")
                for (int i = 0; i < 5; i++)
                    Settings.Set("plan" + i, Day.Parse("1;" + Settings.Int("am1", 480) + "-" + Settings.Int("am2", 720) + ";" + Settings.Int("pm1", 780) + "-" + Settings.Int("pm2", 1020)).ToString());
            // bis 1.5 lag die Woche nur in Xifez: in die gemeinsame Datei mit Etsik, ausser Etsik hat schon eine
            if (!Zeiten.HasWeek)
            {
                var w = new bool[7][];
                for (int i = 0; i < 7; i++) { string t = Settings.Get("plan" + i, null); w[i] = (t == null ? Guard.Standard(i) : Day.Parse(t)).S; }
                try { Zeiten.SetWeeks(w); } catch (Exception ex) { App.Log("zeiten", ex); }
            }
            if (Settings.Get("minuten", "") != "" && Settings.Get("andere", "") == "")
            {
                int best = 0;
                for (int i = 0; i < Guard.Other.Length - 1; i++) if (Guard.Other[i] <= Settings.Int("minuten", 3) * 60) best = i;
                Settings.Set("andere", best.ToString());
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            bool still = args.Length > 0 && (args[0] == "--still" || args[0] == "--wach" || args[0] == "--frei");
            bool created;
            using (var mutex = new Mutex(true, "Local\\loaleoXifez", out created))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\loaleoXifez.show"))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\loaleoXifez.wach"))
            using (var free = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\loaleoXifez.frei"))
            {
                if (!created)
                {
                    // Etsik-Fokus (Schalter in Etsik): die laufende App wecken oder zurueck nach Plan
                    if (args.Length > 0 && args[0] == "--wach") wake.Set();
                    else if (args.Length > 0 && args[0] == "--frei") free.Set();
                    else if (!still) signal.Set();
                    return 0;
                }
                bool dpi = false;
                try { dpi = Native.SetProcessDpiAwarenessContext((IntPtr)(-4)); } catch (Exception) { }
                if (!dpi) try { Native.SetProcessDPIAware(); } catch (Exception) { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e) { App.Log("fenster", e.Exception); };
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                Theme.Load();
                if (Settings.Get("autostart", "") == "")
                {
                    Settings.Set("autostart", "1");
                    try { Autostart.On = true; } catch (Exception ex) { App.Log("autostart", ex); }
                }
                MoveSettings();
                if (args.Length > 1 && args[0] == "--bilder") { using (var f = new MainForm(false)) f.Pictures(args[1]); return 0; }
                if (args.Length > 0 && args[0] == "--wach") Guard.External(true);
                foreach (var ev in new[] { new KeyValuePair<EventWaitHandle, bool>(wake, true), new KeyValuePair<EventWaitHandle, bool>(free, false) })
                {
                    var e = ev;
                    new Thread(delegate() { while (true) { e.Key.WaitOne(); try { Guard.External(e.Value); } catch (Exception ex) { App.Log("etsik", ex); } } }) { IsBackground = true }.Start();
                }
                Bridge.Start();
                var form = new MainForm(still);
                var listener = new Thread(delegate()
                {
                    while (true)
                    {
                        signal.WaitOne();
                        try { form.BeginInvoke((Action)form.Open); } catch (Exception) { }
                    }
                }) { IsBackground = true };
                Guard.Start();
                listener.Start();
                Application.Run(form);
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
