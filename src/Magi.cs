using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace BuildAlimi
{
    // ── 게임 화면 왼쪽 위 "마기지체   159초" 줄 읽기 (OCR 안 씀, 게임 글꼴 점 그림과 비교) ──
    //   마기지체 = 마기 쿨타임(180초). 다른 마법(노도성황·만파지독…)도 같이 걸리면 줄이 여러 개라, 어느 줄이든 이름을 찾아 읽음
    //   숫자는 오른쪽에 맞춰 찍힘: 이름 첫 점에서 62·68·74칸째에 백·십·일의 자리, 80칸째에 "초" (2026-12-25 캡처로 잼)
    //   하나라도 애매하면 못 읽은 것(-1)으로 봄
    public static class MagiOcr
    {
        static readonly string[] NameRows = {
            "######..#...######..#...#######.#....###..#.#",
            "#....#..#........#..#......#....#.........#.#",
            "#....#..#........#..#......#....#...#####.#.#",
            "#....#..#........#..#......#....#.....#...#.#",
            "#....#..#........#..#......#....#.....#...#.#",
            "#....#..###.....#...#.....#.#...#.....#.###.#",
            "#....#..#.......#...#.....#.#...#.....#...#.#",
            "#....#..#......#....#....#...#..#....#.#..#.#",
            "#....#..#.....#.....#....#...#..#....#.#..#.#",
            "######..#...##......#...#.....#.#...#...#.#.#",
            "........#...........#...........#.........#.#" };
        static readonly string[] UnitRows = {
            "....###...", "..........", "..#######.", ".....#....", "....#.#...", "...#...#..",
            ".##.....#.", ".....#....", ".....#....", "##########", ".........." }; // "초"
        const int UnitCol = 80, OneCol = 74, Pitch = 6;
        const float MaxName = 0.34f, MaxBlock = 0.42f, MaxDigit = 0.36f, MaxDoubt = 0.42f, MaxUnit = 0.40f, MaxBlank = 0.08f;

        static bool[,] Make(string[] rows)
        {
            var m = new bool[rows[0].Length, 11];
            for (int y = 0; y < 11 && y < rows.Length; y++) for (int x = 0; x < rows[y].Length; x++) m[x, y] = rows[y][x] == '#';
            return m;
        }
        static readonly bool[,] name = Make(NameRows), unit = Make(UnitRows);
        static readonly bool[][,] digits = Array.ConvertAll(ShardOcr.DigitRows, s => Make(s.Split(' ')));

        // 흰 글씨 진하기 0~1 을 미리 더해 둔 표 (네모 평균을 바로 구함)
        class Ink
        {
            public int W, H; public float[] V; double[] S;
            public Ink(Bitmap b, int lo, int hi)
            {
                W = b.Width; H = b.Height; V = new float[W * H]; S = new double[(W + 1) * (H + 1)];
                BitmapData bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px; int st;
                try { st = bd.Stride; px = new byte[st * H]; Marshal.Copy(bd.Scan0, px, 0, px.Length); }
                finally { b.UnlockBits(bd); }
                for (int y = 0; y < H; y++)
                {
                    double row = 0;
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * st + x * 4, m = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                        float v = m <= lo ? 0f : m >= hi ? 1f : (m - lo) / (float)(hi - lo);
                        V[y * W + x] = v; row += v;
                        S[(y + 1) * (W + 1) + x + 1] = S[y * (W + 1) + x + 1] + row;
                    }
                }
            }
            public float At(int x, int y) { return x < 0 || y < 0 || x >= W || y >= H ? 0f : V[y * W + x]; }
            double Sum(double x, double y) // (0,0)~(x,y) 합. 픽셀 중간이면 걸친 만큼
            {
                x = Math.Max(0, Math.Min(W, x)); y = Math.Max(0, Math.Min(H, y));
                int xi = Math.Min(W - 1, (int)x), yi = Math.Min(H - 1, (int)y); double fx = x - xi, fy = y - yi;
                int a = yi * (W + 1) + xi, b = a + W + 1;
                return (S[a] * (1 - fx) + S[a + 1] * fx) * (1 - fy) + (S[b] * (1 - fx) + S[b + 1] * fx) * fy;
            }
            public float Avg(double x, double y, double w, double h) { return (float)((Sum(x + w, y + h) - Sum(x, y + h) - Sum(x + w, y) + Sum(x, y)) / (w * h)); }
        }

        // 점 그림과의 차이 (0 = 똑같음). worst = 가로 토막 중 가장 큰 차이
        static float Diff(Ink im, double x, double y, double c, bool[,] t, int blocks, out float worst)
        {
            int w = t.GetLength(0); double dd = 0, ss = 0; worst = 0;
            for (int k = 0; k < blocks; k++)
            {
                double d = 0, s = 0;
                for (int i = k * w / blocks; i < (k + 1) * w / blocks; i++)
                    for (int j = 0; j < 11; j++)
                    {
                        float a = im.Avg(x + i * c, y + j * c, c, c), b = t[i, j] ? 1f : 0f;
                        d += Math.Abs(a - b); s += a + b;
                    }
                dd += d; ss += s; if (s > 0) worst = Math.Max(worst, (float)(d / s));
            }
            return ss > 0 ? (float)(dd / ss) : 1f;
        }

        // 게임 화면에서 이 줄들이 뜨는 곳. cell = 글자 점 하나 크기(px) 어림값
        public static Rectangle Area(Rectangle client, out double cell)
        {
            double k, ox, oy; CamModel.View(client, out k, out ox, out oy);
            cell = 2.22 * k; // 2560 최대화 창에서 2.54
            var r = Rectangle.FromLTRB((int)(ox + 55 * k), (int)(oy + 18 * k), (int)(ox + 300 * k), (int)(oy + 480 * k));
            r.Intersect(client);
            return r;
        }

        // 남은 초. 줄이 없거나 애매하면 -1
        public static int Read(Bitmap src, double cell, StringBuilder log)
        {
            if (src == null || src.Width < 40 || src.Height < 12) return -1;
            int v = Read(new Ink(src, 150, 230), cell, log);                  // 밝은 바닥 무늬가 덜 섞이는 기준
            return v >= 0 ? v : Read(new Ink(src, 100, 210), cell, log);      // 해상도가 낮아 글자가 흐린 화면
        }

        static int Read(Ink im, double cell, StringBuilder log)
        {
            int lo = (int)Math.Floor(cell * 0.85 * 10) - 1, hi = (int)Math.Ceiling(cell * 1.18 * 10) + 1;
            for (int y = 0; y < im.H - lo; y++)
                for (int x = 0; x < im.W; x++)
                {
                    // "마"의 왼쪽 세로획: 위와 왼쪽이 비어 있고 10점 길이
                    if (im.At(x, y) < 0.5f || im.At(x, y - 1) >= 0.5f || im.At(x - 1, y) >= 0.5f) continue;
                    int n = 1; while (n <= hi && im.At(x, y + n) >= 0.5f) n++;
                    if (n < lo || n > hi) continue;
                    double c = n / 10.0;
                    if (log != null) log.Append("[" + x + "," + y + " " + n + " " + im.Avg(x + 5 * c, y, c, 10 * c).ToString("0.00") + " " + im.Avg(x + 8 * c, y, c, 11 * c).ToString("0.00") + " " + im.Avg(x + 1.4 * c, y + 1.5 * c, 3.2 * c, 7 * c).ToString("0.00") + "]");
                    if (im.Avg(x + 4.8 * c, y, 1.2 * c, 10 * c) < 0.35f || im.Avg(x + 7.8 * c, y, 1.2 * c, 11 * c) < 0.35f || im.Avg(x + 1.4 * c, y + 1.5 * c, 3.2 * c, 7 * c) > 0.25f) continue;
                    int v = ReadLine(im, x, y, c, log);
                    if (v != NotMagi) return v;
                }
            return -1;
        }

        const int NotMagi = -2;

        static int ReadLine(Ink im, double x0, double y0, double c0, StringBuilder log)
        {
            float best = 9, block = 9; double bx = x0, by = y0, bc = c0;
            for (int pass = 0; pass < 2; pass++)
            {
                double cx = bx, cy = by, cc = bc, step = pass == 0 ? 0.25 : 0.1, f = pass == 0 ? 0.03 : 0.007;
                for (int ic = -4; ic <= 3; ic++) for (int ix = -2; ix <= 2; ix++) for (int iy = -2; iy <= 2; iy++)
                {
                    float w; double c = cc * (1 + ic * f), px = cx + ix * step * cc, py = cy + iy * step * cc;
                    float d = Diff(im, px, py, c, name, 4, out w);
                    if (d < best) { best = d; block = w; bx = px; by = py; bc = c; }
                }
                if (best > 0.6f) break;
            }
            if (log != null) log.Append("이름 " + best.ToString("0.00") + "/" + block.ToString("0.00") + " 점 " + bc.ToString("0.00"));
            if (best > MaxName || block > MaxBlock) { if (log != null) log.Append(" 아님; "); return NotMagi; }

            double ax, ay;
            float u = Best(im, bx + UnitCol * bc, by, bc, unit, out ax, out ay);
            if (log != null) log.Append(" 초 " + u.ToString("0.00"));
            if (u > MaxUnit) return -1;
            int value = 0, mul = 1;
            for (int k = 0; k < 4; k++) // 일의 자리부터 왼쪽으로, 빈칸이 나올 때까지
            {
                double ex = bx + (OneCol - k * Pitch) * bc;
                if (k > 0 && im.Avg(ex, by, 5 * bc, 10 * bc) <= MaxBlank) { if (log != null) log.Append(" → " + value + "; "); return value; }
                if (k == 3) break; // 네 자리는 없음
                int d = -1; float s = 9; double dx = 0, dy = 0;
                for (int n = 0; n < 10; n++) { float q = Best(im, ex, by, bc, digits[n], out ax, out ay); if (q < s) { s = q; d = n; dx = ax; dy = ay; } }
                float doubt = Doubt(im, dx, dy, bc, d);
                if (log != null) log.Append(" " + d + "(" + s.ToString("0.00") + "/" + doubt.ToString("0.00") + ")");
                if (s > MaxDigit || doubt > MaxDoubt) return -1;
                value += d * mul; mul *= 10;
            }
            return -1;
        }

        static float Best(Ink im, double x, double y, double c, bool[,] t, out double bx, out double by)
        {
            float best = 9, w; bx = x; by = y;
            for (int ix = -3; ix <= 3; ix++) for (int iy = -2; iy <= 2; iy++)
            {
                double px = x + ix * 0.15 * c, py = y + iy * 0.15 * c;
                float d = Diff(im, px, py, c, t, 1, out w);
                if (d < best) { best = d; bx = px; by = py; }
            }
            return best;
        }

        // 다른 숫자일 의심 (두 숫자가 서로 다른 점만 봄, 0.5 = 반반)
        static float Doubt(Ink im, double x, double y, double c, int d)
        {
            float worst = 0;
            for (int n = 0; n < 10; n++)
            {
                if (n == d) continue;
                float err = 0; int cnt = 0;
                for (int i = 0; i < 5; i++) for (int j = 0; j < 11; j++)
                    if (digits[d][i, j] != digits[n][i, j]) { err += Math.Abs(im.Avg(x + i * c, y + j * c, c, c) - (digits[d][i, j] ? 1f : 0f)); cnt++; }
                worst = Math.Max(worst, err / cnt);
            }
            return worst;
        }
    }

    // ── 마기지체 남은 시간 (화면 스레드에서만 사용) ──
    //   쿨타임 180초가 뜨는 순간부터 90초 = 마기 지속시간. 막대 숫자는 게임 초 − 90 이라 어긋나지 않음
    public class MagiTimer
    {
        public const int BarSec = 90, HotSec = 30, RedSec = 3;
        const double KeepSec = 2, EndMsgSec = 2.5; // 글자가 잠깐 안 보여도 2초는 이어 감
        public int AlertSec = 10;
        public string Say;      // 말할 것 (읽어 간 쪽에서 비움)
        public bool SayEnd;     // 마기 지속 끝을 방금 지남 (읽어 간 쪽에서 비움)
        int sec = -1, cand = -1; bool armed = true;
        DateTime seen, candAt, endAt = DateTime.MinValue;

        public void Reset() { sec = cand = -1; armed = true; Say = null; SayEnd = false; endAt = DateTime.MinValue; }

        // v = 읽은 초 (-1 = 안 보임)
        public void Feed(int v, DateTime now)
        {
            if (sec >= 0 && (now - seen).TotalSeconds > KeepSec) sec = -1;
            if (v < 0) { cand = -1; return; }
            if (sec >= 0 && Follows(v, sec, seen, now)) Accept(v, now);
            else if (cand >= 0 && Follows(v, cand, candAt, now)) Accept(v, now); // 처음·다시 외움: 두 번 이어져야 인정
            else { cand = v; candAt = now; }
        }

        static bool Follows(int v, int prev, DateTime at, DateTime now) { return v <= prev && v >= prev - (now - at).TotalSeconds - 1.6; }

        void Accept(int v, DateTime now)
        {
            int prev = sec; sec = v; seen = now; cand = -1;
            if (v > BarSec) endAt = DateTime.MinValue;
            else if (prev > BarSec) { endAt = now; SayEnd = true; }
            if (v > AlertSec) armed = true;
            else if (v > 0 && armed) { armed = false; Say = "마기지체 " + v + "초"; }
        }

        // 지금 남은 초 (안 보이면 -1)
        public int Now(DateTime now)
        {
            if (sec < 0) return -1;
            double gap = (now - seen).TotalSeconds;
            return gap > KeepSec ? -1 : Math.Max(0, sec - (int)gap);
        }
        // 마기 지속시간 막대에 남은 초 (0 = 막대 없음)
        public int Bar(DateTime now) { int s = Now(now); return s > BarSec ? Math.Min(BarSec, s - BarSec) : 0; }
        public bool EndMsg(DateTime now) { double t = (now - endAt).TotalSeconds; return t >= 0 && t < EndMsgSec; }
        // 큰 숫자 (0 = 없음)
        public int Big(DateTime now) { int s = Now(now); return s > 0 && s <= AlertSec ? s : 0; }
    }

    // 90초 막대 창 / 큰 숫자 창. 창 크기는 늘 같고(하이라이트돼도 자리가 안 흔들리게) 고정을 풀면 끌어서 옮김
    class MagiForm : OverlayForm
    {
        public bool IsBar;
        public int Value = -1;      // 막대: 남은 초(0 = "마기 지속 끝!"), 큰 숫자: 남은 초
        public bool Sample;         // 고정 해제 중 자리 잡기용 견본
        public bool Moved, Placing; // 사용자가 끌어서 옮겼는지
        public Point Manual;        // 끌어서 정한 자리 (따라다니는 동안에도 기억)

        public MagiForm(bool bar)
        {
            IsBar = bar;
            Text = MainForm.AppTitle + (bar ? " 마기 지속" : " 마기지체");
            ShowClock = false;
            MinimumSize = new Size(20, 20);
            locked = true;
        }

        float Em { get { return Math.Max(16f, Math.Min(44f, MainFont.SizeInPoints * Theme.Dpi / 72f)); } }
        public Size FullSize { get { float e = Em; return IsBar ? new Size((int)(e * 11.4f), (int)(e * 2.4f)) : new Size((int)(e * 5f), (int)(e * 5f)); } }
        // 창 안에서 막대 가운데 / 숫자 왼쪽 가운데
        public PointF Hold { get { float e = Em; return IsBar ? new PointF(e * 4.3f, e * 1.2f) : new PointF(e * 0.4f, e * 1.9f); } }

        protected override void RenderCore()
        {
            Size full = FullSize; float em = Em;
            if (Size != full) Size = full;
            using (var bmp = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    if (!locked)
                    {
                        var r = new RectangleF(1, 1, full.Width - 2.5f, full.Height - 2.5f);
                        using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) Theme.FillRound(g, r, em * 0.4f, b);
                        using (var p = new Pen(Color.FromArgb(170, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash }) Theme.StrokeRound(g, r, em * 0.4f, p);
                    }
                    int v = Sample ? (IsBar ? 50 : 9) : Value;
                    if (IsBar) DrawBar(g, sf, em, v); else if (v > 0) DrawNumber(g, sf, em, v);
                }
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }

        // (x, y) = 글자 왼쪽(또는 가운데)·세로 가운데
        void Txt(Graphics g, StringFormat sf, string s, float px, float x, float y, bool center, Color c)
        {
            using (var f = new Font(MainFont.FontFamily, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var p = TextPath(s, f, px, new RectangleF(0, 0, 2000, px * 3), sf))
            {
                RectangleF b = p.GetBounds();
                using (var m = new Matrix()) { m.Translate((center ? x - b.Width / 2 : x) - b.X, y - b.Height / 2 - b.Y); p.Transform(m); }
                DrawFancyText(g, p, px, Theme.Mix(c, Color.White, 0.35f), c, Color.Empty, p.GetBounds());
            }
        }

        void DrawBar(Graphics g, StringFormat sf, float em, int v)
        {
            PointF a = Hold;
            if (v <= 0) { Txt(g, sf, "마기 지속 끝!", em * 1.15f, a.X, a.Y, true, Theme.Gold); return; }
            bool hot = v <= MagiTimer.HotSec;
            float w = em * (hot ? 7f : 5.5f), h = em * (hot ? 0.92f : 0.6f);
            var bar = new RectangleF(a.X - w / 2, a.Y - h / 2, w, h);
            if (hot)
                for (int i = 5; i >= 1; i--) // 금빛 번짐
                {
                    RectangleF r = RectangleF.Inflate(bar, em * 0.11f * i + em * 0.1f, em * 0.11f * i + em * 0.1f);
                    using (var b = new SolidBrush(Color.FromArgb(38, 255, 190, 40))) Theme.FillRound(g, r, r.Height / 2, b);
                }
            RectangleF back = RectangleF.Inflate(bar, em * 0.14f, em * 0.14f);
            using (var b = new SolidBrush(Color.FromArgb(225, 0, 0, 0))) Theme.FillRound(g, back, back.Height / 2, b);
            using (var p = new Pen(hot ? Color.FromArgb(255, 255, 235, 150) : Color.FromArgb(120, 255, 255, 255), hot ? Math.Max(2f, em * 0.1f) : 1f)) Theme.StrokeRound(g, back, back.Height / 2, p);
            var fill = new RectangleF(bar.X, bar.Y, Math.Max(h, w * v / MagiTimer.BarSec), h);
            Color c = hot ? Color.FromArgb(255, 196, 40) : Color.FromArgb(80, 205, 130);
            using (var b = Theme.Grad(fill, Theme.Mix(c, Color.White, 0.35f), c, 90f)) Theme.FillRound(g, fill, h / 2, b);
            Txt(g, sf, v.ToString(), em * (hot ? 1.75f : 0.95f), back.Right + em * 0.45f, a.Y, false, hot ? Color.FromArgb(255, 214, 70) : Color.White);
        }

        void DrawNumber(Graphics g, StringFormat sf, float em, int v)
        {
            PointF a = Hold;
            Txt(g, sf, v.ToString(), em * 3.5f, a.X, a.Y, false, v <= MagiTimer.RedSec ? Color.FromArgb(255, 72, 60) : Color.FromArgb(255, 210, 60));
            Txt(g, sf, "마기지체", em * 0.9f, a.X, em * 4.2f, false, Color.White);
        }
    }

    partial class MainForm
    {
        // ── 마기지체 알림 (전부 처음엔 꺼짐) ──
        static readonly Rectangle MCard = new Rectangle(CX, 266, 432, 300);
        readonly ToggleSwitch tMagiVoice = new ToggleSwitch(), tMagiNum = new ToggleSwitch(), tMagiBar = new ToggleSwitch(), tMagiFollow = new ToggleSwitch();
        readonly FxButton magiSecBtn = new FxButton();
        readonly MagiTimer magi = new MagiTimer();
        readonly MagiForm magiBar = new MagiForm(true), magiNum = new MagiForm(false);
        static readonly int[] MagiSecs = { 5, 10, 15, 20 };
        volatile bool magiOn;
        // 내 캐릭 따라다니기: 스킬 범위 칸과 같은 자리 계산(좌표 + 맵 크기)을 씀
        volatile bool magiFollowOn;
        readonly System.Windows.Forms.Timer magiMove = new System.Windows.Forms.Timer { Interval = 30 };
        DateTime magiPosAt = DateTime.MinValue; // 캐릭 자리를 마지막으로 안 때
        string magiSay; DateTime magiSayAt; string magiState = "";

        void BuildMagiUi()
        {
            tMagiVoice.Text = "음성으로 알리기";
            tMagiNum.Text = "내 캐릭 옆에 큰 숫자";
            tMagiBar.Text = "마기 지속시간 90초 막대";
            tMagiFollow.Text = "내 캐릭 따라다니기 (숫자 · 막대)";
            magiMove.Tick += delegate { MoveMagi(true); };
            ToggleSwitch[] ts = { tMagiVoice, tMagiNum, tMagiBar, tMagiFollow };
            for (int i = 0; i < ts.Length; i++)
            {
                ts[i].CheckedChanged += delegate { UpdateMagi(); SaveSettings(); };
                Put(ts[i], PVoice, MCard.X + 16, MCard.Y + 48 + i * 32, 270, 24);
            }
            magiSecBtn.Click += delegate
            {
                int i = Array.IndexOf(MagiSecs, magi.AlertSec);
                magi.AlertSec = MagiSecs[(i + 1) % MagiSecs.Length];
                magiSecBtn.Text = magi.AlertSec + "초 전부터"; magiSecBtn.Invalidate();
                SaveSettings();
            };
            Put(magiSecBtn, PVoice, MCard.Right - 126, MCard.Y + 46, 110, 32);
            foreach (MagiForm f in new[] { magiBar, magiNum })
            {
                MagiForm m = f;
                m.LocationChanged += delegate { if (!m.Placing && !m.Locked && m.Visible) { m.Moved = true; m.Manual = m.Location; DelaySave(); } };
            }
        }

        void PaintMagiCard(Graphics g)
        {
            PaintCard(g, MCard, "마기지체 알림", null);
            Theme.DrawText(g, "음성과 큰 숫자: 마기지체(쿨타임)가 끝나기 전에 알려요\n막대: 마기를 쓴 순간부터 90초, 30초 남으면 금색으로 커져요\n따라다니기를 끄고 [출력창 고정]을 풀면 끌어서 옮길 수 있어요",
                Theme.F(8.5f, FontStyle.Regular), Theme.Dim, Sc(MCard.X + 18, MCard.Y + 180, MCard.Width - 36, 62), StringAlignment.Near, StringAlignment.Near);
            Theme.DrawText(g, magiOn ? magiState : "꺼짐", Theme.F(9f, FontStyle.Bold), magiOn && magi.Now(DateTime.Now) >= 0 ? Theme.Good : Theme.Dim,
                Sc(MCard.X + 18, MCard.Y + 256, MCard.Width - 36, 22), StringAlignment.Near, StringAlignment.Center);
        }

        void LoadMagi()
        {
            tMagiVoice.Checked = cfg.Get("MagiVoice", "0") == "1";
            tMagiNum.Checked = cfg.Get("MagiNum", "0") == "1";
            tMagiBar.Checked = cfg.Get("MagiBar", "0") == "1";
            tMagiFollow.Checked = cfg.Get("MagiFollow", "1") == "1";
            int s = cfg.GetInt("MagiSec", 10);
            magi.AlertSec = Array.IndexOf(MagiSecs, s) >= 0 ? s : 10;
            magiSecBtn.Text = magi.AlertSec + "초 전부터";
            if (cfg.Get("MagiBarX", "") != "") { magiBar.Location = new Point(cfg.GetInt("MagiBarX", 0), cfg.GetInt("MagiBarY", 0)); magiBar.Moved = true; EnsureOnScreen(magiBar); magiBar.Manual = magiBar.Location; }
            if (cfg.Get("MagiNumX", "") != "") { magiNum.Location = new Point(cfg.GetInt("MagiNumX", 0), cfg.GetInt("MagiNumY", 0)); magiNum.Moved = true; EnsureOnScreen(magiNum); magiNum.Manual = magiNum.Location; }
        }

        void SaveMagi()
        {
            cfg.Set("MagiVoice", tMagiVoice.Checked ? "1" : "0");
            cfg.Set("MagiNum", tMagiNum.Checked ? "1" : "0");
            cfg.Set("MagiBar", tMagiBar.Checked ? "1" : "0");
            cfg.Set("MagiFollow", tMagiFollow.Checked ? "1" : "0");
            cfg.Set("MagiSec", magi.AlertSec);
            if (magiBar.Moved) { cfg.Set("MagiBarX", magiBar.Manual.X); cfg.Set("MagiBarY", magiBar.Manual.Y); }
            if (magiNum.Moved) { cfg.Set("MagiNumX", magiNum.Manual.X); cfg.Set("MagiNumY", magiNum.Manual.Y); }
        }

        void SyncMagi()
        {
            foreach (MagiForm f in new[] { magiBar, magiNum })
            {
                f.MainFont = overlay.MainFont;
                f.CaptureVisible = overlay.CaptureVisible;
                f.Render();
            }
            UpdateMagi();
        }

        void UpdateMagi()
        {
            bool on = tMagiVoice.Checked || tMagiNum.Checked || tMagiBar.Checked;
            if (on != magiOn) { magi.Reset(); magiSay = null; magiOn = on; if (page == PVoice) Invalidate(false); }
            magiFollowOn = tMagiFollow.Checked && (tMagiNum.Checked || tMagiBar.Checked);
            if (!IsHandleCreated || !Visible) return;
            // 따라다니는 동안은 끌 수 없음 (끌어도 바로 캐릭 옆으로 돌아가므로)
            bool lk = overlay.Locked || MagiFollowing();
            foreach (MagiForm f in new[] { magiBar, magiNum }) if (f.Locked != lk) f.Locked = lk;
            DateTime now = DateTime.Now;
            int bar = magi.Bar(now); bool end = bar == 0 && magi.EndMsg(now);
            ShowMagi(magiBar, tMagiBar.Checked, bar > 0 || end, bar);
            int big = magi.Big(now);
            ShowMagi(magiNum, tMagiNum.Checked, big > 0, big);
            bool any = magiBar.Visible || magiNum.Visible;
            if (magiMove.Enabled != any) magiMove.Enabled = any;
        }

        void ShowMagi(MagiForm f, bool enabled, bool live, int value)
        {
            bool sample = !live && !overlay.Locked; // 고정을 풀었을 때는 자리 잡으라고 견본을 띄움
            bool want = enabled && (live || sample);
            if (!want) { if (f.Visible) f.Hide(); return; }
            bool changed = f.Value != value || f.Sample != sample;
            f.Value = value; f.Sample = sample;
            if (!f.Visible) { PlaceMagi(f, false); f.Show(); PlaceMagi(f, false); f.Render(); }
            else if (changed) f.Render();
        }

        // 지금 캐릭을 따라가는 중인지. 굴을 옮기는 순간처럼 잠깐(1.5초) 모를 때는 있던 자리에 그대로 둠
        bool MagiFollowing()
        {
            if (!magiFollowOn) return false;
            if (skillPosOk) magiPosAt = DateTime.Now;
            return (DateTime.Now - magiPosAt).TotalSeconds < 1.5;
        }

        void MoveMagi(bool smooth) { foreach (MagiForm f in new[] { magiBar, magiNum }) if (f.Visible) PlaceMagi(f, smooth); }

        // 자리: 따라다니기 = 계산한 내 캐릭 자리 / 아니면(끔, 맵 크기나 좌표를 모름) 끌어 둔 자리 → 없으면 화면에서 캐릭이 보통 서는 가운데
        //   막대는 발밑, 큰 숫자는 오른쪽 위
        void PlaceMagi(MagiForm f, bool smooth)
        {
            Point to; double st;
            bool follow = MagiFollowing();
            if (!follow && !f.Locked && f.Moved && f.Location == f.Manual) return;
            if (!follow && f.Moved) { to = f.Manual; st = CamModel.Step1920; }
            else
            {
                double x, y;
                if (follow) { x = skillGrid.CenterX; y = skillGrid.CenterY; st = skillGrid.Step; }
                else
                {
                    double k, ox, oy; CamModel.View(CamModel.GameClient(), out k, out ox, out oy);
                    x = ox + CamModel.V1920X * k; y = oy + CamModel.V1920Y * k; st = CamModel.Step1920 * k;
                }
                to = MagiSpot(x, y, st, f.IsBar, f.Hold);
            }
            Point at = f.Location;
            if (smooth) at = MagiEase(at, to, st * 4); else at = to;
            if (at == f.Location) return;
            f.Placing = true;
            try { f.Location = at; }
            finally { f.Placing = false; }
        }

        // (x, y) = 내 캐릭 발밑 칸 가운데, st = 땅 한 칸 → 창 왼쪽 위
        internal static Point MagiSpot(double x, double y, double st, bool bar, PointF hold)
        {
            if (bar) y += st * 0.95; else { x += st * 0.75; y -= st * 1.1; }
            return new Point((int)Math.Round(x - hold.X), (int)Math.Round(y - hold.Y));
        }

        // 한 번에 남은 거리의 1/3씩 (한 칸 움직임이 약 0.2초). far 보다 멀면(굴 이동 등) 바로
        internal static Point MagiEase(Point a, Point b, double far)
        {
            int dx = b.X - a.X, dy = b.Y - a.Y;
            if (Math.Abs(dx) > far || Math.Abs(dy) > far) return b;
            return new Point(a.X + Math.Sign(dx) * (int)Math.Ceiling(Math.Abs(dx) / 3.0), a.Y + Math.Sign(dy) * (int)Math.Ceiling(Math.Abs(dy) / 3.0));
        }
        void MagiLoop()
        {
            while (running)
            {
                if (magiOn)
                {
                    try
                    {
                        double cell; int v;
                        Rectangle r = MagiOcr.Area(CamModel.GameClient(), out cell);
                        using (Bitmap bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                            v = MagiOcr.Read(bmp, cell, null);
                        }
                        if (!running) break;
                        BeginInvoke(new Action(delegate { OnMagi(v); }));
                    }
                    catch { }
                }
                Thread.Sleep(magiOn ? 200 : 500);
            }
        }

        void OnMagi(int v)
        {
            if (!magiOn) return;
            DateTime now = DateTime.Now;
            magi.Feed(v, now);
            string say = magi.Say; magi.Say = null;
            if (magi.SayEnd) { magi.SayEnd = false; if (tMagiBar.Checked && say == null) say = "마기 지속 끝"; }
            if (say != null && tMagiVoice.Checked) { magiSay = say; magiSayAt = now; }
            // 굴 안내를 말하는 중이면 끝날 때까지 (길어도 3초) 기다렸다 말함
            if (magiSay != null && (!Voice.Busy || (now - magiSayAt).TotalSeconds > 3)) { Voice.Speak(magiSay); magiSay = null; }
            UpdateMagi();
            int s = magi.Now(now);
            string st = s < 0 ? "마기지체 글자가 안 보여요 (마기를 쓰면 시작)" : "지금 마기지체 " + s + "초";
            if (magiFollowOn) st += MagiFollowing() ? "  ·  캐릭 따라가는 중" : expRegion.IsEmpty ? "  ·  프로필 창 위치설정 필요" : skillCoordFails >= 20 ? "  ·  좌표를 못 읽음" : "  ·  굴 그림 없는 맵";
            if (st != magiState) { magiState = st; if (page == PVoice) Invalidate(Sc(MCard)); }
        }
    }
}
