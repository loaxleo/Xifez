// Xifez - Verbindung zur Browser-Erweiterung (freiwillig). Die Erweiterung meldet den aktiven Tab
// und schliesst Tabs auf Zuruf. Ohne Erweiterung liest Xifez wie bisher ueber die Windows-Bedienungshilfen.
// Nur 127.0.0.1, nur WebSocket, nur von Browser-Erweiterungen (Origin chrome-extension://), kein Konto.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace XifezApp
{
    public static class Bridge
    {
        public const int Port = 47833;
        static readonly object gate = new object();
        static NetworkStream current;
        static string url = "", browser = "";
        static int tab = -1;
        static bool focused;

        // gerade verbunden?
        public static bool Connected { get { lock (gate) return current != null; } }

        public static void Start()
        {
            var th = new Thread(Listen) { IsBackground = true, Name = "Erweiterung" };
            th.Start();
        }

        static void Listen()
        {
            TcpListener l;
            try { l = new TcpListener(IPAddress.Loopback, Port); l.Start(); }
            catch (Exception ex) { App.Log("erweiterung", ex); return; }
            while (true)
            {
                try
                {
                    TcpClient c = l.AcceptTcpClient();
                    new Thread(delegate() { Serve(c); }) { IsBackground = true }.Start();
                }
                catch (Exception ex) { App.Log("erweiterung", ex); Thread.Sleep(1000); }
            }
        }

        // aktiver Tab des vordersten Fensters dieses Browsers (Prozessname) oder null
        public static string Url(string process)
        {
            lock (gate)
            {
                if (current == null || !focused || tab < 0) return null;
                string want = Process(browser);
                if (want != null && !want.Equals(process, StringComparison.OrdinalIgnoreCase)) return null;
                return url;
            }
        }

        static string Process(string brand)
        {
            switch (brand)
            {
                case "Brave": return "brave";
                case "Microsoft Edge": return "msedge";
                case "Opera": return "opera";
                case "Vivaldi": return "vivaldi";
                case "Google Chrome": return "chrome";
                default: return null;      // unbekannt: jeder Chromium-Browser
            }
        }

        // schliesst den aktiven Tab, wenn er noch zu dieser Seite gehoert; true = geschickt
        public static bool Close(string host)
        {
            lock (gate)
            {
                if (current == null || tab < 0 || Sites.Host(url) != host) return false;
                try { Send(current, "{\"close\":" + tab + "}"); return true; }
                catch (Exception) { return false; }
            }
        }

        static void Serve(TcpClient c)
        {
            NetworkStream s = null;
            try
            {
                c.NoDelay = true;
                s = c.GetStream();
                string head = ReadHead(s);
                Match key = Regex.Match(head, @"(?im)^Sec-WebSocket-Key:\s*(\S+)");
                Match origin = Regex.Match(head, @"(?im)^Origin:\s*(\S+)");
                // Webseiten duerfen nicht: nur Erweiterungen
                if (!key.Success || !origin.Success || !origin.Groups[1].Value.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)) { c.Close(); return; }
                string accept;
                using (var sha = SHA1.Create())
                    accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key.Groups[1].Value + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                byte[] ok = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                s.Write(ok, 0, ok.Length);
                lock (gate) current = s;
                while (true)
                {
                    string msg = Read(s);
                    if (msg == null) break;
                    Take(msg);
                }
            }
            catch (Exception) { }
            finally
            {
                lock (gate) if (current == s) { current = null; tab = -1; }
                try { c.Close(); } catch (Exception) { }
            }
        }

        static string ReadHead(NetworkStream s)
        {
            var sb = new StringBuilder();
            int b;
            while (sb.Length < 8192 && (b = s.ReadByte()) >= 0)
            {
                sb.Append((char)b);
                if (sb.Length >= 4 && sb[sb.Length - 1] == '\n' && sb.ToString(sb.Length - 4, 4) == "\r\n\r\n") break;
            }
            return sb.ToString();
        }

        static void Full(Stream s, byte[] buf, int n)
        {
            int got = 0;
            while (got < n) { int r = s.Read(buf, got, n - got); if (r <= 0) throw new IOException("zu"); got += r; }
        }

        // ein Text-Rahmen; null = Verbindung zu
        static string Read(NetworkStream s)
        {
            var h = new byte[2];
            while (true)
            {
                Full(s, h, 2);
                int op = h[0] & 0x0F;
                bool masked = (h[1] & 0x80) != 0;
                long len = h[1] & 0x7F;
                if (len == 126) { var e = new byte[2]; Full(s, e, 2); len = (e[0] << 8) | e[1]; }
                else if (len == 127) { var e = new byte[8]; Full(s, e, 8); len = 0; for (int i = 0; i < 8; i++) len = (len << 8) | e[i]; }
                if (len > 1 << 20) return null;
                var mask = new byte[4];
                if (masked) Full(s, mask, 4);
                var data = new byte[len];
                Full(s, data, (int)len);
                if (masked) for (int i = 0; i < data.Length; i++) data[i] ^= mask[i % 4];
                if (op == 8) return null;                                   // zu
                if (op == 9) { lock (gate) Frame(s, 0xA, data); continue; } // ping -> pong
                if (op == 1) return Encoding.UTF8.GetString(data);
            }
        }

        static void Send(NetworkStream s, string text) { Frame(s, 1, Encoding.UTF8.GetBytes(text)); }

        static void Frame(NetworkStream s, int op, byte[] data)
        {
            var ms = new MemoryStream();
            ms.WriteByte((byte)(0x80 | op));
            if (data.Length < 126) ms.WriteByte((byte)data.Length);
            else if (data.Length < 65536) { ms.WriteByte(126); ms.WriteByte((byte)(data.Length >> 8)); ms.WriteByte((byte)data.Length); }
            else return;
            ms.Write(data, 0, data.Length);
            byte[] all = ms.ToArray();
            s.Write(all, 0, all.Length);
        }

        // {"t":"tab","id":12,"url":"https://...","focused":true,"browser":"Brave"}
        public static void Take(string msg)
        {
            if (!Regex.IsMatch(msg, @"""t""\s*:\s*""tab""")) return;
            Match id = Regex.Match(msg, @"""id""\s*:\s*(-?\d+)");
            Match u = Regex.Match(msg, @"""url""\s*:\s*""((?:[^""\\]|\\.)*)""");
            Match f = Regex.Match(msg, @"""focused""\s*:\s*(true|false)");
            Match b = Regex.Match(msg, @"""browser""\s*:\s*""([^""]*)""");
            lock (gate)
            {
                tab = id.Success ? int.Parse(id.Groups[1].Value) : -1;
                url = u.Success ? Regex.Unescape(u.Groups[1].Value) : "";
                focused = f.Success && f.Groups[1].Value == "true";
                browser = b.Success ? b.Groups[1].Value : "";
            }
        }
    }
}
