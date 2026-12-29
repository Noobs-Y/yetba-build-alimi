using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace BuildAlimi
{
    // ── 맵 이름을 글자로 읽기 (Windows OCR 안 씀) ──
    //   게임 맵 이름은 윈도우 굴림 12px 점 글꼴을 그대로 늘린 것 (2560×1440 에서 한 점 = 2.5px)
    //   → 화면 글자를 다시 점으로 바꾸고, 같은 글꼴로 그린 한글 2350자·숫자·영문과 점 하나하나 맞춰 봄
    static class PixelName
    {
        const int Rows = 12;
        class Glyph { public char C; public int Adv; public uint[] R = new uint[Rows]; public int Ink; }  // R[y] 의 비트 x = 점
        static List<Glyph> table;
        static readonly object lk = new object();

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string face);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int n, out Native.SIZE z);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint c);
        [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int m);

        static List<Glyph> Table()
        {
            lock (lk)
            {
                if (table != null) return table;
                var chars = new StringBuilder("0123456789-'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");
                Encoding ks = Encoding.GetEncoding(949);
                for (int a = 0xB0; a <= 0xC8; a++) for (int b = 0xA1; b <= 0xFE; b++) chars.Append(ks.GetString(new[] { (byte)a, (byte)b }));
                var l = new List<Glyph>();
                const int Cell = 16, Per = 64;
                int n = chars.Length, bh = (n + Per - 1) / Per * Cell;
                using (var bmp = new Bitmap(Per * Cell, bh, PixelFormat.Format32bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black);
                        IntPtr dc = g.GetHdc(), f = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 129, 0, 0, 3, 0, "굴림"), old = SelectObject(dc, f);   // 3 = 번짐 없는 점 글꼴
                        SetTextColor(dc, 0xFFFFFF); SetBkMode(dc, 1);
                        for (int i = 0; i < n; i++)
                        {
                            string s = chars[i].ToString(); Native.SIZE z;
                            TextOutW(dc, i % Per * Cell, i / Per * Cell, s, 1); GetTextExtentPoint32W(dc, s, 1, out z);
                            l.Add(new Glyph { C = chars[i], Adv = Math.Max(1, z.cx) });
                        }
                        SelectObject(dc, old); DeleteObject(f); g.ReleaseHdc(dc);
                    }
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    var px = new int[bmp.Width * bh]; Marshal.Copy(bd.Scan0, px, 0, px.Length); bmp.UnlockBits(bd);
                    for (int i = 0; i < n; i++)
                        for (int y = 0; y < Rows; y++)
                            for (int x = 0; x < Math.Min(Cell, l[i].Adv); x++)
                                if ((px[(i / Per * Cell + y) * bmp.Width + i % Per * Cell + x] & 0xFF) > 127) { l[i].R[y] |= 1u << x; l[i].Ink++; }
                }
                l.RemoveAll(delegate(Glyph g) { return g.Ink == 0; });
                return table = l;
            }
        }

        // 게임 맵 이름과 같은 점 글꼴로 글을 그려 점마다 켜짐/꺼짐
        public static bool[,] Draw(string s, int w, int h, int x0, int y0)
        {
            var d = new bool[w, h];
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Black);
                    IntPtr dc = g.GetHdc(), f = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 129, 0, 0, 3, 0, "굴림"), old = SelectObject(dc, f);
                    SetTextColor(dc, 0xFFFFFF); SetBkMode(dc, 1);
                    TextOutW(dc, x0, y0, s, s.Length);
                    SelectObject(dc, old); DeleteObject(f); g.ReleaseHdc(dc);
                }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) d[x, y] = bmp.GetPixel(x, y).G > 127;
            }
            return d;
        }

        static int Bits(uint v) { v -= (v >> 1) & 0x55555555; v = (v & 0x33333333) + ((v >> 2) & 0x33333333); return (int)(((v + (v >> 4) & 0xF0F0F0F) * 0x1010101) >> 24); }

        // x0 부터 16점 너비를 줄마다 비트로
        static uint[] Window(bool[,] d, int x0)
        {
            var r = new uint[Rows]; int w = d.GetLength(0);
            for (int y = 0; y < Rows; y++) for (int x = 0; x < 30 && x0 + x < w; x++) if (d[x0 + x, y]) r[y] |= 1u << x;
            return r;
        }

        static int Cost(Glyph g, uint[] win, int limit)
        {
            int c = 0; uint mask = (1u << g.Adv) - 1;
            for (int y = 0; y < Rows; y++) { c += Bits((win[y] & mask) ^ g.R[y]); if (c >= limit) return limit; }
            return c;
        }
        // 점으로 바꾸기: 한 점 = k px, 글자칸 왼쪽 위 = (ox, oy)
        static bool[,] Dots(float[,] v, double k, double ox, double oy, int w)
        {
            var d = new bool[w, Rows]; int vw = v.GetLength(0), vh = v.GetLength(1);
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < w; x++)
                {
                    double s = 0; int n = 0;
                    for (int j = 1; j <= 3; j++) for (int i = 1; i <= 3; i++)
                    {
                        int px = (int)Math.Floor(ox + (x + i * 0.25) * k), py = (int)Math.Floor(oy + (y + j * 0.25) * k); n++;
                        if (px >= 0 && py >= 0 && px < vw && py < vh) s += v[px, py];
                    }
                    d[x, y] = s / n > 0.5;
                }
            return d;
        }

        // sig = MapNames.Extract(src) 결과. err = 안 맞는 점 비율 (0 = 완전히 같음). 못 읽으면 null
        public static string Read(Bitmap src, NameSig sig, out float err)
        {
            err = 1f;
            if (sig == null || sig.Src.Height < 8) return null;
            float[,] v; MapDigits.Glyphs(src, out v);
            List<Glyph> t = Table();
            Rectangle r = sig.Src;
            // 1) 점 크기·시작 자리 후보: 첫 글자가 잘 맞는 것 몇 개만 남김
            var cand = new List<double[]>();
            for (int ink = 9; ink <= Rows; ink++)
                for (int e = -2; e <= 2; e++)
                {
                    double k = (r.Height + e * 0.5) / ink;
                    if (k < 0.9) continue;
                    for (int top = 0; top + ink <= Rows; top++)
                        for (int lead = 0; lead <= 2; lead++)
                        {
                            double ox = r.X - lead * k, oy = r.Y - top * k;
                            uint[] win = Window(Dots(v, k, ox, oy, 28), 0);
                            int best = 60;
                            foreach (Glyph g in t) if (g.Adv >= 10) best = Math.Min(best, Cost(g, win, best));
                            // 숫자로 시작하는 이름(12지신 등): 숫자 1~2개 + 그다음 한글로도 맞춰 봄
                            int dig = 0; uint[] rest = win;
                            for (int n = 1; n <= 2; n++)
                            {
                                int db = 60, adv = 6;
                                foreach (Glyph g in t) if (g.C >= '0' && g.C <= '9') { int q = Cost(g, rest, db); if (q < db) { db = q; adv = g.Adv; } }
                                dig += db + 1;
                                if (dig >= best) break;
                                var nx = new uint[Rows]; for (int y = 0; y < Rows; y++) nx[y] = rest[y] >> adv;
                                rest = nx; int hb = 60;
                                foreach (Glyph g in t) if (g.Adv >= 10) hb = Math.Min(hb, Cost(g, rest, hb));
                                best = Math.Min(best, dig + hb);
                            }
                            cand.Add(new[] { best, k, ox, oy });
                        }
                }
            cand.Sort(delegate(double[] a, double[] b) { return a[0].CompareTo(b[0]); });
            // 2) 남은 후보로 이름 전체를 읽음 (글자 폭을 이어 붙여 안 맞는 점이 가장 적은 길)
            string text = null;
            // 작은 화면은 글자 자리가 반 점쯤 어긋나 잘못 읽힘 → 그래도 못 읽었을 때만 자리를 옮겨 가며 다시 (move 1~8)
            for (int move = 0; move < 9 && (move == 0 || err > 0.05f); move++)
            for (int c = 0; c < Math.Min(move == 0 ? 8 : 3, cand.Count) && err > 0.006f; c++)
            for (int fine = 0; fine < (move == 0 ? 9 : 5) && err > 0.006f; fine++)   // 긴 이름은 점 크기가 1%만 달라도 끝에서 어긋남
            {
                double k = cand[c][1] * (1 + (fine + 1) / 2 * (fine % 2 == 0 ? 0.004 : -0.004)), ox = cand[c][2], oy = cand[c][3];
                if (move > 0) { int q = move <= 4 ? move - 1 : move; ox += (q % 3 - 1) * 0.35 * k; oy += (q / 3 - 1) * 0.35 * k; }
                int w = (int)Math.Round((r.Right - ox) / k);        // 마지막 글자의 잉크 끝까지
                if (w < 6 || w > 400) continue;
                int full = w + 14;
                bool[,] d = Dots(v, k, ox, oy, full);
                for (int x = w + 1; x < full; x++) for (int y = 0; y < Rows; y++) d[x, y] = false;   // 이름 뒤 번호는 안 봄
                int inkAll = 0; for (int x = 0; x <= w; x++) for (int y = 0; y < Rows; y++) if (d[x, y]) inkAll++;
                if (inkAll == 0) continue;
                var cost = new int[full + 1]; var from = new int[full + 1]; var ch = new char[full + 1];
                for (int i = 1; i <= full; i++) cost[i] = int.MaxValue;
                for (int x = 0; x < w - 2; x++)
                {
                    if (cost[x] == int.MaxValue) continue;
                    var bestAt = new Dictionary<int, int>(); uint[] win = Window(d, x);
                    foreach (Glyph g in t)
                    {
                        int to = x + g.Adv, lim; if (to > full) continue;
                        if (!bestAt.TryGetValue(g.Adv, out lim)) lim = 60;
                        int q = Cost(g, win, lim);
                        if (q >= lim) continue;
                        bestAt[g.Adv] = q;
                        if (g.Adv < 10) q += g.C <= '9' ? 1 : 3;                                  // 한글 한 글자를 영문·기호 두 개로 쪼개 읽지 않게
                        if (cost[x] + q < cost[to]) { cost[to] = cost[x] + q; from[to] = x; ch[to] = g.C; }
                    }
                }
                for (int end = Math.Max(3, w - 2); end <= full; end++)
                {
                    if (cost[end] == int.MaxValue) continue;
                    int left = 0; for (int x = end; x <= w; x++) for (int y = 0; y < Rows; y++) if (d[x, y]) left++;   // 글자로 안 덮인 점도 틀린 것
                    float er = (cost[end] + left) / (float)inkAll;
                    if (er >= err) continue;
                    var sb = new StringBuilder();
                    for (int x = end; x > 0; x = from[x]) sb.Insert(0, ch[x]);
                    err = er; text = sb.ToString();
                }
            }
            return text;
        }
    }
}
