using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace BuildAlimi
{
    // ── 사냥 통계 창 ── 오늘 / 이번 주 / 전체 합계, 굴별 효율 순위, 기록별 굴·바퀴 상세
    class StatsForm : Form
    {
        readonly string path;
        List<HuntRecord> all = new List<HuntRecord>();
        PeriodStats ps;
        int period = 0; // 0 오늘, 1 이번 주, 2 전체
        HuntRecord selected;

        readonly FxButton[] periodBtns = { new FxButton(), new FxButton(), new FxButton() };
        readonly FxButton openBtn = new FxButton(), rankBtn = new FxButton();
        readonly IconButton btnClose = new IconButton { Danger = true };
        readonly DarkList records = new DarkList(), detail = new DarkList();

        const int W0 = 980, H0 = 640;
        static Rectangle Sc(int x, int y, int w, int h) { return new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h)); }

        public StatsForm(string huntFile)
        {
            path = huntFile;
            Text = MainForm.AppTitle + " - 사냥 통계";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W0), Theme.S(H0));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            btnClose.Bounds = Sc(W0 - 52, 12, 36, 32);
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);

            string[] names = { "오늘", "이번 주", "전체" };
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                periodBtns[i].Text = names[i];
                periodBtns[i].BackColor = Theme.Bg;
                periodBtns[i].Bounds = Sc(20 + i * 98, 62, 90, 32);
                periodBtns[i].Click += delegate { period = k; selected = null; Reload(false); };
                Controls.Add(periodBtns[i]);
            }
            openBtn.Text = "기록 파일 열기"; openBtn.Icon = "✎"; openBtn.BackColor = Theme.Bg;
            openBtn.Bounds = Sc(W0 - 170, 62, 150, 32);
            openBtn.Click += delegate
            {
                try { if (File.Exists(path)) System.Diagnostics.Process.Start("notepad.exe", "\"" + path + "\""); } catch { }
            };
            Controls.Add(openBtn);

            records.Bounds = Sc(20, 226, 500, 394);
            records.Columns.Add("기록 일시", Theme.S(104));
            records.Columns.Add("사냥 시간", Theme.S(74));
            records.Columns.Add("획득", Theme.S(100));
            records.Columns.Add("시간당", Theme.S(96));
            records.Columns.Add("빌드 · 바퀴", Theme.S(116));
            records.SelectedIndexChanged += delegate
            {
                selected = records.SelectedItems.Count > 0 ? records.SelectedItems[0].Tag as HuntRecord : null;
                FillDetail();
            };
            Controls.Add(records);

            detail.Bounds = Sc(534, 226, 426, 394);
            detail.Columns.Add("굴", Theme.S(110));
            detail.Columns.Add("횟수", Theme.S(44));
            detail.Columns.Add("시간", Theme.S(60));
            detail.Columns.Add("획득", Theme.S(80));
            detail.Columns.Add("시간당", Theme.S(78));
            Controls.Add(detail);

            rankBtn.Text = "기간 순위 보기"; rankBtn.BackColor = Theme.Bg;
            rankBtn.Bounds = Sc(W0 - 140, 194, 120, 26);
            rankBtn.Click += delegate { records.SelectedItems.Clear(); selected = null; FillDetail(); };
            Controls.Add(rankBtn);

            Reload(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; Native.DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { }
            try { int v = 1; Native.DwmSetWindowAttribute(Handle, 20, ref v, 4); } catch { }
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        // 기록 파일 다시 읽기 (사냥이 끝날 때마다 메인 창이 부름)
        public void Reload(bool fromFile)
        {
            if (fromFile) all = HuntFile.Load(path);
            DateTime now = DateTime.Now, from, to = DateTime.MaxValue;
            if (period == 0) from = now.Date;
            else if (period == 1) from = PeriodStats.WeekStart(now);
            else from = DateTime.MinValue;
            ps = PeriodStats.Compute(all, from, to);
            for (int i = 0; i < 3; i++) { periodBtns[i].Primary = i == period; periodBtns[i].Invalidate(); }

            records.BeginUpdate();
            records.Items.Clear();
            foreach (HuntRecord r in ps.Records)
            {
                string build = r.Build.Length > 0 ? r.Build : "—";
                if (r.Laps >= 0) build += " · " + r.Laps + "바퀴";
                var it = new ListViewItem(new string[] {
                    r.Start.ToString("MM/dd HH:mm"), HuntFile.Dur(r.Seconds), "+" + ExpOcr.Korean(r.Gain),
                    r.PerHour >= 0 ? ExpOcr.Korean(r.PerHour) : "-", build });
                it.Tag = r;
                if (r == ps.Best) it.ForeColor = Theme.Gold;
                records.Items.Add(it);
                if (r == selected) it.Selected = true;
            }
            records.Empty = ps.Records.Count == 0 ? "이 기간에는 기록이 없어요" : null;
            records.EndUpdate();
            records.FillLast();
            if (selected != null && !ps.Records.Contains(selected)) selected = null;
            FillDetail();
            Invalidate();
        }

        public void SnapPeriod(int p) { period = p; Reload(false); }

        public void SnapSelectFirst()
        {
            if (records.Items.Count > 0) records.Items[0].Selected = true;
        }

        void FillDetail()
        {
            detail.BeginUpdate();
            detail.Items.Clear();
            if (selected == null)
            {
                int n = 0;
                foreach (StageStat s in ps.Stages)
                {
                    n++;
                    var it = new ListViewItem(new string[] { n + ".  " + s.Key, s.Visits + "번", HuntFile.Dur(s.Seconds), "+" + ExpOcr.Korean(s.Gain), s.PerHour >= 0 ? ExpOcr.Korean(s.PerHour) : "-" });
                    if (n <= 3 && s.Seconds >= 30) it.ForeColor = Theme.Gold;
                    else if (s.Seconds < 30) it.ForeColor = Theme.Dim;
                    detail.Items.Add(it);
                }
                detail.Empty = ps.Records.Count == 0 ? "기록이 없어요" : "굴별 기록이 있는 사냥이 없어요\n(이번 버전부터 기록됩니다)";
            }
            else
            {
                foreach (StageStat s in selected.Stages)
                {
                    var it = new ListViewItem(new string[] { s.Key, s.Visits + "번", HuntFile.Dur(s.Seconds), "+" + ExpOcr.Korean(s.Gain), s.PerHour >= 0 ? ExpOcr.Korean(s.PerHour) : "-" });
                    if (s.Stage < 0) it.ForeColor = Theme.Dim;
                    detail.Items.Add(it);
                }
                if (selected.LapList.Count > 0)
                {
                    detail.Items.Add(new ListViewItem(new string[] { "── 바퀴별 ──", "", "", "", "" }) { ForeColor = Theme.Hex(0x38D6FF) });
                    foreach (LapRow l in selected.LapList)
                    {
                        var it = new ListViewItem(new string[] { l.No + "바퀴" + (l.Note.Length > 0 ? " (" + l.Note + ")" : ""), "", HuntFile.Dur(l.Seconds), "+" + ExpOcr.Korean(l.Gain), l.PerHour >= 0 ? ExpOcr.Korean(l.PerHour) : "-" });
                        if (l.Note.Length > 0) it.ForeColor = Theme.Dim;
                        detail.Items.Add(it);
                    }
                }
                detail.Empty = "이 기록에는 굴별 기록이 없어요\n(이전 버전 기록)";
            }
            detail.EndUpdate();
            detail.FillLast();
            rankBtn.Visible = selected != null;
            Invalidate(Sc(520, 190, 460, 34));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < Theme.S(52))
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            using (var b = Theme.Grad(new RectangleF(0, 0, ClientSize.Width, Theme.S(200)), Theme.A(Theme.Hex(0x3DDC97), 14), Theme.A(Theme.Hex(0x3DDC97), 0), 90f))
                g.FillRectangle(b, 0, 0, ClientSize.Width, Theme.S(200));
            RectangleF bar = Sc(20, 18, 4, 20);
            using (var b = Theme.Grad(bar, Theme.Hex(0x3DDC97), Theme.Hex(0x38D6FF), 90f)) Theme.FillRound(g, bar, Theme.S(2), b);
            Theme.DrawText(g, "사냥 통계", Theme.F(14f, FontStyle.Bold), Theme.Text, Sc(32, 10, 200, 36), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, "사냥기록.txt 기준 · 굴별·바퀴별은 이번 버전부터 기록", Theme.F(8.5f, FontStyle.Regular), Theme.Dim, Sc(150, 10, 500, 36), StringAlignment.Near, StringAlignment.Center);

            // ── 요약 칸 5개 ──
            string bestSub = ps.Best != null ? ps.Best.Start.ToString("MM/dd HH:mm") + " · " + HuntFile.Dur(ps.Best.Seconds) : "5분 이상 사냥 기준";
            string[,] tiles = {
                { "사냥 횟수", ps.Count + "번", ps.Broken > 0 ? "계산 오류 기록 " + ps.Broken + "건 제외" : "" },
                { "총 사냥 시간", HuntFile.Dur(ps.Seconds), "" },
                { "총 획득", ps.Count > 0 ? "+" + ExpOcr.Korean(ps.Gain) : "—", "" },
                { "평균 시간당", ps.AvgPerHour >= 0 ? ExpOcr.Korean(ps.AvgPerHour) : "—", "총 획득 ÷ 총 시간" },
                { "최고 시간당", ps.BestPerHour >= 0 ? ExpOcr.Korean(ps.BestPerHour) : "—", bestSub },
            };
            for (int i = 0; i < 5; i++)
            {
                RectangleF r = Sc(20 + i * 190, 106, 180, 76);
                using (var b = new SolidBrush(Theme.Panel)) Theme.FillRound(g, r, Theme.S(12), b);
                using (var p = new Pen(i == 4 ? Theme.A(Theme.Gold, 120) : Theme.Border, 1f)) Theme.StrokeRound(g, r, Theme.S(12), p);
                Theme.DrawText(g, tiles[i, 0], Theme.F(8.5f, FontStyle.Regular), Theme.Dim, new RectangleF(r.X + Theme.S(12), r.Y + Theme.S(6), r.Width - Theme.S(16), Theme.S(20)), StringAlignment.Near, StringAlignment.Center);
                Color vc = i == 4 ? Theme.Gold : i >= 2 ? Theme.Hex(0x3DDC97) : Theme.Text;
                Theme.DrawText(g, tiles[i, 1], Theme.F(13f, FontStyle.Bold), vc, new RectangleF(r.X + Theme.S(12), r.Y + Theme.S(24), r.Width - Theme.S(16), Theme.S(28)), StringAlignment.Near, StringAlignment.Center);
                if (tiles[i, 2].Length > 0)
                    Theme.DrawText(g, tiles[i, 2], Theme.F(7.5f, FontStyle.Regular), Theme.Dim, new RectangleF(r.X + Theme.S(12), r.Y + Theme.S(52), r.Width - Theme.S(16), Theme.S(18)), StringAlignment.Near, StringAlignment.Center);
            }

            string[] pn = { "오늘", "이번 주", "전체" };
            Theme.DrawText(g, "사냥 기록 (" + pn[period] + ")", Theme.F(10f, FontStyle.Bold), Theme.Text, Sc(22, 194, 300, 28), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, "누르면 굴별·바퀴별 상세", Theme.F(8f, FontStyle.Regular), Theme.Dim, Sc(220, 194, 300, 28), StringAlignment.Far, StringAlignment.Center);
            string rt = selected == null ? "굴별 효율 순위 (" + pn[period] + ", 시간당 높은 순)" : selected.Start.ToString("MM/dd HH:mm") + " 기록 · 굴별 / 바퀴별";
            Theme.DrawText(g, rt, Theme.F(10f, FontStyle.Bold), Theme.Text, Sc(536, 194, 300, 28), StringAlignment.Near, StringAlignment.Center);

            using (var p = new Pen(Theme.Border, 1f)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    // 어두운 표 (머리글까지 직접 그림)
    class DarkList : ListView
    {
        public string Empty;

        public DarkList()
        {
            View = View.Details;
            FullRowSelect = true;
            MultiSelect = false;
            HideSelection = false;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.F(9f, FontStyle.Regular);
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.S(26)) }; // 줄 높이
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { SetWindowTheme(Handle, "DarkMode_Explorer", null); } catch { } // 어두운 스크롤바
            FillLast();
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string app, string id);

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var b = new SolidBrush(Theme.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.F(8.5f, FontStyle.Bold), Rectangle.Inflate(e.Bounds, -Theme.S(6), 0), Theme.Dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        // 마지막 칸을 오른쪽 끝까지 늘려 머리글 빈 곳(흰색)이 안 보이게
        public void FillLast()
        {
            if (Columns.Count == 0 || !IsHandleCreated) return;
            int used = 0;
            for (int i = 0; i < Columns.Count - 1; i++) used += Columns[i].Width;
            int w = ClientSize.Width - used - 2;
            if (w > 20 && Columns[Columns.Count - 1].Width != w) Columns[Columns.Count - 1].Width = w;
        }

        protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); FillLast(); }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            bool sel = e.Item.Selected;
            Color bg = sel ? Theme.Mix(Theme.Panel, Theme.Gold, 0.18f) : (e.ItemIndex % 2 == 1 ? Theme.Mix(Theme.Panel, Color.White, 0.025f) : Theme.Panel);
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            Color fg = e.Item.ForeColor == Color.Empty || e.Item.ForeColor == ForeColor ? Theme.Text : e.Item.ForeColor;
            if (e.ColumnIndex > 0 && fg == Theme.Text) fg = Theme.Mix(Theme.Text, Theme.Dim, 0.25f);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, e.ColumnIndex == 0 ? Theme.F(9f, FontStyle.Bold) : Font, Rectangle.Inflate(e.Bounds, -Theme.S(6), 0), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && Items.Count == 0 && !string.IsNullOrEmpty(Empty)) // WM_PAINT 후 빈 안내
                using (Graphics g = CreateGraphics())
                    TextRenderer.DrawText(g, Empty, Theme.F(9f, FontStyle.Regular), new Rectangle(0, Theme.S(30), Width, Height - Theme.S(30)), Theme.Dim,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }
}
