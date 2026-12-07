using System;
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
        public int BgAlpha = 78; // %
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

        Color AccA { get { return Def != null ? Def.A : Theme.Gold; } }
        Color AccB { get { return Def != null ? Def.B : Theme.Orange; } }

        protected static GraphicsPath TextPath(string s, Font f, float emPx, RectangleF rect, StringFormat sf)
        {
            var p = new GraphicsPath();
            p.AddString(s, f.FontFamily, (int)f.Style, emPx, rect, sf);
            return p;
        }

        // 테두리 + 그림자 + 그라데이션 채움 텍스트
        protected static void DrawFancyText(Graphics g, GraphicsPath p, float emPx, Color top, Color bottom, Color glow, RectangleF box)
        {
            if (glow.A > 0)
                using (var gp = new Pen(glow, emPx * 0.34f) { LineJoin = LineJoin.Round }) g.DrawPath(gp, p);
            using (var sp = new Pen(Color.FromArgb(230, 0, 0, 0), Math.Max(2f, emPx * 0.15f)) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
            using (var b = Theme.Grad(box, top, bottom, 90f)) g.FillPath(b, p);
        }

        public void Render()
        {
            if (!IsHandleCreated || rendering) return;
            rendering = true;
            try { RenderCore(); }
            catch { }
            finally { rendering = false; }
        }

        protected virtual void RenderCore()
        {
            int W = Math.Max(MinimumSize.Width, Width);
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f;
            float pad = em * 0.7f;
            float smallPx = Math.Max(10f, em * 0.5f);
            Color ca = AccA, cb = AccB;
            BuildDef def = Def;
            bool show = Mode == ModeShow && def != null && def.Has(Stage);

            string badge = def != null ? def.Ground + " · " + def.Name : "빌드알리미";
            string stageTxt = show ? StageCode.Label(Stage) + "굴" : "";
            string clock = ShowClock ? DateTime.Now.ToString("tt h:mm:ss", Ko) : "";
            string main;
            float mainEm = em;
            if (show) main = def.Get(Stage);
            else if (Mode == ModeSelect) { main = "빌드를 선택하세요"; mainEm = em * 0.72f; }
            else if (Mode == ModeRegion) { main = "맵 이름 위치를 설정하세요"; mainEm = em * 0.72f; }
            else main = "대기중" + new string('·', 1 + DateTime.Now.Second % 3);
            string next = null;
            if (show && ShowNext)
            {
                int ns = def.NextStage(Stage);
                next = ns >= 0 ? StageCode.Label(ns) + "굴  " + def.Get(ns) : "마지막 굴!";
            }

            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var measureBmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(measureBmp))
            using (var smallFont = new Font(MainFont.FontFamily, smallPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var mainFont = new Font(MainFont.FontFamily, mainEm, MainFont.Style, GraphicsUnit.Pixel))
            using (var nextFont = new Font(MainFont.FontFamily, em * 0.62f, MainFont.Style, GraphicsUnit.Pixel))
            {
                sf.FormatFlags &= ~StringFormatFlags.NoWrap;
                float innerW = W - pad * 2;

                // ── 레이아웃 계산 ──
                float y = pad;
                float hdrH = smallPx * 1.75f;
                float yHdr = y;
                y += hdrH + em * 0.4f;
                SizeF mainSz = mg.MeasureString(main, mainFont, (int)innerW, sf);
                float yMain = y;
                y += mainSz.Height + em * 0.2f;
                float yNext = 0, nextH = 0, nextTagW = 0;
                if (next != null)
                {
                    nextTagW = mg.MeasureString("NEXT", smallFont, 1000, sf).Width + smallPx * 1.0f;
                    nextH = Math.Max(mg.MeasureString(next, nextFont, (int)Math.Max(10, innerW - nextTagW - em * 0.4f), sf).Height, smallPx * 1.5f);
                    yNext = y + em * 0.1f;
                    y = yNext + nextH + em * 0.1f;
                }
                float barH = Math.Max(4f, em * 0.2f), yBar = 0;
                if (show)
                {
                    yBar = y + em * 0.3f;
                    y = yBar + barH;
                }
                y += pad;
                int H = (int)Math.Ceiling(y);

                using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.Clear(Color.Transparent);

                        RectangleF panel = new RectangleF(1, 1, W - 2.5f, H - 2.5f);
                        float rad = em * 0.6f;
                        int a = (int)(BgAlpha * 2.55f);
                        if (!locked) a = Math.Max(a, 40);

                        // 배경
                        if (a > 0)
                        {
                            using (var b = Theme.Grad(panel, Color.FromArgb(a, Theme.Mix(BgColor, Color.White, 0.07f)), Color.FromArgb(a, BgColor), 90f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(ca, a * 40 / 255), Color.FromArgb(0, cb), 25f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(ca, Math.Min(220, a + 60)), Theme.A(cb, Math.Min(220, a + 60)), 0f))
                            using (var p = new Pen(b, Math.Max(1.2f, em * 0.06f))) Theme.StrokeRound(g, panel, rad, p);
                        }

                        // 굴 변경 플래시
                        double ft = (DateTime.Now - flashStart).TotalSeconds / FlashSec;
                        if (ft >= 0 && ft < 1)
                        {
                            float k = (float)(1 - ft);
                            k = k * k;
                            using (var b = Theme.Grad(panel, Theme.A(ca, (int)(90 * k)), Theme.A(cb, 0), 90f)) Theme.FillRound(g, panel, rad, b);
                            for (int i = 3; i >= 1; i--)
                                using (var p = new Pen(Theme.A(Theme.Mix(ca, Color.White, 0.3f), (int)(255 * k / i)), em * 0.07f * i))
                                    Theme.StrokeRound(g, RectangleF.Inflate(panel, -em * 0.035f * i, -em * 0.035f * i), rad, p);
                        }

                        // ── 헤더: 빌드 배지 / 굴 / 시계 ──
                        float bw = mg.MeasureString(badge, smallFont, 1000, sf).Width + smallPx * 1.3f;
                        RectangleF pill = new RectangleF(pad, yHdr, bw, hdrH);
                        using (var b = Theme.Grad(pill, ca, cb, 0f)) Theme.FillRound(g, pill, hdrH / 2, b);
                        using (var p = TextPath(badge, smallFont, smallPx, new RectangleF(pill.X + smallPx * 0.65f, pill.Y + (hdrH - smallPx * 1.15f) / 2 + smallPx * 0.08f, bw, hdrH), sf))
                        {
                            using (var sp = new Pen(Color.FromArgb(90, 0, 0, 0), smallPx * 0.18f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                            g.FillPath(Brushes.White, p);
                        }
                        float hx = pill.Right + smallPx * 0.6f;
                        if (stageTxt.Length > 0)
                        {
                            float sPx = smallPx * 1.25f;
                            using (var sfnt = new Font(MainFont.FontFamily, sPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (var p = TextPath(stageTxt, sfnt, sPx, new RectangleF(hx, yHdr + (hdrH - sPx * 1.15f) / 2, 1000, hdrH * 2), sf))
                                DrawFancyText(g, p, sPx, Theme.Mix(ca, Color.White, 0.55f), ca, Color.Empty, new RectangleF(hx, yHdr, 100, hdrH));
                        }
                        if (clock.Length > 0)
                        {
                            float cw = mg.MeasureString(clock, smallFont, 1000, sf).Width;
                            using (var p = TextPath(clock, smallFont, smallPx, new RectangleF(W - pad - cw - 2, yHdr + (hdrH - smallPx * 1.15f) / 2, cw + 10, hdrH), sf))
                            {
                                using (var sp = new Pen(Color.FromArgb(200, 0, 0, 0), smallPx * 0.2f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                                using (var b = new SolidBrush(Theme.Mix(TextColor, Color.FromArgb(200, 205, 220), 0.6f))) g.FillPath(b, p);
                            }
                        }

                        // ── 메인 텍스트 ──
                        RectangleF mr = new RectangleF(pad, yMain, innerW, mainSz.Height + 4);
                        using (var p = TextPath(main, mainFont, mainEm, mr, sf))
                        {
                            Color top, bot, glow;
                            if (show) { top = Theme.Mix(TextColor, Color.White, 0.45f); bot = TextColor; glow = Theme.A(ca, 70); }
                            else { top = Theme.Mix(TextColor, Color.Gray, 0.35f); bot = Theme.Mix(TextColor, Color.Gray, 0.55f); glow = Color.Empty; }
                            DrawFancyText(g, p, mainEm, top, bot, glow, mr);
                        }

                        // ── 다음 단계 ──
                        if (next != null)
                        {
                            RectangleF tag = new RectangleF(pad, yNext + (Math.Min(nextH, em * 0.62f * 1.3f) - smallPx * 1.5f) / 2, nextTagW, smallPx * 1.5f);
                            using (var b = new SolidBrush(Theme.A(ca, 50))) Theme.FillRound(g, tag, tag.Height / 2, b);
                            using (var pn = new Pen(Theme.A(ca, 200), 1.2f)) Theme.StrokeRound(g, tag, tag.Height / 2, pn);
                            using (var p = TextPath("NEXT", smallFont, smallPx * 0.85f, new RectangleF(tag.X + smallPx * 0.5f, tag.Y + smallPx * 0.25f, nextTagW, tag.Height), sf))
                                using (var b = new SolidBrush(Theme.Mix(ca, Color.White, 0.5f))) g.FillPath(b, p);

                            float nx = tag.Right + em * 0.35f;
                            RectangleF nr = new RectangleF(nx, yNext, W - pad - nx, nextH + 4);
                            using (var p = TextPath(next, nextFont, em * 0.62f, nr, sf))
                            {
                                Color c = Theme.Mix(TextColor, Color.FromArgb(190, 195, 210), 0.55f);
                                DrawFancyText(g, p, em * 0.62f, c, Theme.Mix(c, Color.Gray, 0.25f), Color.Empty, nr);
                            }
                        }

                        // ── 진행 바 (2~20굴) ──
                        if (show)
                        {
                            var keys = new System.Collections.Generic.List<int>(def.Steps.Keys);
                            int n = keys.Count;
                            int curKey = def.KeyOf(Stage);
                            float gap = Math.Max(n > 30 ? 1f : 2f, em * (n > 30 ? 0.04f : 0.09f));
                            float sw = (innerW - gap * (n - 1)) / n;
                            for (int i = 0; i < n; i++)
                            {
                                int st = keys[i];
                                RectangleF sr = new RectangleF(pad + i * (sw + gap), yBar, sw, barH);
                                Color c;
                                float pos = n > 1 ? i / (float)(n - 1) : 0f;
                                if (st < curKey) c = Theme.Mix(ca, cb, pos);
                                else if (st == curKey) c = Theme.Mix(Theme.Mix(ca, cb, pos), Color.White, 0.45f);
                                else c = Color.FromArgb(Math.Max(45, a / 3), 255, 255, 255);
                                if (st == curKey)
                                {
                                    RectangleF gl = RectangleF.Inflate(sr, gap * 0.8f, gap * 0.8f);
                                    using (var b = new SolidBrush(Theme.A(ca, 90))) Theme.FillRound(g, gl, gl.Height / 2, b);
                                }
                                using (var b = new SolidBrush(c)) Theme.FillRound(g, sr, barH / 2, b);
                            }
                        }

                        // ── 고정 해제 표시 (이동/크기조절 핸들) ──
                        if (!locked)
                        {
                            using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash })
                                Theme.StrokeRound(g, RectangleF.Inflate(panel, -3, -3), rad, p);
                            float gx = W - Theme.S(7), gy = H / 2f;
                            using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                                for (int i = -1; i <= 1; i++) g.FillEllipse(b, gx - 2, gy + i * Theme.S(6) - 2, 4, 4);
                        }
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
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
