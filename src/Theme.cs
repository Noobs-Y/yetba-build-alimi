using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace BuildAlimi
{
    static class Theme
    {
        public static readonly Color Bg = Hex(0x0B0C11);
        public static readonly Color Panel = Hex(0x14161F);
        public static readonly Color Panel2 = Hex(0x1C1F2C);
        public static readonly Color Border = Hex(0x2A2E42);
        public static readonly Color Text = Hex(0xECEDF3);
        public static readonly Color Dim = Hex(0x8A8FA8);
        public static readonly Color Gold = Hex(0xF7C948);
        public static readonly Color Orange = Hex(0xFF7A3D);
        public static readonly Color Good = Hex(0x3DDC97);
        public static readonly Color Bad = Hex(0xFF5C7A);

        public const string FontName = "맑은 고딕";
        public static float Dpi = 96f;
        public static float Scale = 1f;

        public static void Init()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Dpi = g.DpiX; } catch { }
            Scale = Dpi / 96f;
        }

        public static int S(float v) { return (int)Math.Round(v * Scale); }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static Font F(float size, FontStyle style)
        {
            string k = size + "|" + (int)style;
            Font f;
            if (!fonts.TryGetValue(k, out f)) { f = new Font(FontName, size, style); fonts[k] = f; }
            return f;
        }

        public static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        public static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }
        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Brush b)
        {
            using (GraphicsPath p = Round(r, rad)) g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float rad, Pen pen)
        {
            using (GraphicsPath p = Round(r, rad)) g.DrawPath(pen, p);
        }

        public static LinearGradientBrush Grad(RectangleF r, Color a, Color b, float angle)
        {
            if (r.Width < 1) r.Width = 1;
            if (r.Height < 1) r.Height = 1;
            return new LinearGradientBrush(r, a, b, angle);
        }

        public static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            using (var sf = new StringFormat { Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(c))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(s, f, b, r, sf);
            }
        }
    }

    // ───────── 공통 베이스 ─────────
    class FxControl : Control
    {
        protected bool hover, pressed;

        public FxControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected Graphics Begin(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.Smooth(g);
            return g;
        }
    }

    // ───────── 버튼 ─────────
    class FxButton : FxControl
    {
        public bool Primary;
        public bool HasSwatch;
        public Color Swatch = Color.White;
        public string Icon = "";

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Theme.S(9);
            if (pressed) r.Inflate(-1, -1);

            if (Primary)
            {
                Color a = hover ? Theme.Mix(Theme.Gold, Color.White, 0.15f) : Theme.Gold;
                Color b = hover ? Theme.Mix(Theme.Orange, Color.White, 0.15f) : Theme.Orange;
                using (var br = Theme.Grad(r, a, b, 0f)) Theme.FillRound(g, r, rad, br);
                using (var hi = Theme.Grad(new RectangleF(r.X, r.Y, r.Width, r.Height / 2), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    Theme.FillRound(g, new RectangleF(r.X, r.Y, r.Width, r.Height / 2), rad, hi);
            }
            else
            {
                using (var br = new SolidBrush(hover ? Theme.Mix(Theme.Panel2, Color.White, 0.06f) : Theme.Panel2)) Theme.FillRound(g, r, rad, br);
                using (var pen = new Pen(hover ? Theme.A(Theme.Gold, 160) : Theme.Border, 1f)) Theme.StrokeRound(g, r, rad, pen);
            }

            Color fg = Primary ? Theme.Hex(0x1A1205) : Theme.Text;
            float x = r.X;
            float w = r.Width;
            if (HasSwatch)
            {
                float d = Height * 0.42f;
                RectangleF sw = new RectangleF(r.X + Theme.S(12), (Height - d) / 2, d, d);
                using (var b = new SolidBrush(Swatch)) g.FillEllipse(b, sw);
                using (var p = new Pen(Color.FromArgb(120, 255, 255, 255), 1.2f)) g.DrawEllipse(p, sw);
                x = sw.Right + Theme.S(4);
                w = r.Right - x - Theme.S(6);
            }
            string label = string.IsNullOrEmpty(Icon) ? Text : Icon + "  " + Text;
            Theme.DrawText(g, label, Theme.F(9.5f, FontStyle.Bold), fg, new RectangleF(x, r.Y, w, r.Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    // ───────── 타이틀바 아이콘 버튼 ─────────
    class IconButton : FxControl
    {
        public bool Danger;
        public IconButton() { BackColor = Theme.Bg; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            if (hover)
                using (var b = new SolidBrush(Danger ? Theme.Hex(0xE5484D) : Theme.Panel2))
                    Theme.FillRound(g, new RectangleF(2, 2, Width - 4, Height - 4), Theme.S(8), b);
            float cx = Width / 2f, cy = Height / 2f, s = Theme.S(5);
            using (var p = new Pen(hover ? Color.White : Theme.Dim, Theme.S(1.6f)))
            {
                if (Danger) { g.DrawLine(p, cx - s, cy - s, cx + s, cy + s); g.DrawLine(p, cx + s, cy - s, cx - s, cy + s); }
                else g.DrawLine(p, cx - s, cy, cx + s, cy);
            }
        }
    }

    // ───────── 빌드 선택 카드 ─────────
    class BuildCard : FxControl
    {
        public string Title = "", Sub = "", Glyph = "";
        public Color ColA, ColB;
        bool selected;
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            RectangleF r = new RectangleF(1, 1, Width - 3, Height - 3);
            float rad = Theme.S(14);

            using (var b = new SolidBrush(Theme.Panel2)) Theme.FillRound(g, r, rad, b);
            if (selected)
            {
                using (var b = Theme.Grad(r, Theme.A(ColA, 70), Theme.A(ColB, 30), 45f)) Theme.FillRound(g, r, rad, b);
                using (var b = Theme.Grad(r, ColA, ColB, 45f))
                using (var p = new Pen(b, Theme.S(2.2f))) Theme.StrokeRound(g, r, rad, p);
            }
            else
            {
                using (var p = new Pen(hover ? Theme.A(ColA, 150) : Theme.Border, 1.2f)) Theme.StrokeRound(g, r, rad, p);
            }

            if (Height < Theme.S(84)) { PaintCompact(g); return; }

            // 엠블럼
            float d = Theme.S(40);
            RectangleF em = new RectangleF(Theme.S(14), Theme.S(14), d, d);
            using (var b = Theme.Grad(em, selected ? ColA : Theme.Mix(ColA, Theme.Panel2, 0.55f), selected ? ColB : Theme.Mix(ColB, Theme.Panel2, 0.55f), 45f))
                g.FillEllipse(b, em);
            Theme.DrawText(g, Glyph, Theme.F(14f, FontStyle.Bold), Color.White, em, StringAlignment.Center, StringAlignment.Center);

            // 체크 배지
            if (selected)
            {
                float cd = Theme.S(22);
                RectangleF cr = new RectangleF(Width - cd - Theme.S(12), Theme.S(12), cd, cd);
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, cr);
                using (var p = new Pen(ColB, Theme.S(2.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new PointF[] {
                        new PointF(cr.X + cd * 0.27f, cr.Y + cd * 0.52f),
                        new PointF(cr.X + cd * 0.44f, cr.Y + cd * 0.68f),
                        new PointF(cr.X + cd * 0.74f, cr.Y + cd * 0.34f) });
            }

            float ty = em.Bottom + Theme.S(10);
            Theme.DrawText(g, (selected ? "V " : "") + Title, Theme.F(12.5f, FontStyle.Bold), selected ? Color.White : Theme.Text,
                new RectangleF(Theme.S(14), ty, Width - Theme.S(20), Theme.S(24)), StringAlignment.Near, StringAlignment.Near);
            Theme.DrawText(g, selected ? "활성화됨" : Sub, Theme.F(8.5f, FontStyle.Regular), selected ? Theme.Mix(ColA, Color.White, 0.4f) : Theme.Dim,
                new RectangleF(Theme.S(14), ty + Theme.S(26), Width - Theme.S(20), Theme.S(18)), StringAlignment.Near, StringAlignment.Near);
        }

        // 빌드가 3개 이상일 때 쓰는 작은 카드
        void PaintCompact(Graphics g)
        {
            float d = Math.Min(Height - Theme.S(16), Theme.S(30));
            RectangleF em = new RectangleF(Theme.S(10), (Height - d) / 2, d, d);
            using (var b = Theme.Grad(em, selected ? ColA : Theme.Mix(ColA, Theme.Panel2, 0.55f), selected ? ColB : Theme.Mix(ColB, Theme.Panel2, 0.55f), 45f))
                g.FillEllipse(b, em);
            Theme.DrawText(g, Glyph, Theme.F(Math.Max(7f, d / Theme.Scale * 0.36f), FontStyle.Bold), Color.White, em, StringAlignment.Center, StringAlignment.Center);
            float tx = em.Right + Theme.S(8);
            Theme.DrawText(g, (selected ? "V " : "") + Title, Theme.F(10f, FontStyle.Bold), selected ? Color.White : Theme.Text,
                new RectangleF(tx, 0, Width - tx - Theme.S(8), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }

    // ───────── 다크 드롭다운 메뉴 색상 ─────────
    class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel2; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Gold; } }
        public override Color MenuItemSelected { get { return Theme.Hex(0x2E2A1E); } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel2; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel2; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel2; } }
        public override Color CheckBackground { get { return Theme.Hex(0x3A3220); } }
        public override Color CheckSelectedBackground { get { return Theme.Hex(0x3A3220); } }
        public override Color CheckPressedBackground { get { return Theme.Hex(0x3A3220); } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }

    // ───────── 토글 스위치 ─────────
    class ToggleSwitch : FxControl
    {
        bool on;
        public event EventHandler CheckedChanged;
        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        }

        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            float h = Theme.S(20), w = Theme.S(36);
            RectangleF tr = new RectangleF(1, (Height - h) / 2, w, h);
            if (on) using (var b = Theme.Grad(tr, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, tr, h / 2, b);
            else using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, tr, h / 2, b);
            float kd = h - Theme.S(6);
            float kx = on ? tr.Right - kd - Theme.S(3) : tr.X + Theme.S(3);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, tr.Y + Theme.S(3), kd, kd);
            Theme.DrawText(g, Text, Theme.F(9f, FontStyle.Regular), on || hover ? Theme.Text : Theme.Dim,
                new RectangleF(w + Theme.S(10), 0, Width - w - Theme.S(10), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }

    // ───────── 슬라이더 ─────────
    class FxSlider : FxControl
    {
        int val = 75;
        public int Minimum = 0, Maximum = 100;
        public int LabelWidth = 96;
        public event EventHandler ValueChanged;
        bool drag;

        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(Minimum, Math.Min(Maximum, value));
                if (v == val) return;
                val = v; Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        RectangleF Track()
        {
            float lw = Theme.S(LabelWidth), rw = Theme.S(44);
            return new RectangleF(lw, Height / 2f - Theme.S(3), Width - lw - rw, Theme.S(6));
        }

        void SetFromX(int x)
        {
            RectangleF t = Track();
            float f = (x - t.X) / t.Width;
            Value = (int)Math.Round(Minimum + f * (Maximum - Minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); drag = true; SetFromX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag) SetFromX(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            RectangleF t = Track();
            Theme.DrawText(g, Text, Theme.F(9f, FontStyle.Regular), Theme.Text, new RectangleF(0, 0, t.X, Height), StringAlignment.Near, StringAlignment.Center);
            using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, t, t.Height / 2, b);
            float f = (val - Minimum) / (float)(Maximum - Minimum);
            RectangleF fill = new RectangleF(t.X, t.Y, Math.Max(t.Height, t.Width * f), t.Height);
            using (var b = Theme.Grad(fill, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, fill, t.Height / 2, b);
            float kd = Theme.S(16);
            float kx = t.X + t.Width * f - kd / 2;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, Height / 2f - kd / 2, kd, kd);
            using (var p = new Pen(Theme.Orange, Theme.S(2))) g.DrawEllipse(p, kx, Height / 2f - kd / 2, kd, kd);
            Theme.DrawText(g, val + "%", Theme.F(9f, FontStyle.Bold), Theme.Gold, new RectangleF(t.Right, 0, Width - t.Right, Height), StringAlignment.Far, StringAlignment.Center);
        }
    }

    // ───────── 인식 미리보기 ─────────
    class PreviewBox : FxControl
    {
        Image img;
        public string Placeholder = "인식 영역 미설정";
        public bool Ok;

        public PreviewBox() { Cursor = Cursors.Default; }

        public Image Image
        {
            get { return img; }
            set { Image old = img; img = value; if (old != null && old != value) old.Dispose(); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Theme.S(10);
            using (var b = new SolidBrush(Theme.Hex(0x07080B))) Theme.FillRound(g, r, rad, b);
            if (img != null)
            {
                using (GraphicsPath p = Theme.Round(r, rad))
                {
                    g.SetClip(p);
                    float sc = Math.Min(r.Width / img.Width, r.Height / img.Height);
                    float w = img.Width * sc, h = img.Height * sc;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
                    g.ResetClip();
                }
            }
            else
            {
                Theme.DrawText(g, Placeholder, Theme.F(9f, FontStyle.Regular), Theme.Dim, r, StringAlignment.Center, StringAlignment.Center);
            }
            using (var p = new Pen(img == null ? Theme.Border : (Ok ? Theme.A(Theme.Good, 200) : Theme.A(Theme.Dim, 120)), 1.4f))
                Theme.StrokeRound(g, r, rad, p);
        }
    }

    // ───────── 빌드 순서표 ─────────
    class StepList : FxControl
    {
        BuildDef build;
        int stage = -1;
        public StepList() { Cursor = Cursors.Hand; }
        public void SetState(BuildDef b, int s) { build = b; stage = s; Invalidate(); }
        // 줄을 누르면 그 굴(맵)로 직접 바꿈 (자동으로 못 읽을 때)
        public event Action<int> StagePicked;

        float RowH { get { return build == null || build.Steps.Count == 0 ? 0 : Math.Min(Height / (float)build.Steps.Count, Theme.S(34)); } }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (build == null || e.Button != MouseButtons.Left || RowH <= 0) return;
            int i = (int)(e.Y / RowH);
            var keys = new System.Collections.Generic.List<int>(build.Steps.Keys);
            if (i >= 0 && i < keys.Count && StagePicked != null) StagePicked(keys[i]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            if (build == null)
            {
                Theme.DrawText(g, "왼쪽에서 빌드를 선택하세요", Theme.F(10f, FontStyle.Regular), Theme.Dim,
                    new RectangleF(0, 0, Width, Height), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            Color ca = build.A, cb = build.B;
            var keys = new System.Collections.Generic.List<int>(build.Steps.Keys);
            int n = keys.Count;
            bool valid = build.Has(stage);
            int curKey = valid ? build.KeyOf(stage) : -1;
            int nextSt = valid ? build.KeyOf(build.NextStage(stage)) : -1;
            float numW = build.HasNamed ? 124 : build.Floored ? 58 : 44;   // "5-20굴"·"용왕용마의침소" 는 칸이 더 넓어야 함
            float rowH = RowH;
            for (int i = 0; i < n; i++)
            {
                int st = keys[i];
                RectangleF row = new RectangleF(0, i * rowH, Width - 1, rowH - Theme.S(2));
                bool cur = valid && st == curKey;
                bool past = valid && st < curKey;
                bool next = st == nextSt;
                string text = build.Steps[st];
                bool rest = text == "쉬는중";

                if (cur)
                {
                    using (var b = Theme.Grad(row, Theme.A(ca, 110), Theme.A(cb, 60), 0f)) Theme.FillRound(g, row, Theme.S(7), b);
                    using (var b = Theme.Grad(row, ca, cb, 0f))
                    using (var p = new Pen(b, Theme.S(1.6f))) Theme.StrokeRound(g, row, Theme.S(7), p);
                }
                else if (next)
                {
                    using (var p = new Pen(Theme.A(ca, 90), 1f) { DashStyle = DashStyle.Dash }) Theme.StrokeRound(g, row, Theme.S(7), p);
                }
                else if (i % 2 == 0)
                {
                    using (var b = new SolidBrush(Theme.A(Color.White, 6))) Theme.FillRound(g, row, Theme.S(7), b);
                }

                Color numC = cur ? Color.White : (past ? Theme.A(Theme.Dim, 110) : Theme.Dim);
                Color txtC = cur ? Color.White : past ? Theme.A(Theme.Dim, 120) : rest ? Theme.Hex(0x5E6380) : Theme.Text;
                float fs = Math.Max(7.5f, Math.Min(10.5f, rowH / Theme.Scale * 0.42f));
                Theme.DrawText(g, StageCode.Title(st), Theme.F(fs, FontStyle.Bold), numC,
                    new RectangleF(row.X + Theme.S(10), row.Y, Theme.S(numW), row.Height), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawText(g, text, Theme.F(fs, cur ? FontStyle.Bold : FontStyle.Regular), txtC,
                    new RectangleF(row.X + Theme.S(numW + 14), row.Y, row.Width - Theme.S(numW + 66), row.Height), StringAlignment.Near, StringAlignment.Center);
                if (cur || next)
                    Theme.DrawText(g, cur ? "NOW" : "NEXT", Theme.F(7.5f, FontStyle.Bold), cur ? Color.White : Theme.A(ca, 200),
                        new RectangleF(row.Right - Theme.S(56), row.Y, Theme.S(48), row.Height), StringAlignment.Far, StringAlignment.Center);
            }
        }
    }
}
