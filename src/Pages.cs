using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BuildAlimi
{
    // ───────── 한 줄 스위치: 왼쪽 이름(+작은 설명), 오른쪽 끝 스위치. 줄 어디를 눌러도 켜고 꺼짐 ─────────
    class RowSwitch : ToggleSwitch
    {
        public string Sub = "";   // 이름 아래 설명
        public string Note = "";  // 이름 오른쪽 설명
        string mid = "";          // 크기 [−] 100% [+] 의 가운데 숫자
        public string Mid { get { return mid; } set { if (mid == value) return; mid = value; Invalidate(); } }
        public void SetSub(string s) { if (Sub == s) return; Sub = s; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            float h = Theme.S(20), w = Theme.S(36), x = Width - w - Theme.S(3);
            RectangleF tr = new RectangleF(x, (Height - h) / 2, w, h);
            if (Checked) using (var b = Theme.Grad(tr, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, tr, h / 2, b);
            else using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, tr, h / 2, b);
            float kd = h - Theme.S(6);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, Checked ? tr.Right - kd - Theme.S(3) : tr.X + Theme.S(3), tr.Y + Theme.S(3), kd, kd);

            Color c = Checked || hover ? Theme.Text : Theme.Dim;
            if (Sub.Length > 0)
            {
                Theme.DrawText(g, Text, Theme.F(10.5f, FontStyle.Bold), c, new RectangleF(0, Height / 2f - Theme.S(23), Theme.S(260), Theme.S(24)), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawText(g, Sub, Theme.F(8.5f, FontStyle.Regular), Theme.Dim, new RectangleF(0, Height / 2f + Theme.S(1), Theme.S(250), Theme.S(20)), StringAlignment.Near, StringAlignment.Center);
            }
            else
            {
                Font f = Theme.F(9.5f, FontStyle.Regular);
                Theme.DrawText(g, Text, f, c, new RectangleF(0, 0, x, Height), StringAlignment.Near, StringAlignment.Center);
                if (Note.Length > 0)
                {
                    float tw = g.MeasureString(Text, f).Width + Theme.S(6);
                    Theme.DrawText(g, Note, Theme.F(8.5f, FontStyle.Regular), Theme.Dim, new RectangleF(tw, 0, x - tw, Height), StringAlignment.Near, StringAlignment.Center);
                }
            }
            if (mid.Length > 0) Theme.DrawText(g, mid, Theme.F(9f, FontStyle.Bold), Theme.Text, new RectangleF(Width - Theme.S(144), 0, Theme.S(62), Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    // ───────── 누르면 ✓ 가 붙는 버튼 ─────────
    class CheckButton : ToggleSwitch
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Theme.S(9);
            using (var b = new SolidBrush(hover ? Theme.Mix(Theme.Panel2, Color.White, 0.06f) : Theme.Panel2)) Theme.FillRound(g, r, rad, b);
            using (var p = new Pen(Checked ? Theme.A(Theme.Gold, 190) : hover ? Theme.A(Theme.Gold, 110) : Theme.Border, 1f)) Theme.StrokeRound(g, r, rad, p);
            Font f = Theme.F(9f, FontStyle.Bold);
            float d = Theme.S(10), gap = Theme.S(7), tw = g.MeasureString(Text, f, 9999, StringFormat.GenericTypographic).Width, x = (Width - tw - gap - d) / 2;
            Theme.DrawText(g, Text, f, Checked || hover ? Theme.Text : Theme.Dim, new RectangleF(0, 0, Width - gap - d, Height), StringAlignment.Center, StringAlignment.Center);
            x += tw + gap; float y = (Height - d) / 2;
            using (var p = new Pen(Checked ? Theme.Gold : Theme.Border, Theme.S(1.9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(x, y + d * 0.52f), new PointF(x + d * 0.36f, y + d * 0.88f), new PointF(x + d, y + d * 0.14f) });
        }
    }

    // ── 출력창 화면 · 알림 화면 (켜고 끄는 것은 한 줄씩, 오른쪽엔 미리보기) ──
    partial class MainForm
    {
        const int RowW = 434; // 왼쪽 카드 안 한 줄 너비
        static readonly Rectangle OList = new Rectangle(CX, 104, 470, 544);
        static readonly Rectangle OPrev = new Rectangle(CX + 482, 104, CR - CX - 482, 230);
        static readonly Rectangle OLook = new Rectangle(CX + 482, 346, CR - CX - 482, 158);
        static readonly Rectangle OWin = new Rectangle(CX + 482, 516, CR - CX - 482, 132);
        static readonly Rectangle VCard = new Rectangle(CX, 104, 470, 116);
        static readonly Rectangle MCard = new Rectangle(CX, 232, 470, 416);
        static readonly Rectangle VPrev = new Rectangle(CX + 482, 104, CR - CX - 482, 400);
        static readonly Rectangle VNow = new Rectangle(CX + 482, 516, CR - CX - 482, 132);

        readonly RowSwitch tShow = new RowSwitch { Text = "빌드 안내", Sub = "끄면 시계 · 처치 수 · 굴 그림 · 펫도 숨어요" };
        readonly RowSwitch tClock = new RowSwitch { Text = "시계", Sub = "빌드 안내 위에 붙어요" };
        readonly RowSwitch tExp2 = new RowSwitch { Text = "사냥 기록", Sub = "획득 경험치 · 시간당" };
        readonly RowSwitch tKill = new RowSwitch { Text = "균열 처치 수", Sub = "균열 빌드에서만 나와요" };
        readonly RowSwitch tPicShow = new RowSwitch { Text = "굴 그림", Sub = "제단·균열·갯바위 지도 출처: 옛바도구" };
        readonly RowSwitch tSkill = new RowSwitch { Text = "스킬 범위 칸", Sub = "내 캐릭 둘레 칸" };
        readonly RowSwitch tTodo = new RowSwitch { Text = "숙제 체크", Sub = "추가 · 수정은 숙제 창에서 바로" };
        readonly RowSwitch tPet = new RowSwitch { Text = "출력창 펫", Sub = PetSub };
        const string PetSub = "내 캐릭이 같이 놀아요", PetNone = "[펫] 폴더에 그림을 넣으면 나와요";
        readonly CheckButton tNext = new CheckButton { Text = "다음 굴" };
        readonly RowSwitch tLock = new RowSwitch { Text = "제자리에 고정 (마우스 통과)" }, tCapture = new RowSwitch { Text = "캡처 · 녹화에 나오기" };
        readonly FxButton skillBtn = new FxButton();
        readonly ContextMenuStrip skillMenu = new ContextMenuStrip();
        ToolStripControlHost skillPctHost;

        void BuildOutPage()
        {
            RowSwitch[] rows = { tShow, tClock, tExp2, tKill, tPicShow, tSkill, tTodo, tPet };
            Put(tNext, POut, OList.Right - 190, RowY(0) + 15, 118, 30);
            picBtn.Text = "위치 · 크기 ▾"; picBtn.Click += delegate { ShowPicMenu(); };
            Put(picBtn, POut, OList.Right - 190, RowY(4) + 15, 118, 30);
            skillBtn.Text = "스킬 · 크기 ▾"; skillBtn.Click += delegate { ShowSkillMenu(); };
            Put(skillBtn, POut, OList.Right - 190, RowY(5) + 15, 118, 30);
            for (int i = 0; i < rows.Length; i++) Put(rows[i], POut, OList.X + 20, RowY(i), RowW, 59);
            MakeRoom(tShow, tNext); MakeRoom(tPicShow, picBtn); MakeRoom(tSkill, skillBtn);

            tShow.CheckedChanged += delegate { overlay.Visible = tShow.Checked; PrevChanged(); SaveSettings(); };
            tNext.CheckedChanged += delegate { overlay.ShowNext = tNext.Checked; overlay.Render(); SyncExp(); SaveSettings(); };
            tClock.CheckedChanged += delegate { UpdateClock(); PrevChanged(); SaveSettings(); };
            // 사냥 기록 창은 [사냥 기록] 화면에도 스위치가 있음: 둘이 같이 움직임
            tExp2.CheckedChanged += delegate { tExpShow.Checked = tExp2.Checked; };
            tExpShow.CheckedChanged += delegate { tExp2.Checked = tExpShow.Checked; };
            tKill.CheckedChanged += delegate { UpdateKills(); SaveSettings(); };
            tPicShow.CheckedChanged += delegate { picShow = tPicShow.Checked; UpdatePic(); SaveSettings(); };
            tSkill.CheckedChanged += delegate { skillShow = tSkill.Checked; UpdateSkill(); SaveSettings(); };
            tTodo.CheckedChanged += delegate { todoShow = tTodo.Checked; UpdateTodo(); SaveSettings(); };
            tPet.CheckedChanged += delegate { petShow = tPet.Checked; UpdatePet(); PrevChanged(); SaveSettings(); };

            foreach (ContextMenuStrip m in new[] { picMenu, skillMenu })
            {
                m.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
                m.ShowImageMargin = false;
                m.ShowCheckMargin = true;
                m.Font = Theme.F(9.5f, FontStyle.Bold);
            }
            skillPct.Text = "칸 크기"; skillPct.BackColor = Theme.Panel2; skillPct.Size = new Size(Theme.S(250), Theme.S(30));
            skillPct.ValueChanged += delegate
            {
                if (Math.Abs(skillGrid.Pct - skillPct.Value) < 0.5) return;
                skillGrid.Pct = skillPct.Value; skillPanel.Pct = skillGrid.Pct;
                skillGrid.Place(); skillPanel.Render(); DelaySave();
            };
            skillPctHost = new ToolStripControlHost(skillPct) { AutoSize = false, Size = skillPct.Size, BackColor = Theme.Panel2 };

            int lx = OLook.X + 16, bw = (OLook.Width - 32 - 16) / 3;
            fontBtn.Text = "글꼴 · 크기";
            Put(fontBtn, POut, lx, OLook.Y + 48, bw, 36);
            colorBtn.Text = "글자 색"; colorBtn.HasSwatch = true;
            Put(colorBtn, POut, lx + bw + 8, OLook.Y + 48, bw, 36);
            bgBtn.Text = "배경 색"; bgBtn.HasSwatch = true;
            Put(bgBtn, POut, lx + (bw + 8) * 2, OLook.Y + 48, bw, 36);
            slider.Text = "글자 뒤 어둡게";
            slider.ValueChanged += delegate { overlay.BgAlpha = slider.Value; overlay.Render(); SyncExp(); DelaySave(); };
            Put(slider, POut, lx + 2, OLook.Y + 102, OLook.Width - 34, 30);

            tLock.CheckedChanged += delegate { overlay.Locked = tLock.Checked; SyncExp(); SaveSettings(); };
            tCapture.CheckedChanged += delegate { overlay.CaptureVisible = tCapture.Checked; SyncExp(); SaveSettings(); Invalidate(false); };
            Put(tLock, POut, OWin.X + 18, OWin.Y + 46, OWin.Width - 34, 34);
            Put(tCapture, POut, OWin.X + 18, OWin.Y + 84, OWin.Width - 34, 34);
        }

        // 줄에서 버튼이 놓일 자리를 비움 (겹치면 버튼이 가려짐)
        static void MakeRoom(Control row, params Control[] btns)
        {
            var r = new Region(new Rectangle(Point.Empty, row.Size));
            foreach (Control b in btns) r.Exclude(new Rectangle(b.Left - row.Left, b.Top - row.Top, b.Width, b.Height));
            row.Region = r;
        }

        static int RowY(int i) { return OList.Y + 49 + i * 61; }

        void PrevChanged() { if (page == POut) Invalidate(Sc(OPrev)); }

        void ShowSkillMenu()
        {
            skillMenu.Items.Clear();
            Padding pd = new Padding(0, Theme.S(3), 0, Theme.S(3));
            foreach (SkillDef s in SkillRange.All)
            {
                string n = s.Name; bool on = skillPanel.On.Contains(n);
                var it = new ToolStripMenuItem(n) { Checked = on, ForeColor = on ? Theme.Gold : Theme.Text, Padding = pd };
                it.Click += delegate
                {
                    if (!skillPanel.On.Remove(n)) skillPanel.On.Add(n);
                    skillPanel.Render(); skillGrid.Render(); SaveSettings();
                };
                skillMenu.Items.Add(it);
            }
            skillMenu.Items.Add(new ToolStripSeparator());
            skillMenu.Items.Add(skillPctHost);
            skillMenu.Items.Add(new ToolStripMenuItem("선 · 색 채우기와 위치는 게임 위 스킬 창에서") { Enabled = false, Padding = pd });
            skillMenu.Show(skillBtn, new Point(0, skillBtn.Height + Theme.S(4)));
        }

        void PaintOutPage(Graphics g)
        {
            PaintHeader(g, "출력창", "게임 화면 위에 띄우는 것들을 켜고 끄고 꾸며요");
            PaintCard(g, OList, "게임 화면에 띄우는 것", "켜기 · 끄기는 전부 여기서");
            using (var p = new Pen(Theme.Border, 1f))
                for (int i = 1; i < 8; i++) g.DrawLine(p, Theme.S(OList.X + 18), Theme.S(RowY(i) - 1), Theme.S(OList.Right - 18), Theme.S(RowY(i) - 1));
            PaintCard(g, OPrev, "미리보기", "바꾸면 바로 보여요");
            PaintOutPreview(g, Sc(OPrev.X + 16, OPrev.Y + 46, OPrev.Width - 32, 168));
            PaintCard(g, OLook, "모양 (모든 창 공통)", null);
            PaintCard(g, OWin, "창 다루기", null);
        }

        void PaintVoicePage(Graphics g)
        {
            PaintHeader(g, "알림", "굴이 바뀔 때 · 스킬이 끝날 때 알려 주는 방법");
            PaintCard(g, VCard, "굴 안내 음성", null);
            PaintMagiCard(g);
            PaintCard(g, VPrev, "게임에서 이렇게 보여요", null);
            PaintAlarmPreview(g, Sc(VPrev.X + 16, VPrev.Y + 46, VPrev.Width - 32, 338));
            PaintMagiNow(g);
        }

        // ── 미리보기: 실제 창과 같은 그리기 코드로 그린 그림을 게임 바탕 위에 ──
        Image exCave;
        OverlayForm demoOv; ClockForm demoClock; MagiForm[] demoMagi;

        class Piece { public Bitmap B; public Rectangle Src; public float X, Y; } // X, Y = Src 왼쪽 위가 놓일 곳

        static void AddPiece(List<Piece> to, Bitmap b, float x, float y)
        {
            if (b == null) return;
            Rectangle s = Solid(b);
            if (s.IsEmpty) { b.Dispose(); return; }
            to.Add(new Piece { B = b, Src = s, X = x + s.X, Y = y + s.Y });
        }

        // 그림에서 비어 있지 않은 부분
        internal static Rectangle Solid(Bitmap b)
        {
            int w = b.Width, h = b.Height, x0 = w, y0 = h, x1 = -1, y1 = -1;
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new int[w * h];
            try { Marshal.Copy(d.Scan0, px, 0, px.Length); } finally { b.UnlockBits(d); }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if ((px[y * w + x] >> 24 & 255) > 24) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; y1 = y; }
            return x1 < 0 ? Rectangle.Empty : Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }

        // 바탕을 깔고, 조각들을 한 덩어리로 가운데에 (넘치면 줄여서)
        void PaintPieces(Graphics g, Rectangle r, List<Piece> ps, string empty, int top)
        {
            GraphicsState st = g.Save();
            using (GraphicsPath clip = Theme.Round(r, Theme.S(10))) g.SetClip(clip, CombineMode.Intersect);
            if (exCave == null) exCave = LoadRes("ex_cave.jpg");
            if (exCave != null)
            {
                float z = Math.Max(r.Width / (float)exCave.Width, r.Height / (float)exCave.Height);
                g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(exCave, r, new RectangleF(0, 0, r.Width / z, r.Height / z), GraphicsUnit.Pixel);
            }
            else g.Clear(Theme.Hex(0x3A2A1E));
            if (ps.Count > 0)
            {
                RectangleF u = RectangleF.Empty;
                foreach (Piece p in ps) { var q = new RectangleF(p.X, p.Y, p.Src.Width, p.Src.Height); u = u.IsEmpty ? q : RectangleF.Union(u, q); }
                float pad = Theme.S(12), s = Math.Min(1f, Math.Min((r.Width - pad * 2) / u.Width, (r.Height - top - pad * 2) / u.Height));
                float ox = r.X + (r.Width - u.Width * s) / 2 - u.X * s, oy = r.Y + top + (r.Height - top - u.Height * s) / 2 - u.Y * s;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                foreach (Piece p in ps)
                {
                    if (s == 1f) g.DrawImage(p.B, new Rectangle((int)Math.Round(ox + p.X), (int)Math.Round(oy + p.Y), p.Src.Width, p.Src.Height), p.Src, GraphicsUnit.Pixel);
                    else g.DrawImage(p.B, new RectangleF(ox + p.X * s, oy + p.Y * s, p.Src.Width * s, p.Src.Height * s), p.Src, GraphicsUnit.Pixel);
                    p.B.Dispose();
                }
            }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(b, r);
                Theme.DrawText(g, empty, Theme.F(9.5f, FontStyle.Bold), Theme.Text, r, StringAlignment.Center, StringAlignment.Center);
            }
            g.Restore(st);
            using (var p = new Pen(Theme.Border, 1f)) Theme.StrokeRound(g, r, Theme.S(10), p);
        }

        void PaintOutPreview(Graphics g, Rectangle r)
        {
            var ps = new List<Piece>();
            if (tShow.Checked)
            {
                if (demoOv == null) { demoOv = new OverlayForm(); demoOv.Locked = true; demoClock = new ClockForm(); }
                // 고른 빌드가 있으면 그 빌드로, 없으면 첫 빌드로
                BuildDef d = curBuild ?? (BuildData.Grounds.Count > 0 && BuildData.Grounds[0].Builds.Count > 0 ? BuildData.Grounds[0].Builds[0] : null);
                int stage = d == null ? -1 : d.Has(shownStage) ? shownStage : d.Has(6) ? 6 : d.Min;
                demoOv.Def = d; demoOv.Stage = stage; demoOv.Mode = OverlayForm.ModeShow; demoOv.ShowNext = tNext.Checked;
                foreach (OverlayForm f in new[] { demoOv, demoClock }) { f.MainFont = overlay.MainFont; f.TextColor = overlay.TextColor; f.BgColor = overlay.BgColor; f.BgAlpha = overlay.BgAlpha; }
                demoOv.Width = overlay.Width;
                AddPiece(ps, demoOv.Shot(), 0, 0);
                if (tClock.Checked) { Bitmap c = demoClock.Shot(); if (c != null) AddPiece(ps, c, 0, -c.Height - Theme.S(4)); }
                Bitmap face = tPet.Checked ? pet.FaceCopy() : null;
                if (face != null) { Rectangle s = Solid(face); AddPiece(ps, face, overlay.Width - s.Right - Theme.S(14), -s.Bottom); }
            }
            PaintPieces(g, r, ps, "빌드 안내가 꺼져 있어요", 0);
        }

        void PaintAlarmPreview(Graphics g, Rectangle r)
        {
            if (demoMagi == null)
                demoMagi = new[] { new MagiForm(true) { Value = 50 }, new MagiForm(true) { IsPar = true, Value = 30 }, new MagiForm(true) { IsParty = true, Value = 62 }, new MagiForm(true) { IsPar = true, IsParty = true, Value = 21 },
                                   new MagiForm(false) { Value = 10 }, new MagiForm(false) { IsPar = true, Value = 8 } };
            bool m = cMagi.Checked, p = cPar.Checked;
            bool[] on = { m && tMagiBar.Checked, p && tMagiBar.Checked, m && tMagiParty.Checked, p && tMagiParty.Checked, m && tMagiNum.Checked, p && tMagiNum.Checked };
            var ps = new List<Piece>();
            // (0, 0) = 내 캐릭 발밑. 자리 계산은 게임에서와 같음 (MagiSpot)
            Bitmap face = pet.FaceCopy();
            if (face != null) { Rectangle s = Solid(face); AddPiece(ps, face, -(s.X + s.Width / 2f), 14 - s.Bottom); }
            int row = 0; bool any = false;
            for (int i = 0; i < demoMagi.Length; i++)
            {
                if (!on[i]) continue;
                MagiForm f = demoMagi[i]; any = true;
                f.MainFont = overlay.MainFont; f.SetZoom(f.IsBar ? magiBarZoom : magiNumZoom);
                Point at = MagiSpot(0, 0, CamModel.Step1920, f.IsBar, f.Hold, !f.IsBar && f.IsPar ? f.FullSize.Width * 0.78 : 0);
                if (f.IsBar) at.Y += (int)(row++ * f.Hold.Y * 1.25f);
                AddPiece(ps, f.Shot(), at.X, at.Y);
            }
            string say = !m && !p ? "알릴 스킬을 골라 주세요" : tMagiVoice.Checked ? "♪  \"" + (m ? "마기지체 " : "파력무참 ") + magi.AlertSec + "초\"" : any ? null : "화면에 켜 둔 알림이 없어요";
            PaintPieces(g, r, ps, "", say != null && any ? Theme.S(34) : 0);
            if (say == null) return;
            Font sf = Theme.F(9f, FontStyle.Bold);
            var chip = new RectangleF(r.X + Theme.S(10), r.Y + Theme.S(10), g.MeasureString(say, sf).Width + Theme.S(20), Theme.S(26));
            using (var b = new SolidBrush(Color.FromArgb(190, 14, 15, 21))) Theme.FillRound(g, chip, chip.Height / 2, b);
            Theme.DrawText(g, say, sf, Theme.Gold, chip, StringAlignment.Center, StringAlignment.Center);
        }

        void PaintMagiNow(Graphics g)
        {
            bool picked = cMagi.Checked || cPar.Checked;
            PaintCard(g, VNow, "지금 읽는 중", magiOn ? magiState : picked ? "꺼짐" : "알릴 스킬을 골라 주세요");
            DateTime now = DateTime.Now;
            int a = magiOn ? magi.Now(now) : -1, b = magiOn ? par.Now(now) : -1, c = magiOn && tMagiParty.Checked ? magiMate.Now(now) : -1, d = magiOn && tMagiParty.Checked ? parMate.Now(now) : -1;
            string[] n = { "마기지체", "파력무참", "파티원" };
            string[] v = { a >= 0 ? a + "초" : "–", b >= 0 ? b + "초" : "–", c >= 0 && d >= 0 ? c + " · " + d : c >= 0 ? "마기 " + c : d >= 0 ? "파력 " + d : "–" };
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = Sc(VNow.X + 16 + i * 118, VNow.Y + 50, 110, 64);
                using (var br = new SolidBrush(Theme.Panel2)) Theme.FillRound(g, r, Theme.S(9), br);
                Theme.DrawText(g, n[i], Theme.F(8.5f, FontStyle.Regular), Theme.Dim, new RectangleF(r.X, r.Y + Theme.S(7), r.Width, Theme.S(20)), StringAlignment.Center, StringAlignment.Center);
                Theme.DrawText(g, v[i], Theme.F(11.5f, FontStyle.Bold), v[i] == "–" ? Theme.Dim : Theme.Good, new RectangleF(r.X, r.Y + Theme.S(28), r.Width, Theme.S(28)), StringAlignment.Center, StringAlignment.Center);
            }
        }
    }
}
