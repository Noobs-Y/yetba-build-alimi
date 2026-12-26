using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 반투명 둥근 오버레이 (UpdateLayeredWindow로 픽셀 단위 알파 렌더링)
    class OverlayForm : Form
    {
        public const int ModeSelect = 0, ModeRegion = 1, ModeWait = 2, ModeShow = 3;

        public BuildDef Def;
        public int Stage = -1, Mode = ModeSelect;
        public bool ShowNext = true, ShowClock = true;
        public Color TextColor = Color.FromArgb(255, 236, 140);
        public Color BgColor = Color.FromArgb(12, 13, 20);
        public int BgAlpha = 0; // 글자 뒤 어둡게 % (0 = 바탕 없음)
        public Font MainFont = new Font(Theme.FontName, 18f, FontStyle.Bold);

        protected bool locked; bool rendering;
        public string DebugSavePath;
        protected DateTime flashStart = DateTime.MinValue;
        readonly Timer tick = new Timer { Interval = 1000 };
        readonly Timer anim = new Timer { Interval = 30 };
        static readonly System.Globalization.CultureInfo Ko = new System.Globalization.CultureInfo("ko-KR");

        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
        protected const double FlashSec = 1.4;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = MainForm.AppTitle + " 출력";
            MinimumSize = new Size(Theme.S(180), 20);
            tick.Tick += delegate { if (ShowClock || Mode == ModeWait) Render(); };
            anim.Tick += delegate
            {
                Render();
                if ((DateTime.Now - flashStart).TotalSeconds > FlashSec) anim.Stop();
            };
            tick.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyCapture();
            ApplyLock();
            Render();
        }

        bool captureVisible;
        // true = Win+Shift+S·녹화·방송에 출력창이 찍힘 (대신 맵 이름 영역과 겹치면 안 됨)
        public bool CaptureVisible
        {
            get { return captureVisible; }
            set { captureVisible = value; if (IsHandleCreated) ApplyCapture(); }
        }

        void ApplyCapture()
        {
            try { Native.SetWindowDisplayAffinity(Handle, captureVisible ? 0u : 0x11u); } catch { }
        }

        public bool Locked
        {
            get { return locked; }
            set { locked = value; if (IsHandleCreated) ApplyLock(); Render(); }
        }

        void ApplyLock()
        {
            int ex = Native.GetWindowLong(Handle, -20);
            if (locked) ex |= WS_EX_TRANSPARENT; else ex &= ~WS_EX_TRANSPARENT;
            Native.SetWindowLong(Handle, -20, ex);
        }

        public void Flash()
        {
            flashStart = DateTime.Now;
            anim.Start();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, HTCAPTION = 2, HTRIGHT = 11;
            if (m.Msg == WM_NCHITTEST && !locked)
            {
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                m.Result = (IntPtr)(p.X >= Width - Theme.S(12) ? HTRIGHT : HTCAPTION);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (!rendering) Render(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Render(); }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected static GraphicsPath TextPath(string s, Font f, float emPx, RectangleF rect, StringFormat sf)
        {
            var p = new GraphicsPath();
            p.AddString(s, f.FontFamily, (int)f.Style, emPx, rect, sf);
            return p;
        }

        public void Render()
        {
            if (!IsHandleCreated || rendering) return;
            rendering = true;
            try { RenderCore(); }
            catch { }
            finally { rendering = false; }
        }

        // 큰 글씨 색: 글자 색을 안 바꿨으면(예전 기본 노랑) 새 모양의 크림색
        protected Color MainColor { get { return TextColor.R == 255 && TextColor.G == 236 && TextColor.B == 140 ? Deco.Cream : TextColor; } }

        // 창 바탕: 평소엔 없음. "글자 뒤 어둡게"를 올렸으면 그만큼, 고정을 풀었으면 잡을 수 있게 옅은 칸 + 점선
        protected void DrawBack(Graphics g, int W, int H, bool free, int minAlpha, bool grip)
        {
            var r = new RectangleF(1, 1, W - 2.5f, H - 2.5f);
            float rad = Theme.S(9);
            int a = Math.Max(minAlpha, (int)(BgAlpha * 2.55f));
            if (free) a = Math.Max(a, 70);
            if (a > 0) using (var b = new SolidBrush(Theme.A(BgColor, a))) Theme.FillRound(g, r, rad, b);
            if (!free) return;
            using (var p = new Pen(Color.FromArgb(210, 232, 172, 108), 1.2f) { DashStyle = DashStyle.Dash }) Theme.StrokeRound(g, RectangleF.Inflate(r, -1, -1), rad, p);
            if (grip)
                using (var b = new SolidBrush(Color.FromArgb(230, 242, 192, 122)))
                    for (int i = -1; i <= 1; i++) g.FillEllipse(b, W - Theme.S(7) - 2, H / 2f + i * Theme.S(6) - 2, 4, 4);
        }

        // 화면에 띄우지 않고 그림만 (메인 창 미리보기)
        bool shooting; Bitmap shot;
        public Bitmap Shot()
        {
            if (rendering) return null;
            rendering = shooting = true; shot = null;
            try { RenderCore(); }
            catch { }
            finally { rendering = shooting = false; }
            Bitmap b = shot; shot = null; return b;
        }

        protected void Finish(Bitmap bmp)
        {
            if (shooting) { shot = (Bitmap)bmp.Clone(); return; }
            if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
            Push(bmp);
        }

        protected virtual void RenderCore()
        {
            int W = Math.Max(MinimumSize.Width, Width);
            float u = Deco.Unit(MainFont, W, 250), w = W / u;
            FontFamily ff = MainFont.FontFamily;
            BuildDef def = Def;
            bool show = Mode == ModeShow && def != null && def.Has(Stage);

            string badge = def != null ? def.Ground + " · " + def.Name : "빌드알리미", main, next = null;
            float big = 36, min = 24;
            if (show) main = def.Get(Stage);
            else { big = 28; min = 15; main = Mode == ModeSelect ? "빌드를 선택하세요" : Mode == ModeRegion ? "맵 이름 위치를 설정하세요" : "대기중"; }
            int ns = show ? def.NextStage(Stage) : -1;
            if (show && ShowNext) next = ns >= 0 ? StageCode.Title(ns) + " " + def.Get(ns) : "마지막 굴!";

            // ── 자리 잡기: 동그라미 오른쪽에 [사냥터·빌드] [지금 할 것] [다음] ──
            const float M = 110;
            float avail = w - M - 10;
            float bigPx = Deco.Fit(ff, main, big, min, avail);
            List<string> lines = Deco.Wrap(ff, main, bigPx, avail);
            float badgePx = Deco.Fit(ff, badge, 14, 9, avail);
            float y0 = 25, yMain = y0 + bigPx * 1.02f + 2, yEnd = yMain + (lines.Count - 1) * bigPx * 1.2f, nextPx = 17, tagW = 0;
            List<string> nextLines = null;
            if (next != null)
            {
                if (ns >= 0) tagW = Deco.Width(ff, "다음", 14) + 8;
                nextPx = Deco.Fit(ff, next, 17, 14, avail - tagW);
                nextLines = Deco.Wrap(ff, next, nextPx, avail - tagW);
                yEnd += 28 + (nextLines.Count - 1) * nextPx * 1.25f;
            }
            float shift = Math.Max(0, (92 - yEnd) / 2); // 줄이 적으면 동그라미 가운데에 맞춤
            float cy = Math.Max(53, (yEnd + 14) / 2);
            int H = (int)Math.Ceiling(Math.Max(106, yEnd + 14) * u);

            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    DrawBack(g, W, H, !locked, 0, true);
                    g.ScaleTransform(u, u);

                    // 굴이 바뀌면 동그라미 둘레가 잠깐 환해짐
                    double ft = (DateTime.Now - flashStart).TotalSeconds / FlashSec;
                    float k = ft >= 0 && ft < 1 ? (float)((1 - ft) * (1 - ft)) : 0;
                    if (k > 0) Deco.Glow(g, 52, cy, 52 + 6 * (1 - k), Theme.Hex(0xFFD98A), (int)(255 * k));

                    double prog = 0;
                    if (show)
                    {
                        int i = 0, n = def.Steps.Count, key = def.KeyOf(Stage);
                        foreach (int s in def.Steps.Keys) { i++; if (s == key) { prog = i / (double)n; break; } }
                    }
                    Deco.Seal(g, 52, cy, 43, prog);
                    if (!show) Deco.Text(g, ff, "···", 52, cy + 8, 30, Deco.Label, 1);
                    else if (StageCode.IsNamed(Stage))
                    {
                        // 이름 맵(레이드): 이름을 한두 줄로
                        string nm = StageCode.NameOf(Stage);
                        int half = (nm.Length + 1) / 2;
                        string[] parts = nm.Length > 3 ? new[] { nm.Substring(0, half), nm.Substring(half) } : new[] { nm };
                        float px = 20;
                        foreach (string s in parts) px = Math.Min(px, Deco.Fit(ff, s, 20, 9, 54));
                        for (int i = 0; i < parts.Length; i++) Deco.Text(g, ff, parts[i], 52, cy + px * 0.36f + (i - (parts.Length - 1) / 2f) * px * 1.15f, px, Theme.Hex(0xFFE79A), 1);
                    }
                    else
                    {
                        string num = StageCode.Label(Stage);
                        float px = Deco.Fit(ff, num, 38, 12, 56);
                        Deco.Text(g, ff, num, 52, cy + 9 - (38 - px) * 0.18f, px, Theme.Hex(0xFFE79A), 1);
                        Deco.Text(g, ff, "굴", 52, cy + 25, 12.5f, Deco.Cream, 1);
                    }

                    Deco.Text(g, ff, badge, M, y0 + shift, badgePx, Deco.Label, 0);
                    float y = yMain + shift;
                    if (Mode == ModeWait && !show) main = lines[0] += new string('·', 1 + DateTime.Now.Second % 3);
                    foreach (string s in lines) { Deco.Text(g, ff, s, M, y, bigPx, k > 0 ? Theme.Mix(MainColor, Color.White, k) : MainColor, 0); y += bigPx * 1.2f; }
                    if (nextLines != null)
                    {
                        y += 28 - bigPx * 1.2f;
                        if (ns >= 0) Deco.Text(g, ff, "다음", M, y, 14, Deco.Label, 0);
                        foreach (string s in nextLines) { Deco.Text(g, ff, s, M + tagW, y, nextPx, ns >= 0 ? Deco.White : Deco.Gold, 0); y += nextPx * 1.25f; }
                    }
                }
                Finish(bmp);
            }
        }

        protected void Push(Bitmap bmp)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new Native.POINT { x = 0, y = 0 };
                var dst = new Native.POINT { x = Left, y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { Native.SelectObject(memDc, old); Native.DeleteObject(hBmp); }
                Native.DeleteDC(memDc);
            }
        }
    }
}
