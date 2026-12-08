using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 스킬 하나의 범위 (오른쪽을 볼 때 기준: X = 앞으로 몇 칸, Y = 옆으로 몇 칸)
    class SkillDef
    {
        public string Name;
        public Color Color;
        public int[][] Cells;
        public int[][] Main = new int[0][]; // 그중 메인 줄 (굵은 테두리로 강조)
    }

    static class SkillRange
    {
        public static readonly SkillDef[] All =
        {
            new SkillDef { Name = "극백각", Color = Color.FromArgb(255, 120, 80),   // 전사: 앞 1칸째 1칸, 2칸째 3칸, 3칸째 5칸
                Cells = new[] { new[]{1,0}, new[]{2,-1}, new[]{2,0}, new[]{2,1}, new[]{3,-2}, new[]{3,-1}, new[]{3,0}, new[]{3,1}, new[]{3,2} } },
            new SkillDef { Name = "쇄초각", Color = Color.FromArgb(255, 220, 60),   // 전사: 앞 4칸째
                Cells = new[] { new[]{4,0} } },
            new SkillDef { Name = "파천각", Color = Color.FromArgb(90, 200, 255),   // 도적: 앞 1~4칸, 세로 3줄
                Cells = Rect(1, 4, -1, 1), Main = Rect(1, 4, 0, 0) }, // 메인 = 내 줄 앞 1~4칸
        };

        static int[][] Rect(int x0, int x1, int y0, int y1)
        {
            var l = new List<int[]>();
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) l.Add(new[] { x, y });
            return l.ToArray();
        }

        // 네 방향(오른쪽·왼쪽·아래·위)으로 돌린 칸을 겹치지 않게 모음. 내 칸(0,0)은 빼고
        public static List<Point> Offsets(SkillDef s)
        {
            var seen = new HashSet<Point>();
            var res = new List<Point>();
            foreach (int[] c in s.Cells)
            {
                int f = c[0], side = c[1];
                foreach (Point p in new[] { new Point(f, side), new Point(-f, side), new Point(side, f), new Point(side, -f) })
                    if ((p.X != 0 || p.Y != 0) && seen.Add(p)) res.Add(p);
            }
            return res;
        }

        // 메인 줄 칸 (네 방향으로 돌린 것)
        public static HashSet<Point> MainOffsets(SkillDef s)
        {
            var res = new HashSet<Point>();
            foreach (int[] c in s.Main)
            {
                int f = c[0], side = c[1];
                foreach (Point p in new[] { new Point(f, side), new Point(-f, side), new Point(side, f), new Point(side, -f) })
                    if (p.X != 0 || p.Y != 0) res.Add(p);
            }
            return res;
        }

        // 내 칸에서 가장 먼 칸까지 몇 칸인지 (창 크기 계산용)
        public static int Radius()
        {
            int r = 1;
            foreach (SkillDef s in All)
                foreach (Point p in Offsets(s)) r = Math.Max(r, Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
            return r;
        }

        public static SkillDef Find(string name)
        {
            foreach (SkillDef s in All) if (s.Name == name) return s;
            return null;
        }

        // 켠 스킬 이름 ↔ ini 문자열 ("극백각,파천각"). 모르는 이름은 버림
        public static HashSet<string> Parse(string text)
        {
            var on = new HashSet<string>();
            foreach (string part in (text ?? "").Split(','))
            {
                string n = part.Trim();
                if (Find(n) != null) on.Add(n);
            }
            return on;
        }

        public static string Join(HashSet<string> on)
        {
            var l = new List<string>();
            foreach (SkillDef s in All) if (on.Contains(s.Name)) l.Add(s.Name);
            return string.Join(",", l.ToArray());
        }

        // 내 칸 중심(cx, cy)·칸 간격 step(땅 한 칸)·칸 그림 크기 size 로 범위 창이 차지할 화면 영역
        public static Rectangle WindowFor(double cx, double cy, double step, double size, int radius)
        {
            double half = radius * step + size / 2;
            int left = (int)Math.Floor(cx - half) - 1, top = (int)Math.Floor(cy - half) - 1;
            int right = (int)Math.Ceiling(cx + half) + 1, bottom = (int)Math.Ceiling(cy + half) + 1;
            return new Rectangle(left, top, right - left, bottom - top);
        }

        // 칸 (dx, dy) 의 화면 영역 (창 왼쪽 위 기준이면 origin 에 창 위치를 넣음)
        //   칸 가운데는 step 간격, 칸 그림은 그 가운데에 size 크기
        public static RectangleF Cell(double cx, double cy, double step, double size, int dx, int dy, Point origin)
        {
            return new RectangleF((float)(cx - origin.X + dx * step - size / 2), (float)(cy - origin.Y + dy * step - size / 2), (float)size, (float)size);
        }
    }

    // 내 캐릭 주변에 켠 스킬 범위를 칸으로 칠함 (항상 클릭 통과)
    // 좌표 → 화면 속 내 캐릭 칸 가운데
    //   게임 화면은 내 캐릭을 가운데(V)에 두고 따라가다가, 맵 끝에 가까워지면 화면이 멈추고 캐릭이 가장자리로 감
    //   화면에 보이는 반 폭 = h칸 → 화면 가운데가 갈 수 있는 칸 = [h−0.5, 맵칸수−h−0.5]
    //   맵이 화면보다 작으면 맵 가운데 고정. 맵 크기를 모르면(0) 항상 가운데
    static class CamModel
    {
        // 1920×1200 전체창 기준 (스샷으로 잰 값: 흉노족1 28·29→787.5·839.5, 흉노족5-3 13·34→735·1106.5, y 11→445.5·36→707.5)
        public const double V1920X = 735, V1920Y = 471.6, HalfX = 12.5, HalfY = 8.5;
        // ↑ 가로 반 폭 12.5: 맵 좌우 끝에서 화면이 멈추는 자리. 12.6이면 끝에서 0.1칸 어긋남 (흉노족4-2·5-2 스샷, 사용자가 12.5로 '딱 맞음' 확인)
        // ↑ 세로 471.6 = 캐릭 발끝이 칸 세로 가운데 (사용자 확인, 흉노족 스샷). 맵 보이는 칸 세로 가운데(480.4)보다 8.8 위. 예전 445.5는 캐릭 몸 가운데라 칸이 위로 떴음
        public const double Step1920 = 53.1; // 땅 한 칸 (1920×1200 기준). 2560 최대화 창 도삭산 바닥 체크무늬 60.6px ÷ 1.1408 (예전엔 좌표 이동으로 52.3 잼)
        // 화면보다 작은 맵은 이 자리를 가운데로 놓임 (집안성우성황 10×10: 캐릭 6,6 → 841·551, 흉노족4 20칸 폭: 8 → 682)
        public const double Small1920X = 763, Small1920Y = 499.1; // 세로도 위와 같이 +26.1

        // 게임 그림판: 1200 높이 기준 가로 1845.7 (1920×1200 전체창에선 양옆 37px 검정).
        //   창 크기가 달라지면 게임이 이 그림판을 창에 맞게 늘려 그림 (2560×1440 최대화 창: 안쪽 2560×1369 → 2105.6×1369, ×1.1408)
        public const double GameW = 1845.7, GameH = 1200, Bar1920 = (1920 - GameW) / 2;

        // 1920×1200 기준 좌표 → 지금 화면 좌표 변환값 (client = 게임 창 안쪽 화면 영역)
        public static void View(Rectangle client, out double k, out double ox, out double oy)
        {
            k = Math.Min(client.Width / GameW, client.Height / GameH);
            ox = client.X + (client.Width - GameW * k) / 2 - Bar1920 * k; // 1920 기준 x 에 k 곱하고 더함
            oy = client.Y + (client.Height - GameH * k) / 2;
        }

        // 게임 창(msw "MapleStory Worlds-옛날바람") 안쪽 화면 영역. 못 찾거나 최소화면 주 모니터 전체
        static IntPtr gameWnd = IntPtr.Zero;
        static DateTime gameLook = DateTime.MinValue;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PT { public int X, Y; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref PT p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        public static Rectangle GameClient()
        {
            if ((gameWnd == IntPtr.Zero || !IsWindow(gameWnd)) && (DateTime.Now - gameLook).TotalSeconds > 3)
            {
                gameLook = DateTime.Now; gameWnd = IntPtr.Zero;
                try
                {
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName("msw"))
                        if (p.MainWindowHandle != IntPtr.Zero && (p.MainWindowTitle ?? "").Contains("옛날바람")) { gameWnd = p.MainWindowHandle; break; }
                }
                catch { }
            }
            if (gameWnd != IntPtr.Zero && IsWindow(gameWnd) && !IsIconic(gameWnd))
            {
                RECT r; PT o = new PT();
                if (GetClientRect(gameWnd, out r) && ClientToScreen(gameWnd, ref o) && r.R > 200 && r.B > 200)
                    return new Rectangle(o.X, o.Y, r.R, r.B);
            }
            return Screen.PrimaryScreen.Bounds;
        }

        // 한 방향(가로 또는 세로) 화면 위치. n = 맵 칸 수(모르면 0), half = 화면 반 폭(칸), v = 캐릭이 가운데일 때 자리, small = 작은 맵의 가운데 자리
        public static double Pos(int i, int n, double half, double step, double v, double small)
        {
            if (n <= 0) return v;
            double lo = half - 0.5, hi = n - half - 0.5;
            if (lo > hi) return small + (i - (n - 1) / 2.0) * step; // 맵이 화면보다 작음 → 맵이 가운데 고정
            return v + (i - Math.Max(lo, Math.Min(hi, i))) * step;
        }
    }
    class SkillGridForm : OverlayForm
    {
        public double CenterX, CenterY;
        public double Step = CamModel.Step1920; // 칸 간격 = 땅 한 칸 (좌표 1칸 이동 거리)
        public double Pct = 100;                // 칸 그림 크기 (땅 한 칸의 %)
        public double Tile { get { return Step * Pct / 100.0; } } // 칸 그림 크기 px
        public HashSet<string> On = new HashSet<string>();
        public HashSet<string> Line = new HashSet<string>(), Fill = new HashSet<string>(); // 스킬마다 선 표시·색 채우기
        public bool ShowMine; // 위치 맞출 때 내 칸 흰 테두리

        public SkillGridForm()
        {
            Text = MainForm.AppTitle + " 스킬 범위";
            ShowClock = false;
            Mode = ModeShow;
            MinimumSize = new Size(10, 10);
            locked = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Locked = true; // 클릭 통과 (창이 처음 만들어질 때 한 번 더 걸어야 함)
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) Locked = true; // 창을 띄울 때 스타일이 다시 덮여서 클릭 통과가 풀림
        }

        public void Place()
        {
            Rectangle r = SkillRange.WindowFor(CenterX, CenterY, Step, Tile, SkillRange.Radius());
            if (Bounds != r) Bounds = r;
            Render();
        }

        protected override void RenderCore()
        {
            if (!locked) Locked = true;
            Rectangle r = SkillRange.WindowFor(CenterX, CenterY, Step, Tile, SkillRange.Radius());
            using (var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.Clear(Color.Transparent);
                    float gap = (float)Math.Max(1.0, Tile * 2 / 55.0); // 칸 사이 틈 (55px일 때 양쪽 2px)
                    foreach (SkillDef s in SkillRange.All)
                    {
                        if (!On.Contains(s.Name)) continue;
                        bool fill = Fill.Contains(s.Name), line = Line.Contains(s.Name);
                        float lw = (float)Math.Max(1.5, Tile * 2.5 / 55.0); // 선 굵기 (55px일 때 2.5px)
                        float lwMain = lw * 2.4f; // 메인 줄 칸은 테두리 굵게 (칸 안쪽으로)
                        HashSet<Point> main = SkillRange.MainOffsets(s);
                        using (var b = new SolidBrush(Color.FromArgb(70, s.Color)))
                        using (var bMain = new SolidBrush(Color.FromArgb(115, s.Color)))
                        using (var pen = new Pen(Color.FromArgb(230, s.Color), lw))
                        using (var penMain = new Pen(Color.FromArgb(245, s.Color), lwMain))
                            foreach (Point p in SkillRange.Offsets(s))
                            {
                                RectangleF c = SkillRange.Cell(CenterX, CenterY, Step, Tile, p.X, p.Y, r.Location);
                                bool m = main.Contains(p);
                                float w = m ? lwMain : lw;
                                // 색만 켰을 때 메인 줄은 조금 더 진하게
                                if (fill) g.FillRectangle(m && !line ? bMain : b, c.X + gap, c.Y + gap, c.Width - gap * 2, c.Height - gap * 2);
                                if (line) g.DrawRectangle(m ? penMain : pen, c.X + gap + w / 2, c.Y + gap + w / 2, c.Width - gap * 2 - w, c.Height - gap * 2 - w);
                            }
                    }
                    if (ShowMine)
                    {
                        RectangleF c = SkillRange.Cell(CenterX, CenterY, Step, Tile, 0, 0, r.Location);
                        using (var p = new Pen(Color.White, 2.5f)) g.DrawRectangle(p, c.X, c.Y, c.Width, c.Height);
                    }
                }
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }
    }

    // 스킬마다 켜고 끄는 작은 창 (게임 위, 고정 상태에서도 클릭 받음)
    //   고정 해제 때: 제목 줄 끌어서 이동 + 범위 위치(1px)·칸 크기(5%) 맞추기 + 내 캐릭 짚기(클릭으로 위치 맞춤)
    class SkillPanelForm : OverlayForm
    {
        public HashSet<string> On = new HashSet<string>();
        public HashSet<string> Line = new HashSet<string>(), Fill = new HashSet<string>();
        public double Pct = 100;            // 칸 그림 크기 (땅 한 칸의 %)
        public string Status;               // 제목 옆 작은 안내 (null = 없음)
        public event Action Toggled;
        public event Action<int, int, double> Adjust; // 오른쪽, 아래, 칸 크기 % 변화
        public event Action PickChar;                 // 화면에서 내 캐릭 짚기
        bool moveLocked = true;

        const int KSkill = 0, KMove = 1, KSize = 2, KShape = 3, KLine = 4, KFill = 5;
        class Btn { public RectangleF R; public int Kind; public string Skill; public int Dx, Dy; public double Dt; public string Mark; }
        readonly List<Btn> btns = new List<Btn>();
        float headH;

        public SkillPanelForm()
        {
            Text = MainForm.AppTitle + " 스킬 범위 선택";
            Mode = ModeShow;
            ShowClock = false;
            MinimumSize = new Size(20, 20);
        }

        public bool MoveLocked
        {
            get { return moveLocked; }
            set { moveLocked = value; Render(); }
        }

        Btn Hit(Point p)
        {
            foreach (Btn b in btns) if (b.R.Contains(p)) return b;
            return null;
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, HTCLIENT = 1, HTCAPTION = 2, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3, WM_NCLBUTTONDBLCLK = 0xA3;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; } // 클릭해도 게임 창 포커스 유지
            if (m.Msg == WM_NCHITTEST)
            {
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                m.Result = (IntPtr)(!moveLocked && p.Y < headH && Hit(p) == null ? HTCAPTION : HTCLIENT);
                return;
            }
            if (m.Msg == WM_NCLBUTTONDBLCLK) return;
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Btn b = Hit(e.Location);
            if (b == null) return;
            if (b.Kind == KSkill || b.Kind == KLine || b.Kind == KFill)
            {
                HashSet<string> set = b.Kind == KSkill ? On : b.Kind == KLine ? Line : Fill;
                if (!set.Remove(b.Skill)) set.Add(b.Skill);
                Render();
                if (Toggled != null) Toggled();
            }
            else if (b.Kind == KShape) { if (PickChar != null) PickChar(); }
            else if (Adjust != null) Adjust(b.Dx, b.Dy, b.Dt);
        }

        protected override void RenderCore()
        {
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f * 0.62f;
            float pad = em * 0.7f, rowH = em * 1.55f, smallPx = Math.Max(10f, em * 0.82f);
            Color ca = Theme.Gold, cb = Theme.Orange;
            float togW = em * 2.1f, togGap = em * 0.25f; // 줄 오른쪽 [선] [색] 체크칸
            int W = (int)Math.Ceiling(Math.Max(em * 8.2f + togW * 2 + togGap * 2, em * (!moveLocked ? 11.5f : Status != null ? 10.5f : 0f)));
            btns.Clear();

            float y = pad * 0.8f;
            float titleY = y;
            y += rowH * 0.9f;
            headH = y;
            float statusY = 0;
            if (Status != null) { statusY = y; y += rowH * 0.8f; }
            foreach (SkillDef s in SkillRange.All)
            {
                float fx = W - pad * 0.5f - togW, lx = fx - togGap - togW;
                btns.Add(new Btn { R = new RectangleF(pad * 0.5f, y, lx - togGap - pad * 0.5f, rowH), Kind = KSkill, Skill = s.Name });
                btns.Add(new Btn { R = new RectangleF(lx, y, togW, rowH), Kind = KLine, Skill = s.Name, Mark = "선" });
                btns.Add(new Btn { R = new RectangleF(fx, y, togW, rowH), Kind = KFill, Skill = s.Name, Mark = "색" });
                y += rowH;
            }
            float bs = rowH * 0.82f, bgap = em * 0.2f;
            float[] adjRows = new float[3];
            if (!moveLocked)
            {
                y += em * 0.4f;
                for (int i = 0; i < 3; i++) { adjRows[i] = y; y += rowH; }
                float bx = W - pad - bs * 4 - bgap * 3;
                string[] arrows = { "◀", "▶", "▲", "▼" };
                int[][] d = { new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { 0, 1 } };
                    for (int i = 0; i < 4; i++)
                {
                    float x = bx + i * (bs + bgap);
                    btns.Add(new Btn { R = new RectangleF(x, adjRows[0] + (rowH - bs) / 2, bs, bs), Kind = KMove, Dx = d[i][0], Dy = d[i][1], Mark = arrows[i] });
                }
                btns.Add(new Btn { R = new RectangleF(bx, adjRows[2] + (rowH - bs) / 2, bs * 4 + bgap * 3, bs), Kind = KShape, Mark = "클릭" });
                btns.Add(new Btn { R = new RectangleF(bx, adjRows[1] + (rowH - bs) / 2, bs, bs), Kind = KSize, Dt = -5, Mark = "-" });
                btns.Add(new Btn { R = new RectangleF(bx + 3 * (bs + bgap), adjRows[1] + (rowH - bs) / 2, bs, bs), Kind = KSize, Dt = 5, Mark = "+" });
            }
            y += pad * 0.6f;
            int H = (int)Math.Ceiling(y);

            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap })
            using (var fItem = new Font(MainFont.FontFamily, em, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fSmall = new Font(MainFont.FontFamily, smallPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    RectangleF panel = new RectangleF(1, 1, W - 2.5f, H - 2.5f);
                    float rad = em * 0.6f;
                    int a = Math.Max(3, (int)(BgAlpha * 2.55f)); // 0이어도 클릭은 받게 아주 조금은 칠함
                    if (!moveLocked) a = Math.Max(a, 40);
                    using (var b = Theme.Grad(panel, Color.FromArgb(a, Theme.Mix(BgColor, Color.White, 0.07f)), Color.FromArgb(a, BgColor), 90f))
                        Theme.FillRound(g, panel, rad, b);
                    if (a > 10)
                        using (var b = Theme.Grad(panel, Theme.A(ca, Math.Min(220, a + 60)), Theme.A(cb, Math.Min(220, a + 60)), 0f))
                        using (var p = new Pen(b, Math.Max(1.2f, em * 0.08f))) Theme.StrokeRound(g, panel, rad, p);

                    Color lc = Theme.Mix(ca, Color.White, 0.35f);
                    Label(g, "스킬 범위", fSmall, smallPx, new RectangleF(pad, titleY + (rowH * 0.9f - smallPx * 1.15f) / 2, W, rowH), lc, sf);
                    if (Status != null)
                        Label(g, Status, fSmall, smallPx * 0.9f, new RectangleF(pad, statusY + (rowH * 0.8f - smallPx * 1.05f) / 2, W - pad * 2, rowH), Color.FromArgb(255, 150, 120), sf);

                    Color txt = Theme.Mix(TextColor, Color.White, 0.25f), dim = Color.FromArgb(150, 155, 170);
                    foreach (Btn btn in btns)
                    {
                        if (btn.Kind == KLine || btn.Kind == KFill)
                        {
                            SkillDef ts = SkillRange.Find(btn.Skill);
                            bool skillOn = On.Contains(ts.Name), chk = (btn.Kind == KLine ? Line : Fill).Contains(ts.Name);
                            float ss2 = em * 0.75f, bx2 = btn.R.X, by2 = btn.R.Y + (rowH - ss2) / 2;
                            int al = skillOn ? 230 : 120;
                            using (var p = new Pen(Color.FromArgb(al, 200, 205, 215), Math.Max(1.2f, ss2 * 0.12f))) g.DrawRectangle(p, bx2, by2, ss2, ss2);
                            if (chk)
                                using (var p = new Pen(Color.FromArgb(al, ts.Color), Math.Max(1.8f, ss2 * 0.18f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                                    g.DrawLines(p, new[] { new PointF(bx2 + ss2 * 0.2f, by2 + ss2 * 0.52f), new PointF(bx2 + ss2 * 0.42f, by2 + ss2 * 0.75f), new PointF(bx2 + ss2 * 0.82f, by2 + ss2 * 0.25f) });
                            float lx2 = bx2 + ss2 + em * 0.2f;
                            Label(g, btn.Mark, fSmall, smallPx, new RectangleF(lx2, btn.R.Y + (rowH - smallPx * 1.15f) / 2, btn.R.Right - lx2 + em, rowH), skillOn && chk ? txt : dim, sf);
                            continue;
                        }
                        if (btn.Kind != KSkill) continue;
                        SkillDef s = SkillRange.Find(btn.Skill);
                        bool on = On.Contains(s.Name);
                        float bx = btn.R.X + pad * 0.5f, ss = em * 0.95f, by = btn.R.Y + (rowH - ss) / 2;
                        RectangleF box = new RectangleF(bx, by, ss, ss);
                        using (var p = new Pen(Color.FromArgb(on ? 240 : 150, s.Color), Math.Max(1.5f, ss * 0.12f))) g.DrawRectangle(p, box.X, box.Y, box.Width, box.Height);
                        if (on) using (var b = new SolidBrush(s.Color)) g.FillRectangle(b, RectangleF.Inflate(box, -ss * 0.22f, -ss * 0.22f));
                        float tx = bx + ss + em * 0.45f;
                        Label(g, s.Name, fItem, em, new RectangleF(tx, btn.R.Y + (rowH - em * 1.15f) / 2, W - pad - tx, rowH), on ? txt : dim, sf);
                    }

                    if (!moveLocked)
                    {
                        using (var p = new Pen(Theme.A(ca, 110), 1f)) g.DrawLine(p, pad, adjRows[0] - em * 0.2f, W - pad, adjRows[0] - em * 0.2f);
                        string[] names = { "위치", "칸 크기", "캐릭 짚기" };
                        for (int i = 0; i < 3; i++)
                            Label(g, names[i], fSmall, smallPx, new RectangleF(pad, adjRows[i] + (rowH - smallPx * 1.15f) / 2, W, rowH), lc, sf);
                        foreach (Btn btn in btns)
                        {
                            if (btn.Kind == KSkill || btn.Kind == KLine || btn.Kind == KFill) continue;
                            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) Theme.FillRound(g, btn.R, bs * 0.2f, b);
                            using (var p = new Pen(Theme.A(ca, 200), 1.2f)) Theme.StrokeRound(g, btn.R, bs * 0.2f, p);
                            float mw = g.MeasureString(btn.Mark, fSmall, 100, sf).Width;
                            Label(g, btn.Mark, fSmall, smallPx, new RectangleF(btn.R.X + (btn.R.Width - mw) / 2, btn.R.Y + (bs - smallPx * 1.15f) / 2, btn.R.Width, bs), txt, sf);
                        }
                        // 칸 크기 숫자 (- 와 + 사이)
                        RectangleF minus = RectangleF.Empty, plus = RectangleF.Empty;
                        foreach (Btn btn in btns) if (btn.Kind == KSize) { if (btn.Dt < 0) minus = btn.R; else plus = btn.R; }
                        string ts = Pct.ToString("0") + "%";
                        float tw = g.MeasureString(ts, fSmall, 100, sf).Width;
                        Label(g, ts, fSmall, smallPx, new RectangleF((minus.Right + plus.X - tw) / 2, adjRows[1] + (rowH - smallPx * 1.15f) / 2, tw + 4, rowH), txt, sf);

                        using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash })
                            Theme.StrokeRound(g, RectangleF.Inflate(panel, -3, -3), rad, p);
                    }
                }
                if (Height != H || Width != W) Size = new Size(W, H);
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }

        static void Label(Graphics g, string s, Font f, float px, RectangleF r, Color c, StringFormat sf)
        {
            using (GraphicsPath p = TextPath(s, f, px, new RectangleF(r.X, r.Y, Math.Max(10, r.Width), r.Height), sf))
            {
                using (var sp = new Pen(Color.FromArgb(190, 0, 0, 0), Math.Max(2f, px * 0.16f)) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                using (var b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }
    }

    // 화면 전체를 덮고 클릭 한 번을 받음 (내 캐릭 짚기). Esc·오른쪽 클릭 = 취소
    class PickPointForm : Form
    {
        public event Action<Point> Picked;
        readonly Form tip = new Form();

        public PickPointForm(string message)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            Opacity = 0.01; // 안 보이지만 클릭은 받음
            Cursor = Cursors.Cross;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                Point p = PointToScreen(e.Location);
                Close();
                if (e.Button == MouseButtons.Left && Picked != null) Picked(p);
            };

            // 안내 글 (화면 위 가운데)
            var lbl = new Label { Text = message, AutoSize = true, ForeColor = Theme.Gold, BackColor = Theme.Hex(0x14151C), Font = Theme.F(12f, FontStyle.Bold), Padding = new Padding(14, 10, 14, 10) };
            tip.FormBorderStyle = FormBorderStyle.None;
            tip.ShowInTaskbar = false;
            tip.TopMost = true;
            tip.StartPosition = FormStartPosition.Manual;
            tip.BackColor = Theme.Gold;
            tip.Padding = new Padding(2);
            tip.AutoSize = true;
            tip.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tip.Controls.Add(lbl);
            FormClosed += delegate { tip.Close(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            tip.Show(this);
            tip.Location = new Point(wa.X + (wa.Width - tip.Width) / 2, wa.Y + Theme.S(40));
            Activate();
        }
    }
}
