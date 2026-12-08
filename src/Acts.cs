// Xifez - die Choreografien. Reine Mathematik, ohne Windows, damit man sie testen kann.
// Masse in "Einheiten": Tab-Hoehe = 32, ein Kreuz steht 53 hoch. y zeigt nach oben, Boden = Unterkante des Tabs.
using System;
using System.Collections.Generic;

namespace XifezApp
{
    public class Sprite
    {
        public double X, Y, R, S = 1, SX = 1, SY = 1;
        public int F, M = 1;
        public Sprite() { }
        public Sprite(double x, double y, int f) { X = x; Y = y; F = f; }
    }

    public class TabPose
    {
        public double X, Y, R, SX = 1, SY = 1;
        public bool On = true;
    }

    public class Speck { public double X, Y, R; }

    public class Pose
    {
        public List<Sprite> Sprites = new List<Sprite>();
        public TabPose Tab = new TabPose();
        public List<Speck> Specks = new List<Speck>();
        public void Add(Sprite s) { if (s != null) Sprites.Add(s); }
    }

    // Der Platz rund um den Tab
    public class Space
    {
        public double L = 84, W = 150;          // Tab: linke Kante, Breite
        public double Left = 0, Right = 340;    // Bildschirmraender
        public double Below = 200;              // Platz unter dem Boden
        public double C { get { return L + W / 2; } }
        public double R { get { return L + W; } }
    }

    public static class Acts
    {
        public static readonly string[] Names = { "Starren", "Bodyslam", "Propeller", "Bohrer", "Ameisen", "Bowling", "Pingpong", "Stampede" };
        // Zeitpunkt, zu dem der echte Tab schliesst
        public static readonly double[] Impact = { 2.65, 1.8, 2.35, 2.05, 2.2, 2.2, 1.4, 1.6, 2 };
        // Platz, den die Aktion ueber dem Boden braucht
        public static readonly double[] Head = { 68, 128, 106, 104, 62, 68, 92, 64, 68 };
        public const int Pingpong = 6, Peek = 8;   // 8 = Vorwarnung, beruehrt den Tab nicht
        // von harmlos bis brutal
        public static readonly int[] Rising = { 0, 5, 4, 3, 2, 1, 6, 7 };

        const double V = 230;                   // Tempo auf langen Strecken
        const double Brake = 0.5;               // weicher Uebergang zum Tempo der Aktion
        const double RY = 26.5;                 // Mitte des stehenden Kreuzes
        static readonly double Q = Math.Sqrt(0.5);
        static readonly double ST = 2 * 0.62 * Q + 0.225 * Math.PI / 2;
        static readonly double W = ST * 40;     // ein Schritt (90 Grad)

        static double Cl(double t, double a, double b) { return Math.Max(0, Math.Min(1, (t - a) / (b - a))); }
        static double Ez(double u) { return u * u * (3 - 2 * u); }
        static double Sin(double x) { return Math.Sin(x); }
        static int Fr(int a, int n, double u) { return a + Math.Min(n - 1, (int)Math.Floor(u * n)); }
        static int Cyc(int a, int n, double v) { int i = (int)Math.Floor(v) % n; return a + (i < 0 ? i + n : i); }

        // Rollen von Arm zu Arm, u = Schritte (auch negativ)
        static Sprite Step(double u)
        {
            double n = Math.Floor(u), f = u - n, p = f + 0.07 * Sin(2 * Math.PI * f), a = (p - 0.5) * Math.PI / 2;
            return new Sprite((n * ST + 0.62 * (Sin(a) + Q) + 0.225 * p * Math.PI / 2) * 40, (0.62 * Math.Cos(a) + 0.225) * 40,
                              Math.Max(0, Math.Min(15, (int)Math.Floor(p * 16))));
        }

        static Sprite Roll(double x0, double steps, double s, int dir)
        {
            Sprite r = Step(steps);
            return new Sprite(x0 + dir * r.X * s, r.Y * s, r.F) { S = s, M = dir };
        }

        // Weg in der Zeit d vor oder nach der Aktion: beginnt mit Tempo v und geht weich in V ueber
        static double Glide(double d, double v) { return v * d + (V - v) * (d - Brake * (1 - Math.Exp(-d / Brake))); }

        static Sprite Still(double x, double s, int f, int m) { return new Sprite(x, RY * s, f) { S = s, M = m }; }

        // rollt heran und steht ab t0+dur bei x; vorher kommt es schnell vom Bildschirmrand
        static Sprite In(double t, double t0, double dur, double x, int n, double s, int dir)
        {
            if (t >= t0 + dur) return Still(x, s, 0, dir);
            double u = t < t0 ? -Glide(t0 - t, n * W * s / dur) / (W * s) : (t - t0) / dur * n;
            return Roll(x - dir * n * W * s, u, s, dir);
        }

        // rollt weg, ab dem Ende der n Schritte schnell weiter bis zum Rand
        static Sprite Out(double t, double t0, double dur, double x, int n, double s, int dir)
        {
            double u = t < t0 + dur ? Math.Max(0, t - t0) / dur * n : n + Glide(t - t0 - dur, n * W * s / dur) / (W * s);
            return Roll(x, u, s, dir);
        }

        // schaut dich an, blinzelt, schaut nach links, rollt hinaus
        static Sprite Back(double t, double t0, double x, int n)
        {
            if (t < t0) return Still(x, 1, 40, 1);
            if (t < t0 + 0.2) return Still(x, 1, Fr(40, 4, Cl(t, t0, t0 + 0.2)), 1);
            if (t < t0 + 0.35) return Still(x, 1, 40, 1);
            if (t < t0 + 0.6) return Still(x, 1, Fr(47, 5, Cl(t, t0 + 0.35, t0 + 0.6)), 1);
            return Out(t, t0 + 0.6, n * 0.22, x, n, 1, -1);
        }

        static void Specks(Pose o, double d, double x, double y, double v)
        {
            if (d < 0 || d > 0.8) return;
            for (int i = 0; i < 6; i++)
                o.Specks.Add(new Speck { X = x + (i - 2.5) * v * d, Y = y + (150 + i * 37 % 60) * d - 330 * d * d, R = d * 500 * (i % 2 == 1 ? 1 : -1) });
        }

        // Startzeit, damit alle vom Bildschirmrand kommen
        public static double Start(int act, Space s)
        {
            double far = s.L - s.Left;
            if (act == 3) return 0;                                  // Bohrer kommt von oben
            if (act == 7) return Math.Min(0, 1.3 - (far + 60) / 430); // Stampede ist immer schnell
            if (act == Pingpong) far = FarRight(s) ? far + s.W + 60 : Math.Max(far, s.Right - s.R);
            return -(Math.Max(0, far) / V + Brake);
        }

        public static Pose At(int act, double t, Space s)
        {
            var o = new Pose();
            switch (act)
            {
                case 0: Stare(o, t, s); break;
                case 1: Slam(o, t, s); break;
                case 2: Propeller(o, t, s); break;
                case 3: Drill(o, t, s); break;
                case 4: Ants(o, t, s); break;
                case 5: Bowling(o, t, s); break;
                case 6: Ping(o, t, s); break;
                case 7: Stampede(o, t, s); break;
                default: Warn(o, t, s); break;
            }
            if (o.Tab.Y < -s.Below - s.W) o.Tab.On = false;          // unten hinausgefallen
            if (s.L + o.Tab.X > s.Right + 20) o.Tab.On = false;      // rechts hinaus
            if (s.R + o.Tab.X < s.Left - 20) o.Tab.On = false;       // links hinaus
            return o;
        }

        // kein Kreuz und kein Tab mehr zu sehen
        public static bool Done(int act, double t, Pose p, Space s, double above)
        {
            if (t < Impact[act] + 1.2) return false;
            if (act == 7 && t < 5) return false;                     // der Nachzuegler kommt noch
            if (t > 25) return true;
            if (p.Tab.On && p.Tab.Y < above + 120) return false;
            foreach (Sprite k in p.Sprites)
                if (k.X > s.Left - 60 && k.X < s.Right + 60 && k.Y < above + 60) return false;
            return true;
        }

        static void Stare(Pose o, double t, Space s)
        {
            double x = s.L - 34;
            if (t < 1) o.Add(In(t, 0, 1, x, 3, 1, 1));
            else if (t < 3.4) o.Add(Still(x + 5 * Ez(Cl(t, 1.7, 2.5)), 1, Fr(52, 4, Cl(t, 1.2, 1.5)), 1));
            else o.Add(Back(t, 3.6, x + 5, 3));
            double q = Cl(t, 1.6, 2.5), hop = Cl(t, 2.5, 2.7), d = Math.Max(0, t - 2.7);
            o.Tab.X = Sin(t * 70) * 2.6 * q * (1 - hop) + 1100 * d * d;
            o.Tab.Y = 16 * Sin(Math.PI * hop) + (d > 0 ? 5 * Math.Abs(Sin(t * 28)) : 0);
            o.Tab.R = d > 0 ? 7 : 0;
            o.Tab.SX = 1 - 0.14 * q * (1 - Cl(d, 0, 0.5));
        }

        static void Warn(Pose o, double t, Space s)
        {
            double x = s.L - 34;
            o.Tab.On = false;
            if (t < 1) o.Add(In(t, 0, 1, x, 3, 1, 1));
            else if (t < 2.4) o.Add(Still(x, 1, Fr(52, 4, Cl(t, 1.2, 1.5)), 1));
            else o.Add(Back(t, 2.4, x, 3));
        }

        static void Slam(Pose o, double t, Space s)
        {
            double x = s.L - 23, j = Cl(t, 1.1, 1.8), c = Sin(Math.PI * Cl(t, 0.9, 1.1)), k = Cl(t, 1.8, 2.1);
            if (t < 0.9) o.Add(In(t, 0, 0.9, x, 3, 1, 1));
            else if (t < 1.1) o.Add(new Sprite(x, RY, 0) { SX = 1 + 0.2 * c, SY = 1 - 0.3 * c });
            else if (t < 1.8) o.Add(new Sprite(x + (s.C - x) * j, RY + 4 * 70 * j * (1 - j), Fr(16, 24, j)));
            else if (t < 2.3) o.Add(new Sprite(s.C, RY, 40) { SX = 1 + 0.5 * Math.Cos(k * 9) * (1 - k), SY = 1 - 0.5 * Math.Cos(k * 9) * (1 - k) });
            else o.Add(Back(t, 2.6, s.C, 5));
            if (t >= 1.76) { o.Tab.SY = 0.12; o.Tab.SX = 1.12; o.Tab.On = t < 2.4; }
            Specks(o, t - 1.8, s.C, 8, 60);
        }

        static void Propeller(Pose o, double t, Space s)
        {
            double x0 = s.L - 23, j = Ez(Cl(t, 1, 1.5)), dn = Ez(Cl(t, 1.9, 2.2)), up = Math.Max(0, (t - 2.4) / 1.3);
            double y = RY + 46 * j - 24 * dn + 230 * up * up, sw = Sin(t * 6) * Cl(t, 2.4, 2.7), x = x0 + (s.C - x0) * j + 12 * sw;
            if (t < 0.9) o.Add(In(t, 0, 0.9, x0, 3, 1, 1));
            else o.Add(new Sprite(x, y, t < 1.5 ? 40 : t < 1.75 ? Fr(84, 6, Cl(t, 1.5, 1.75)) : Cyc(90, 8, t * 40)));
            if (t > 2.4) { o.Tab.Y = y - RY - 22; o.Tab.X = x - s.C; o.Tab.R = sw * 7; }
        }

        static void Drill(Pose o, double t, Space s)
        {
            double d = Cl(t, 0.7, 2.1), away = Math.Max(0, (t - 2.9) / 0.6);
            o.Add(new Sprite(s.C + (d > 0 && d < 1 ? Sin(t * 90) * 1.5 : 0), 66 - 32 * d + 420 * (1 - Cl(t, 0.1, 0.7)) + 240 * away * away,
                             t < 2.1 ? Cyc(68, 16, t * 44) : t < 2.8 ? 68 : Cyc(68, 16, (t - 2.8) * 44)));
            o.Tab.SY = Math.Max(0.02, 1 - d); o.Tab.X = d > 0 ? Sin(t * 80) * 2 : 0; o.Tab.On = d < 1;
            if (d > 0 && t < 2.5) Specks(o, (t - 0.7) % 0.45, s.C, 32 * (1 - d), 70);
        }

        static void Ants(Pose o, double t, Space s)
        {
            const double z = 0.48;
            double gap = Math.Min(25.5, Math.Max(14, (s.W - 30) / 4.7)), up = Ez(Cl(t, 1.9, 2.1));
            bool go = t > 2.3;
            for (int i = 0; i < 5; i++)
            {
                double x = s.C + (i - 2) * gap, t0 = 0.1 + (4 - i) * 0.07;
                if (go) o.Add(Out(t, 2.3, 2, x, 12, z, -1));
                else if (t > 1.9) o.Add(Still(x, z, 51, 1));
                else o.Add(In(t, t0, 1.5, x, 10, z, 1));
            }
            o.Tab.Y = 25 * up + (go ? 3 * Math.Abs(Sin(t * 14)) : 0);
            o.Tab.X = go ? Out(t, 2.3, 2, 0, 12, z, -1).X : 0;
            o.Tab.R = go ? Sin(t * 14) * 1.5 : 0;
        }

        static void Bowling(Pose o, double t, Space s)
        {
            double x = s.L - 62, d = Math.Max(0, t - 2.2);
            if (t < 0.5) o.Add(In(t, 0, 0.5, x, 2, 1, 1));
            else if (t < 1) o.Add(Still(x, 1, Fr(40, 4, Cl(t, 0.65, 0.85)), 1));
            else if (t < 1.65) o.Add(Roll(x, Ez(Cl(t, 1, 1.6)) * 2, 1, -1));
            else if (t < 2.2) { double u = Cl(t, 1.75, 2.2); o.Add(Roll(x - 2 * W, u * u * (2 + 39 / W), 1, 1)); }
            else o.Add(Back(t, 2.9, s.L - 23, 3));
            o.Tab.X = 330 * d; o.Tab.Y = 330 * d - 260 * d * d; o.Tab.R = 620 * d;
            Specks(o, t - 2.2, s.L + 4, 14, 80);
        }

        static readonly double[] Hits = { 1.4, 2.05, 2.65, 3.15, 3.55, 3.9, 4.6 };

        // rechts ist der Weg viel laenger: dann kommt auch der zweite Spieler von links
        static bool FarRight(Space s) { return s.Right - s.R > s.L - s.Left + 250; }

        static Sprite Player(double t, Space s, int side)
        {
            const double z = 0.8;
            double x = side == 1 ? s.R + 51 : s.L - 39, g = 1.1 + side * 0.1;
            int m = side == 1 ? -1 : 1;
            bool far = side == 1 && FarRight(s);
            if (t < g) return far ? In(t, 0.2, 0.8, x, 3, z, 1) : In(t, side * 0.2, g - side * 0.2, x, 3, z, m);
            for (int i = side; i < 6; i += 2)
                if (t >= Hits[i] - 0.06 && t < Hits[i] + 0.24)
                {
                    double u = Cl(t, Hits[i] - 0.06, Hits[i] + 0.24);
                    return new Sprite(x + m * 14 * Sin(Math.PI * u), RY * z + 14 * Sin(Math.PI * u), Fr(16, 24, u)) { M = m, S = z };
                }
            if (t < 4.6) return Still(x, z, 0, m);
            if (t < 5.1) return Still(x, z, t < 4.8 ? Fr(40, 4, Cl(t, 4.6, 4.8)) : Fr(47, 5, Cl(t, 4.85, 5.1)), m);
            return Out(t, 5.1, 0.7, x, 3, z, far ? -1 : -m);
        }

        static void Ping(Pose o, double t, Space s)
        {
            o.Add(Player(t, s, 0)); o.Add(Player(t, s, 1));
            int k = -1;
            while (k < 5 && t >= Hits[k + 1]) k++;
            if (k < 0) return;
            double u = (t - Hits[k]) / (Hits[k + 1] - Hits[k]), c = Cl(t, 1.4, 1.55), right = s.W / 2 + 13, left = -s.W / 2 - 1;
            double small = Math.Min(1, 54 / s.W);
            o.Tab.R = c * (t - 1.4) * 620;
            o.Tab.SX = 1 - (1 - small) * c;
            if (k == 5) { o.Tab.X = right - 190 * u; o.Tab.Y = 10 + 330 * u; return; }
            double a = k == 0 ? 0 : k % 2 == 1 ? right : left, b = k % 2 == 1 ? left : right;
            o.Tab.X = a + (b - a) * u;
            o.Tab.Y = 10 * c + (k < 3 ? 190 : 120) * u * (1 - u);
        }

        static readonly double[] Herd = { 0.55, 0.8, 0.45, 0.7, 0.5, 0.85, 0.6, 0.45, 0.75, 0.55, 0.65 };

        static void Stampede(Pose o, double t, Space s)
        {
            // die Herde ist bei t = 1.35 am Tab, egal wie weit der Weg ist
            for (int i = 0; i < Herd.Length; i++)
            {
                double z = Herd[i], d = t - 1.3 - i * 0.105 - (i % 3) * 0.03;
                o.Add(Roll(s.L, d * 430 / (W * z), z, 1));
            }
            const double q = 0.36;
            if (t < 4.1) { if (t > 2.2) o.Add(In(t, 3.2, 0.9, s.C, 11, q, 1)); }
            else if (t < 4.9) o.Add(Still(s.C, q, t < 4.35 ? 0 : t < 4.55 ? Fr(40, 4, Cl(t, 4.35, 4.55)) : t < 4.75 ? 40 : 0, 1));
            else o.Add(Roll(s.C, (t - 4.9) * 420 / (W * q), q, 1));
            double n = Cl(t, 0.2, 1.1), fl = Cl(t, 1.35, 2);
            o.Tab.X = Sin(t * 80) * 2.4 * n * (1 - Cl(t, 2.5, 2.6));
            o.Tab.Y = t < 1.3 ? 2 * n * Math.Abs(Sin(t * 45)) : 0;
            o.Tab.SY = 1 - 0.88 * fl; o.Tab.SX = 1 + 0.14 * fl; o.Tab.On = t < 2.9;
            if (t > 1.35 && t < 2.5) Specks(o, (t - 1.35) % 0.4, s.C, 10, 80);
        }
    }
}
