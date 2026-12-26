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
            float u = Deco.Unit(MainFont, W, 190), w = W / u, L = 8, R = w - 8;
            FontFamily ff = MainFont.FontFamily;
            const float HeadH = 40, RowH = 29, AddH = 25, Gap = 8;
            rows.Clear();
            bool folded = List != null && AllDone && !expanded;

            // ── 줄 배치 (클릭 칸은 화면 px) ──
            Func<float, float, RectangleF> box = (y0, h0) => new RectangleF(3 * u, y0 * u, W - 6 * u, h0 * u);
            var heads = new float[2];
            float y = 4;
            if (folded)
            {
                rows.Add(new Row { R = box(y, RowH), Kind = KDone });
                y += RowH; headH = y * u;
            }
            else
                foreach (bool wk in new[] { false, true })
                {
                    if (wk) y += Gap;
                    heads[wk ? 1 : 0] = y;
                    y += HeadH;
                    if (!wk) headH = y * u;
                    if (List != null)
                        for (int i = 0; i < List.Of(wk).Count; i++) { rows.Add(new Row { R = box(y, RowH), Kind = KItem, Weekly = wk, Index = i }); y += RowH; }
                    rows.Add(new Row { R = box(y, AddH), Kind = KAdd, Weekly = wk });
                    y += AddH;
                }
            int H = (int)Math.Ceiling((y + 4) * u);

            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    DrawBack(g, W, H, !moveLocked, 3, true); // 바탕이 없어도 클릭은 받게 아주 조금은 칠함
                    g.ScaleTransform(u, u);
                    if (!folded)
                        for (int k = 0; k < 2; k++)
                        {
                            List<TodoItem> l = List != null ? List.Of(k == 1) : new List<TodoItem>();
                            Deco.Text(g, ff, k == 1 ? "이번 주" : "오늘 숙제", L, heads[k] + 21, 17, Deco.Gold, 0);
                            Deco.Text(g, ff, Count(l) + "/" + l.Count, R, heads[k] + 21, 17, Deco.Cream, 2);
                            Deco.Rule(g, L, heads[k] + 31, R - L);
                        }
                    foreach (Row r in rows)
                    {
                        float ry = r.R.Y / u;
                        if (r.Kind == KDone) { Deco.Check(g, L + 12, ry + 14, true); Deco.Text(g, ff, "숙제 끝", L + 30, ry + 21, 18, MainColor, 0); }
                        else if (r.Kind == KAdd) Deco.Text(g, ff, "+ 추가", L + 30, ry + 16, 14, Deco.Label, 0);
                        else
                        {
                            TodoItem t = List.Of(r.Weekly)[r.Index];
                            float x = L + 30, maxW = R - x;
                            float px = Deco.Fit(ff, t.Name, 18, 14, maxW);
                            string name = Deco.Cut(ff, t.Name, px, maxW);
                            Deco.Check(g, L + 12, ry + 14, t.Done);
                            float tw = Deco.Text(g, ff, name, x, ry + 14 + px * 0.37f, px, t.Done ? Deco.Faded : Deco.White, 0);
                            if (t.Done) using (var p = new Pen(Deco.Faded, 1.6f)) g.DrawLine(p, x - 1, ry + 15, x + 1 + tw, ry + 15);
                        }
                    }
                }
                if (Height != H || Width != W) Size = new Size(W, H);
                Finish(bmp);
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
