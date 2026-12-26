using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace BuildAlimi
{
    // ── 출력창 공통 그림: 상자 없이 구리·금 부품 + 얇은 테두리 글씨 (2026-12-26 사용자가 고른 모양) ──
    //   길이는 모두 "기본 글씨 18pt일 때 px". 창마다 g.ScaleTransform(u, u) 로 키워서 씀
    static class Deco
    {
        public static readonly Color Gold = Theme.Hex(0xFFC94D), Cream = Theme.Hex(0xFFF3CF), Label = Theme.Hex(0xF0DFBE),
            Faded = Theme.Hex(0xCDBD98), White = Color.White, Hunt = Theme.Hex(0xFF9A6A), Up = Theme.Hex(0x9CF5B4);
        public static readonly Color BarMagi = Theme.Hex(0x4FBF78), BarPar = Theme.Hex(0xA874E8), BarParty = Theme.Hex(0x5E9CEB), BarHot = Theme.Hex(0xF5B838);
        static readonly Color CopperHi = Theme.Hex(0xF0C08C), CopperLo = Theme.Hex(0x7A4322), Dark = Theme.Hex(0x1E0E06), Gem1 = Theme.Hex(0xF2C07A), Gem2 = Theme.Hex(0x241007);

        static readonly StringFormat SF = MakeSf();
        static StringFormat MakeSf()
        {
            var sf = new StringFormat(StringFormat.GenericTypographic);
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return sf;
        }
        static readonly Bitmap measureBmp = new Bitmap(1, 1);
        static readonly Graphics measure = Graphics.FromImage(measureBmp);

        // 배율: 글꼴 크기를 따르되 창이 좁으면 줄임 (w = 창 폭 px, 0 = 상관없음)
        public static float Unit(Font f, float w, float minW)
        {
            float u = Math.Max(0.6f, f.SizeInPoints * Theme.Dpi / 72f / 24f);
            return w > 0 ? Math.Min(u, w / minW) : u;
        }

        public static void Begin(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
        }

        static FontStyle Style(FontFamily ff)
        {
            foreach (FontStyle s in new[] { FontStyle.Bold, FontStyle.Regular, FontStyle.Italic }) if (ff.IsStyleAvailable(s)) return s;
            return FontStyle.Bold | FontStyle.Italic;
        }

        public static float Width(FontFamily ff, string s, float px)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            using (var f = new Font(ff, px, Style(ff), GraphicsUnit.Pixel)) return measure.MeasureString(s, f, 100000, SF).Width;
        }

        // 폭에 맞게 줄인 글씨 크기 (min 밑으로는 안 줄임)
        public static float Fit(FontFamily ff, string s, float px, float min, float maxW)
        {
            float w;
            while (px > min && (w = Width(ff, s, px)) > maxW) px = Math.Max(min, Math.Min(px - 0.25f, px * maxW / w));
            return px;
        }

        // 폭을 넘으면 뒤를 … 로
        public static string Cut(FontFamily ff, string s, float px, float maxW)
        {
            if (Width(ff, s, px) <= maxW) return s;
            while (s.Length > 1 && Width(ff, s + "…", px) > maxW) s = s.Substring(0, s.Length - 1);
            return s + "…";
        }

        // 띄어쓰기에서 줄 나누기 (한 낱말이 폭보다 길면 글자에서)
        public static List<string> Wrap(FontFamily ff, string s, float px, float maxW)
        {
            var lines = new List<string>();
            string cur = "";
            foreach (string word0 in (s ?? "").Split(' '))
            {
                string word = word0;
                if (cur.Length > 0 && Width(ff, cur + " " + word, px) <= maxW) { cur += " " + word; continue; }
                if (cur.Length > 0) { lines.Add(cur); cur = ""; }
                while (word.Length > 1 && Width(ff, word, px) > maxW)
                {
                    int n = word.Length - 1;
                    while (n > 1 && Width(ff, word.Substring(0, n), px) > maxW) n--;
                    lines.Add(word.Substring(0, n)); word = word.Substring(n);
                }
                cur = word;
            }
            if (cur.Length > 0 || lines.Count == 0) lines.Add(cur);
            return lines;
        }

        // 글자 모양에 색 입히기: 옅은 그림자 + 얇은 짙은 테두리 (큰 글씨만 위아래 색 번짐)
        public static void Paint(Graphics g, GraphicsPath p, float px, Color c, RectangleF box)
        {
            bool big = px > 24;
            float k = big ? 1f : 0.75f;
            using (var pen = new Pen(Color.FromArgb(34, 10, 4, 0), 9 * k) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            using (var pen = new Pen(Color.FromArgb(70, 10, 4, 0), 6 * k) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            using (var pen = new Pen(Color.FromArgb(225, 24, 11, 5), big ? 3f : 2.3f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            if (big) using (var b = Theme.Grad(box, Theme.Mix(c, Color.White, 0.4f), Theme.Mix(c, Theme.Hex(0xB87A30), 0.14f), 90f)) g.FillPath(b, p);
            else using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        // y = 글자 밑줄(기준선). align 0 왼쪽 / 1 가운데 / 2 오른쪽. 돌려주는 값 = 글자 폭
        public static float Text(Graphics g, FontFamily ff, string s, float x, float y, float px, Color c, int align)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            float w = Width(ff, s, px);
            if (align == 2) x -= w; else if (align == 1) x -= w / 2;
            FontStyle fs = Style(ff);
            using (var p = new GraphicsPath(FillMode.Winding))
            {
                p.AddString(s, ff, (int)fs, px, new PointF(x, y - ff.GetCellAscent(fs) * px / ff.GetEmHeight(fs)), SF);
                Paint(g, p, px, c, new RectangleF(x, y - px, w + 1, px * 1.25f));
            }
            return w;
        }

        public static void Circle(Graphics g, float cx, float cy, float r, Brush b) { g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2); }

        public static void Glow(Graphics g, float cx, float cy, float r, Color c, int a)
        {
            if (a <= 0) return;
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (var b = new PathGradientBrush(p) { CenterColor = Theme.A(c, a), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(b, p);
            }
        }

        // 구리 동그라미: 금색 테두리가 곧 진행 정도 (0~1)
        public static void Seal(Graphics g, float cx, float cy, float r, double prog)
        {
            for (int k = 4; k > 0; k--) using (var b = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) Circle(g, cx, cy + 1.5f, r + k, b);
            var all = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (var b = new LinearGradientBrush(all, CopperHi, Theme.Hex(0x6E3A1C), 60f)) Circle(g, cx, cy, r, b);
            using (var b = new SolidBrush(Dark)) Circle(g, cx, cy, r - 1.8f, b);
            float t = 5.4f, q = r - 1.8f - 1.4f - t / 2;
            var ring = new RectangleF(cx - q, cy - q, 2 * q, 2 * q);
            using (var p = new Pen(Theme.Hex(0x4A3020), t)) g.DrawEllipse(p, ring);
            if (prog > 0)
                using (var br = new LinearGradientBrush(all, Theme.Hex(0xFFE08A), Theme.Hex(0xE39A2E), 90f))
                using (var p = new Pen(br, t)) g.DrawArc(p, ring, -90, (float)(360 * Math.Min(1, prog)));
            float i = q - t / 2 - 1.4f;
            using (var b = new LinearGradientBrush(new RectangleF(cx - i, cy - i, 2 * i, 2 * i), Theme.Hex(0x9A6A40), Theme.Hex(0x55341C), 90f)) Circle(g, cx, cy, i, b);
            i -= 1.1f;
            using (var pa = new GraphicsPath())
            {
                pa.AddEllipse(cx - i, cy - i, 2 * i, 2 * i);
                using (var b = new PathGradientBrush(pa) { CenterPoint = new PointF(cx, cy - i * .35f), CenterColor = Theme.Hex(0x5A3418), SurroundColors = new[] { Theme.Hex(0x24120A) } }) g.FillPath(b, pa);
            }
        }

        static GraphicsPath Cap(float x, float y, float w, float h)
        {
            var p = new GraphicsPath();
            w = Math.Max(w, h + 0.1f);
            p.AddArc(x, y, h, h, 90, 180); p.AddArc(x + w - h, y, h, h, 270, 180); p.CloseFigure();
            return p;
        }

        // 구리 테두리 긴 통 (버튼·막대 바탕). lo = 아래 색, hi = 위 색
        public static void Tube(Graphics g, float x, float y, float w, float h, Color lo, Color hi)
        {
            for (int k = 3; k > 0; k--)
                using (var p = Cap(x - k, y - k + 1.5f, w + 2 * k, h + 2 * k)) using (var b = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillPath(b, p);
            using (var p = Cap(x, y, w, h)) using (var b = new LinearGradientBrush(new RectangleF(x, y - 1, w, h + 2), Theme.Hex(0xE8B07E), CopperLo, 90f)) g.FillPath(b, p);
            using (var p = Cap(x + 1.6f, y + 1.6f, w - 3.2f, h - 3.2f)) using (var b = new SolidBrush(Theme.Hex(0x1E0A05))) g.FillPath(b, p);
            Fill(g, x + 2.8f, y + 2.8f, w - 5.6f, h - 5.6f, Theme.Mix(hi, Color.White, 0.12f), hi, lo, Theme.Mix(lo, hi, 0.25f));
        }

        static void Fill(Graphics g, float x, float y, float w, float h, Color a, Color b1, Color c, Color d)
        {
            using (var p = Cap(x, y, w, h))
            using (var b = new LinearGradientBrush(new RectangleF(x, y - 1, Math.Max(1, w), h + 2), b1, c, 90f))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { a, b1, c, d }, Positions = new[] { 0, .33f, .8f, 1f } };
                g.FillPath(b, p);
            }
        }

        static readonly Color WoodLo = Theme.Hex(0x24140B), WoodHi = Theme.Hex(0x3E2716);
        public static void Plate(Graphics g, float x, float y, float w, float h) { Tube(g, x, y, w, h, WoodLo, WoodHi); }

        // 작은 버튼 (켜짐 = 금색)
        public static void Button(Graphics g, FontFamily ff, float x, float y, float w, float h, string t, float px, bool on, bool faded)
        {
            Tube(g, x, y, w, h, on ? Theme.Hex(faded ? 0x6E4A20 : 0xB06A20) : WoodLo, on ? Theme.Hex(faded ? 0x9A7840 : 0xF0B848) : WoodHi);
            Text(g, ff, t, x + w / 2, y + h / 2 + px * 0.36f, px, on && !faded ? Theme.Hex(0xFFF6DC) : faded ? Faded : Label, 1);
        }

        // 남은 양 막대
        public static void Bar(Graphics g, float x, float y, float w, float h, double f, Color c)
        {
            Tube(g, x, y, w, h, Theme.Hex(0x160A05), Theme.Hex(0x2A1910));
            float iw = w - 5.6f, ih = h - 5.6f;
            Fill(g, x + 2.8f, y + 2.8f, Math.Max(ih, (float)(iw * Math.Max(0, Math.Min(1, f)))), ih, Theme.Mix(c, Color.White, .35f), c, Theme.Mix(c, Color.Black, .38f), Theme.Mix(c, Color.Black, .2f));
        }
        public static void BarGlow(Graphics g, float x, float y, float w, float h)
        {
            for (int k = 7; k > 0; k--) using (var p = Cap(x - k, y - k, w + 2 * k, h + 2 * k)) using (var b = new SolidBrush(Color.FromArgb(16, 255, 200, 80))) g.FillPath(b, p);
        }

        public static void Gem(Graphics g, float cx, float cy, float r, int a)
        {
            foreach (float k in new[] { r, r * 0.7f })
                using (var b = new SolidBrush(Theme.A(k == r ? Gem2 : Gem1, a)))
                    g.FillPolygon(b, new[] { new PointF(cx - k, cy), new PointF(cx, cy - k), new PointF(cx + k, cy), new PointF(cx, cy + k) });
        }

        // 양 끝이 흐려지는 구리 줄 + 가운데 마름모
        public static void Rule(Graphics g, float x, float y, float w)
        {
            Color z = Color.FromArgb(0, 226, 160, 96), m = Color.FromArgb(235, 232, 172, 108);
            using (var s = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(s, x + w * .1f, y + 1.5f, w * .8f, 1.5f);
            using (var b = new LinearGradientBrush(new RectangleF(x - 1, y, w + 2, 2), z, z, 0f))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { z, m, m, z }, Positions = new[] { 0, .18f, .82f, 1f } };
                g.FillRectangle(b, x, y, w, 1.5f);
            }
            Gem(g, x + w / 2, y + .7f, 6, 255);
        }

        public static void VLine(Graphics g, float x, float y, float h)
        {
            Color z = Color.FromArgb(0, 232, 172, 108);
            using (var b = new LinearGradientBrush(new RectangleF(0, y - 1, 2, h + 2), z, z, 90f))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { z, Color.FromArgb(220, 232, 172, 108), z }, Positions = new[] { 0, .5f, 1f } };
                g.FillRectangle(b, x, y, 1.5f, h);
            }
        }

        // 동그란 체크
        public static void Check(Graphics g, float cx, float cy, bool on)
        {
            for (int k = 3; k > 0; k--) using (var b = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) Circle(g, cx, cy + 1, 10 + k, b);
            using (var b = new LinearGradientBrush(new RectangleF(cx - 10, cy - 10, 20, 20), CopperHi, CopperLo, 60f)) Circle(g, cx, cy, 10, b);
            using (var b = new SolidBrush(Theme.Hex(0x24120A))) Circle(g, cx, cy, 7.4f, b);
            if (!on) return;
            using (var b = new LinearGradientBrush(new RectangleF(cx - 8, cy - 8, 16, 16), Theme.Hex(0xFFDF8C), Theme.Hex(0xD98F28), 90f)) Circle(g, cx, cy, 7.4f, b);
            using (var p = new Pen(Theme.Hex(0x3A1C08), 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(cx - 3.6f, cy + .2f), new PointF(cx - 1, cy + 3), new PointF(cx + 4, cy - 3) });
        }

        // 네모 구리 액자 (안쪽은 어둡게). a = 0~255
        public static void Frame(Graphics g, RectangleF r, int a)
        {
            for (int k = 4; k > 0; k--) using (var b = new SolidBrush(Color.FromArgb(24 * a / 255, 0, 0, 0))) g.FillRectangle(b, r.X - k, r.Y - k + 1.5f, r.Width + 2 * k, r.Height + 2 * k);
            using (var b = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Theme.A(CopperHi, a), Theme.A(CopperLo, a), 60f))
            using (var p = new Pen(b, 2)) g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            using (var b = new SolidBrush(Theme.A(Dark, a))) g.FillRectangle(b, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
        }
    }

    // ── 사냥 중 펫 둘레 효과: 기린이 머리 위에 나타났다 사라지고, 청록 고리·구름이 발밑에 돎 ──
    static class KirinFx
    {
        public const double Cycle = 2.8;
        // 펫 보이는 가운데(ex, ey) 기준 위치 (그림 점 단위, 화면에선 z배)
        public const int KX = -33, KY = -98, KW = 70, KH = 74, SideX = -98, SideY = -58, EX = -44, EY = -27, EW = 91, EH = 54;
        static Bitmap[] kirin, ring, cloud;
        static bool tried;

        public static bool Ready { get { Load(); return kirin != null; } }

        static void Load()
        {
            if (tried) return;
            tried = true;
            try
            {
                var asm = typeof(KirinFx).Assembly;
                if (asm.GetManifestResourceStream("fx_k0.png") == null) return;
                var k = new Bitmap[4]; var r = new Bitmap[7]; var c = new Bitmap[7];
                for (int i = 0; i < 4; i++) k[i] = Read(asm, "fx_k" + i + ".png");
                for (int i = 0; i < 7; i++)
                    using (Bitmap s = Read(asm, "fx_e" + i + ".png"))
                    {
                        // 한 장에 같이 그려진 청록 고리와 구름을 색으로 나눔 (맨 위 4줄은 다른 그림 조각)
                        r[i] = new Bitmap(s.Width, s.Height); c[i] = new Bitmap(s.Width, s.Height);
                        for (int y = 4; y < s.Height; y++)
                            for (int x = 0; x < s.Width; x++)
                            {
                                Color p = s.GetPixel(x, y);
                                if (p.A > 0) (p.G > p.R + 14 || p.B > p.R + 14 ? r : c)[i].SetPixel(x, y, p);
                            }
                    }
                ring = r; cloud = c; kirin = k;
            }
            catch { }
        }

        static Bitmap Read(System.Reflection.Assembly asm, string name)
        {
            using (Stream s = asm.GetManifestResourceStream(name)) using (var b = new Bitmap(s)) return new Bitmap(b);
        }

        static double Smooth(double v) { v = Math.Max(0, Math.Min(1, v)); return v * v * (3 - 2 * v); }

        // 기린이 보이는 정도 (0 = 없음, 1 = 다 보임)
        public static double Visible(double t) { return t < .3 ? 0 : t < .65 ? (t - .3) / .35 : t < 1.75 ? 1 : t < 2.15 ? 1 - (t - 1.75) / .4 : 0; }

        static void Put(Graphics g, Bitmap m, float x, float y, int z, double alpha)
        {
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.SmoothingMode = SmoothingMode.None;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = (float)Math.Max(0, Math.Min(1, alpha)) });
                g.DrawImage(m, new Rectangle((int)Math.Round(x), (int)Math.Round(y), m.Width * z, m.Height * z), 0, 0, m.Width, m.Height, GraphicsUnit.Pixel, ia);
            }
            g.Restore(st);
        }

        // 펫 뒤: 기린. t = 한 바퀴 안의 초
        public static void Back(Graphics g, float ex, float ey, int z, double t, bool side)
        {
            if (!Ready) return;
            double v = Visible(t);
            if (v <= 0) return;
            float x = ex + (side ? SideX : KX) * z, y = ey + (side ? SideY : KY) * z + (int)(Math.Sin(t / Cycle * 4 * Math.PI) * z);
            Deco.Glow(g, x + 35 * z, y + 40 * z, 46 * z, Theme.Hex(0xFFC860), (int)(75 * v));
            double p = (1 - v) * 4; int a = (int)Math.Floor(p); double f = Smooth(p - a);
            if (a < 4) Put(g, kirin[a], x, y, z, a == 0 ? Math.Min(1, (1 - f) * 1.5) : 1 - f * .8);
            if (a + 1 < 4 && f > 0) Put(g, kirin[a + 1], x, y, z, f);
        }

        // 펫 앞: 구름 다음 고리
        public static void Front(Graphics g, float ex, float ey, int z, double t)
        {
            if (!Ready) return;
            Layer(g, cloud, ex, ey, z, t / 1.4, 1); Layer(g, cloud, ex, ey, z, (t - 1.4) / 1.4, 1);
            Layer(g, ring, ex, ey, z, t, .8); Layer(g, ring, ex, ey, z, t - 1.4, .8);
        }

        // 장면 7장을 겹쳐 가며 부드럽게 (u = 0~1)
        static void Layer(Graphics g, Bitmap[] e, float ex, float ey, int z, double u, double alpha)
        {
            if (u <= 0 || u >= 1) return;
            double p = u * 8 - 1; int a = (int)Math.Floor(p); double f = Smooth((p - a - .25) / .5);
            float x = ex + EX * z, y = ey + EY * z;
            if (a >= 0 && a < 7 && f < 1) Put(g, e[a], x, y, z, alpha * (a + 1 < 7 ? Math.Min(1, (1 - f) * 1.6) : 1 - f));
            if (a + 1 < 7 && f > 0) Put(g, e[a + 1], x, y, z, alpha * (a >= 0 ? Math.Min(1, f * 1.6) : f));
        }
    }
}
