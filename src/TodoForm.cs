using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 숙제 체크리스트 창 (게임 위에 떠 있고, 고정 상태에서도 클릭으로 체크·편집)
    //   클릭 = 체크, 더블클릭 = 이름 고치기, 오른쪽 클릭 = 고치기/위로/아래로/지우기, + 추가 = 새 항목
    //   고정 해제 때만 제목 줄 끌어서 이동, 오른쪽 끝 끌어서 폭 조절
    class TodoForm : OverlayForm
    {
        public TodoList List;
        public event Action Changed;
        bool moveLocked = true, expanded;

        const int KHead = 0, KItem = 1, KAdd = 2, KDone = 3;
        class Row { public RectangleF R; public int Kind; public bool Weekly; public int Index; }
        readonly List<Row> rows = new List<Row>();
        float headH;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        TodoEditor editor;

        public TodoForm()
        {
            Text = MainForm.AppTitle + " 숙제";
            Mode = ModeShow;
            ShowClock = false;
            MinimumSize = new Size(Theme.S(150), 20);
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            menu.ShowImageMargin = false;
            menu.Font = Theme.F(9.5f, FontStyle.Bold);
        }

        // 고정 = 이동·크기 조절만 막음 (체크·편집 클릭은 항상 받음)
        public bool MoveLocked
        {
            get { return moveLocked; }
            set { moveLocked = value; Render(); }
        }

        void Fire() { expanded = false; Render(); if (Changed != null) Changed(); }

        bool AllDone
        {
            get
            {
                if (List == null || List.Daily.Count + List.Weekly.Count == 0) return false;
                foreach (TodoItem t in List.Daily) if (!t.Done) return false;
                foreach (TodoItem t in List.Weekly) if (!t.Done) return false;
                return true;
            }
        }

        static int Count(List<TodoItem> l) { int n = 0; foreach (TodoItem t in l) if (t.Done) n++; return n; }

        Row Hit(Point p)
        {
            foreach (Row r in rows) if (r.R.Contains(p)) return r;
            return null;
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, HTCLIENT = 1, HTCAPTION = 2, HTRIGHT = 11, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; } // 클릭해도 게임 창 포커스 유지
            if (m.Msg == WM_NCHITTEST)
            {
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int r = HTCLIENT;
                if (!moveLocked)
                {
                    if (p.X >= Width - Theme.S(10)) r = HTRIGHT;
                    else if (p.Y < headH && Hit(p) == null) r = HTCAPTION;
                }
                m.Result = (IntPtr)r;
                return;
            }
            const int WM_NCLBUTTONDBLCLK = 0xA3;
            if (m.Msg == WM_NCLBUTTONDBLCLK) return; // 제목 줄 더블클릭으로 최대화 안 되게
            base.WndProc(ref m);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (List == null) return;
            Row r = Hit(e.Location);
            if (e.Button == MouseButtons.Right) { if (r != null && r.Kind == KItem) ShowMenu(r, e.Location); return; }
            if (e.Button != MouseButtons.Left || r == null) return;
            if (r.Kind == KItem) { TodoItem t = List.Of(r.Weekly)[r.Index]; t.Done = !t.Done; Fire(); }
            else if (r.Kind == KAdd) StartEdit(r, null);
            else if (r.Kind == KDone) { expanded = true; Render(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (List == null || e.Button != MouseButtons.Left) return;
            Row r = Hit(e.Location);
            if (r == null || r.Kind != KItem) return;
            TodoItem t = List.Of(r.Weekly)[r.Index];
            t.Done = !t.Done; // 첫 클릭에서 바뀐 체크 되돌림
            Fire();
            Row again = FindRow(KItem, r.Weekly, r.Index);
            if (again != null) StartEdit(again, t.Name);
        }

        Row FindRow(int kind, bool weekly, int index)
        {
            foreach (Row r in rows) if (r.Kind == kind && r.Weekly == weekly && r.Index == index) return r;
            return null;
        }

        void ShowMenu(Row r, Point at)
        {
            bool w = r.Weekly; int i = r.Index;
            int n = List.Of(w).Count;
            menu.Items.Clear();
            menu.Items.Add("이름 고치기", null, delegate { Row x = FindRow(KItem, w, i); if (x != null) StartEdit(x, List.Of(w)[i].Name); });
            ToolStripItem up = menu.Items.Add("위로", null, delegate { List.Move(w, i, -1); Fire(); });
            ToolStripItem dn = menu.Items.Add("아래로", null, delegate { List.Move(w, i, 1); Fire(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("지우기", null, delegate { List.Remove(w, i); Fire(); });
            up.Enabled = i > 0; dn.Enabled = i < n - 1;
            foreach (ToolStripItem it in menu.Items) it.ForeColor = Theme.Text;
            menu.Show(this, at);
        }

        // 항목 위에 입력칸을 띄움. oldName == null 이면 새로 추가
        void StartEdit(Row r, string oldName)
        {
            if (editor != null && !editor.IsDisposed) editor.Close();
            bool w = r.Weekly; int i = r.Index; bool add = r.Kind == KAdd;
            Rectangle scr = RectangleToScreen(Rectangle.Round(r.R));
            editor = new TodoEditor(oldName ?? "", delegate(string text)
            {
                bool ok = add ? List.Add(w, text) : List.Rename(w, i, text);
                if (ok) Fire();
                return ok;
            });
            editor.CaptureVisible = CaptureVisible;
            editor.ShowAt(scr, Theme.F(10f, FontStyle.Bold));
        }

        protected override void RenderCore()
        {
            int W = Math.Max(MinimumSize.Width, Width);
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f * 0.62f;
            float pad = em * 0.7f, rowH = em * 1.55f, smallPx = Math.Max(10f, em * 0.82f);
            Color ca = Theme.Gold, cb = Theme.Orange;
            rows.Clear();
            bool folded = AllDone && !expanded;

            // ── 줄 배치 ──
            float y = pad * 0.8f;
            float innerW = W - pad * 2;
            if (List == null) folded = false;
            if (folded)
            {
                rows.Add(new Row { R = new RectangleF(pad * 0.5f, y, W - pad, rowH), Kind = KDone });
                y += rowH;
                headH = y;
            }
            else
            {
                foreach (bool wk in new[] { false, true })
                {
                    if (wk) y += em * 0.5f; // 구분선 자리
                    rows.Add(new Row { R = new RectangleF(pad, y, innerW, rowH * 0.9f), Kind = KHead, Weekly = wk });
                    if (!wk) headH = y + rowH * 0.9f;
                    y += rowH * 0.9f;
                    if (List != null)
                        for (int i = 0; i < List.Of(wk).Count; i++)
                        { rows.Add(new Row { R = new RectangleF(pad * 0.5f, y, W - pad, rowH), Kind = KItem, Weekly = wk, Index = i }); y += rowH; }
                    rows.Add(new Row { R = new RectangleF(pad * 0.5f, y, W - pad, rowH * 0.85f), Kind = KAdd, Weekly = wk });
                    y += rowH * 0.85f;
                }
            }
            y += pad * 0.6f;
            int H = (int)Math.Ceiling(y);
            rows.RemoveAll(delegate(Row r) { return r.Kind == KHead; }); // 제목 줄은 클릭 대상 아님 (그리기용 위치는 아래에서 다시 계산)

            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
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

                    Color txt = Theme.Mix(TextColor, Color.White, 0.25f);
                    Color dim = Color.FromArgb(150, 155, 170);
                    if (folded)
                    {
                        RectangleF r = rows[0].R;
                        DrawLabel(g, "숙제 끝 ✓", fItem, em, new RectangleF(r.X + pad * 0.5f, r.Y + (rowH - em * 1.15f) / 2, r.Width, rowH), TextColor, sf, false);
                    }
                    else
                    {
                        float yy = pad * 0.8f;
                        foreach (bool wk in new[] { false, true })
                        {
                            List<TodoItem> l = List != null ? List.Of(wk) : new List<TodoItem>();
                            if (wk)
                            {
                                using (var p = new Pen(Theme.A(ca, 110), 1f)) g.DrawLine(p, pad, yy + em * 0.25f, W - pad, yy + em * 0.25f);
                                yy += em * 0.5f;
                            }
                            string title = wk ? "이번 주" : "오늘 숙제";
                            string cnt = Count(l) + "/" + l.Count;
                            float ty = yy + (rowH * 0.9f - smallPx * 1.15f) / 2;
                            DrawLabel(g, title, fSmall, smallPx, new RectangleF(pad, ty, innerW, rowH), Theme.Mix(ca, Color.White, 0.35f), sf, false);
                            float cw = g.MeasureString(cnt, fSmall, 1000, sf).Width;
                            DrawLabel(g, cnt, fSmall, smallPx, new RectangleF(W - pad - cw - 2, ty, cw + 10, rowH), Theme.Mix(ca, Color.White, 0.35f), sf, false);
                            yy += rowH * 0.9f;
                            foreach (Row r in rows)
                            {
                                if (r.Weekly != wk) continue;
                                if (r.Kind == KItem)
                                {
                                    TodoItem t = l[r.Index];
                                    float bx = r.R.X + pad * 0.5f, bs = em * 0.95f, by = r.R.Y + (rowH - bs) / 2;
                                    RectangleF box = new RectangleF(bx, by, bs, bs);
                                    if (t.Done)
                                    {
                                        using (var b = Theme.Grad(box, Theme.Mix(ca, Color.White, 0.3f), ca, 90f)) Theme.FillRound(g, box, bs * 0.22f, b);
                                        using (var p = new Pen(Theme.Hex(0x1A1205), Math.Max(1.5f, bs * 0.14f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                                            g.DrawLines(p, new[] { new PointF(bx + bs * 0.22f, by + bs * 0.52f), new PointF(bx + bs * 0.42f, by + bs * 0.72f), new PointF(bx + bs * 0.78f, by + bs * 0.3f) });
                                    }
                                    else
                                    {
                                        using (var b = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) Theme.FillRound(g, box, bs * 0.22f, b);
                                        using (var p = new Pen(ca, Math.Max(1.2f, bs * 0.1f))) Theme.StrokeRound(g, box, bs * 0.22f, p);
                                    }
                                    float tx = bx + bs + em * 0.45f;
                                    RectangleF tr = new RectangleF(tx, r.R.Y + (rowH - em * 1.15f) / 2, W - pad - tx, rowH);
                                    DrawLabel(g, t.Name, fItem, em, tr, t.Done ? dim : txt, sf, t.Done);
                                }
                                else if (r.Kind == KAdd)
                                {
                                    float ah = r.R.Height;
                                    DrawLabel(g, wk ? "+ 주간 추가" : "+ 일일 추가", fSmall, smallPx, new RectangleF(r.R.X + pad * 0.5f, r.R.Y + (ah - smallPx * 1.15f) / 2, innerW, ah), Theme.A(ca, 200), sf, false);
                                }
                            }
                            yy += rowH * l.Count + rowH * 0.85f;
                        }
                    }

                    if (!moveLocked)
                    {
                        using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash })
                            Theme.StrokeRound(g, RectangleF.Inflate(panel, -3, -3), rad, p);
                        float gx = W - Theme.S(6), gy = H / 2f;
                        using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                            for (int i = -1; i <= 1; i++) g.FillEllipse(b, gx - 2, gy + i * Theme.S(6) - 2, 4, 4);
                    }
                }
                if (Height != H || Width != W) Size = new Size(W, H);
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }

        static void DrawLabel(Graphics g, string s, Font f, float px, RectangleF r, Color c, StringFormat sf, bool strike)
        {
            using (GraphicsPath p = TextPath(s, f, px, new RectangleF(r.X, r.Y, Math.Max(10, r.Width), r.Height), sf))
            {
                using (var sp = new Pen(Color.FromArgb(190, 0, 0, 0), Math.Max(2f, px * 0.16f)) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                using (var b = new SolidBrush(c)) g.FillPath(b, p);
                if (strike)
                {
                    RectangleF bb = p.GetBounds();
                    float my = bb.Y + bb.Height * 0.55f;
                    using (var pen = new Pen(c, Math.Max(1.2f, px * 0.08f))) g.DrawLine(pen, bb.X - 1, my, bb.Right + 1, my);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (editor != null && !editor.IsDisposed) editor.Close();
            base.OnFormClosing(e);
        }
    }

    // 이름 입력칸 (Enter = 확정, Esc·다른 곳 클릭 = 취소)
    class TodoEditor : Form
    {
        readonly TextBox box = new TextBox();
        readonly Func<string, bool> commit;
        bool closing;
        public bool CaptureVisible;

        public TodoEditor(string text, Func<string, bool> commit)
        {
            this.commit = commit;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Gold;
            Padding = new Padding(2);
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Panel2;
            box.ForeColor = Theme.Text;
            box.Text = text;
            box.Dock = DockStyle.Fill;
            box.MaxLength = 60;
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    if (commit(box.Text)) Done();
                    else { BackColor = Theme.Bad; box.SelectAll(); } // 빈 이름·같은 이름
                }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Done(); }
                else if (BackColor != Theme.Gold) BackColor = Theme.Gold;
            };
            Controls.Add(box);
            Deactivate += delegate { Done(); };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } // WS_EX_TOOLWINDOW
        }

        void Done()
        {
            if (closing) return;
            closing = true;
            BeginInvoke(new Action(Close));
        }

        public void ShowAt(Rectangle row, Font f)
        {
            box.Font = f;
            int h = box.PreferredHeight + 6;
            Bounds = new Rectangle(row.X, row.Y + (row.Height - h) / 2, Math.Max(Theme.S(120), row.Width), h);
            Show();
            try { Native.SetWindowDisplayAffinity(Handle, CaptureVisible ? 0u : 0x11u); } catch { }
            Activate();
            box.Focus();
            box.SelectAll();
        }
    }
}
