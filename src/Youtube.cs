using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace BuildAlimi
{
    // ── 유튜브 재생 목록 ──
    class YtItem
    {
        public string Id = "", Title = "";
        public int Seconds;
        public bool Video;   // true = 영상 창, false = 소리만
    }

    static class YtStore
    {
        public const string FileName = "유튜브목록.txt";
        static string PathOf { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName); } }

        // 한 줄 = 영상ID <탭> 영상(1)/소리만(0) <탭> 길이(초) <탭> 제목
        public static List<YtItem> Load()
        {
            var l = new List<YtItem>();
            try
            {
                if (!File.Exists(PathOf)) return l;
                foreach (string line in File.ReadAllLines(PathOf, Encoding.UTF8))
                {
                    string[] a = line.Split('\t');
                    if (a.Length < 1 || !IsId(a[0].Trim())) continue;
                    var it = new YtItem { Id = a[0].Trim() };
                    if (a.Length > 1) it.Video = a[1].Trim() == "1";
                    if (a.Length > 2) int.TryParse(a[2].Trim(), out it.Seconds);
                    if (a.Length > 3) it.Title = a[3];
                    l.Add(it);
                }
            }
            catch { }
            return l;
        }

        public static void Save(List<YtItem> l)
        {
            try
            {
                var sb = new StringBuilder();
                foreach (YtItem it in l)
                    sb.Append(it.Id).Append('\t').Append(it.Video ? "1" : "0").Append('\t').Append(it.Seconds).Append('\t')
                      .Append((it.Title ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')).Append("\r\n");
                File.WriteAllText(PathOf, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        public static bool IsId(string s) { return s != null && Regex.IsMatch(s, "^[A-Za-z0-9_-]{11}$"); }

        // 붙여 넣은 글에서 영상 ID 뽑기 (여러 줄·여러 링크 가능)
        public static List<string> ParseIds(string text)
        {
            var ids = new List<string>();
            foreach (Match m in Regex.Matches(text ?? "",
                @"(?:youtu\.be/|[?&]v=|/shorts/|/embed/|/live/|/v/)([A-Za-z0-9_-]{11})(?![A-Za-z0-9_-])"))
                if (!ids.Contains(m.Groups[1].Value)) ids.Add(m.Groups[1].Value);
            if (ids.Count == 0)
                foreach (string w in (text ?? "").Split(new[] { ' ', '\r', '\n', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries))
                    if (IsId(w) && !ids.Contains(w)) ids.Add(w);
            return ids;
        }

        public static string Time(double sec)
        {
            if (sec <= 0 || double.IsNaN(sec)) return "-:--";
            int s = (int)sec;
            return s >= 3600 ? (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00") : (s / 60) + ":" + (s % 60).ToString("00");
        }

        // 제목 (유튜브 oEmbed) — 다른 스레드에서 부름
        public static string FetchTitle(string id)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                using (var wc = new WebClient { Encoding = Encoding.UTF8 })
                {
                    string j = wc.DownloadString("https://www.youtube.com/oembed?format=json&url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3D" + id);
                    Match m = Regex.Match(j, "\"title\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (m.Success) return Regex.Unescape(m.Groups[1].Value);
                }
            }
            catch { }
            return null;
        }

        public static string ThumbPath(string id) { return Path.Combine(YtEmbed.Folder, "썸네일", id + ".jpg"); }

        public static bool FetchThumb(string id)
        {
            try
            {
                string p = ThumbPath(id);
                if (File.Exists(p)) return true;
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                using (var wc = new WebClient()) wc.DownloadFile("https://i.ytimg.com/vi/" + id + "/mqdefault.jpg", p);
                return true;
            }
            catch { return false; }
        }
    }

    // ── 목록 칸: ≡ 끌어서 순서 / 썸네일 / 제목·길이 / [소리만]·[영상 창] / ✕ / 두 번 눌러 재생 ──
    class YtListBox : FxControl
    {
        public List<YtItem> Items = new List<YtItem>();
        public int Current = -1;
        public bool CurrentPlaying;
        public event Action<int> PlayItem, ToggleMode, RemoveItem;
        public event Action Reordered;
        int scroll, rowHover = -1, drag = -1;
        readonly Dictionary<string, Image> thumbs = new Dictionary<string, Image>();
        static int RowH { get { return Theme.S(58); } }

        public YtListBox() { BackColor = Theme.Panel; Cursor = Cursors.Default; }

        int MaxScroll { get { return Math.Max(0, Items.Count * RowH - Height); } }
        int RowAt(int y) { int i = (y + scroll) / RowH; return i >= 0 && i < Items.Count ? i : -1; }
        Rectangle Row(int i) { return new Rectangle(0, i * RowH - scroll, Width, RowH); }
        Rectangle Grip(int i) { Rectangle r = Row(i); return new Rectangle(r.X, r.Y, Theme.S(26), r.Height); }
        Rectangle Pill(int i) { Rectangle r = Row(i); return new Rectangle(r.Right - Theme.S(122), r.Y + (r.Height - Theme.S(24)) / 2, Theme.S(76), Theme.S(24)); }
        Rectangle Del(int i) { Rectangle r = Row(i); return new Rectangle(r.Right - Theme.S(38), r.Y + (r.Height - Theme.S(28)) / 2, Theme.S(28), Theme.S(28)); }

        public void ScrollTo(int i)
        {
            if (i < 0) return;
            Rectangle r = Row(i);
            if (r.Top < 0) scroll += r.Top; else if (r.Bottom > Height) scroll += r.Bottom - Height;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            Invalidate();
        }

        Image Thumb(string id)
        {
            Image im;
            if (thumbs.TryGetValue(id, out im)) return im;
            string p = YtStore.ThumbPath(id);
            if (!File.Exists(p)) return null;
            try { using (var b = new Bitmap(p)) im = new Bitmap(b); } catch { im = null; }
            thumbs[id] = im;
            return im;
        }

        public void ForgetThumb(string id) { thumbs.Remove(id); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Begin(e);
            if (Items.Count == 0)
            {
                Theme.DrawText(g, "위 칸에 유튜브 링크를 붙여 넣고 [+ 추가]를 누르세요", Theme.F(9.5f, FontStyle.Bold), Theme.Dim,
                    new RectangleF(0, 0, Width, Height * 0.45f), StringAlignment.Center, StringAlignment.Far);
                Theme.DrawText(g, "여러 개를 한 번에 붙여 넣어도 돼요 · 영상 페이지 주소, 공유 링크(youtu.be) 다 됨", Theme.F(8.5f, FontStyle.Regular), Theme.Dim,
                    new RectangleF(0, Height * 0.47f, Width, Theme.S(24)), StringAlignment.Center, StringAlignment.Near);
                return;
            }
            for (int i = 0; i < Items.Count; i++)
            {
                Rectangle r = Row(i);
                if (r.Bottom < 0 || r.Top > Height) continue;
                YtItem it = Items[i];
                bool cur = i == Current;
                RectangleF bg = new RectangleF(r.X + 1, r.Y + 2, r.Width - 3, r.Height - 4);
                if (cur) using (var b = Theme.Grad(bg, Theme.A(Theme.Gold, 40), Theme.A(Theme.Orange, 14), 0f)) Theme.FillRound(g, bg, Theme.S(10), b);
                else if (i == rowHover || i == drag) using (var b = new SolidBrush(Theme.Panel2)) Theme.FillRound(g, bg, Theme.S(10), b);
                if (cur) using (var p = new Pen(Theme.A(Theme.Gold, 150), 1.2f)) Theme.StrokeRound(g, bg, Theme.S(10), p);
                // ≡
                Theme.DrawText(g, "≡", Theme.F(12f, FontStyle.Bold), drag == i ? Theme.Gold : Theme.Dim, Grip(i), StringAlignment.Center, StringAlignment.Center);
                // 썸네일
                Rectangle th = new Rectangle(r.X + Theme.S(28), r.Y + Theme.S(8), Theme.S(74), Theme.S(42));
                Image im = Thumb(it.Id);
                using (var path = Theme.Round(th, Theme.S(6)))
                {
                    if (im != null) { Region old = g.Clip; g.SetClip(path, CombineMode.Intersect); g.DrawImage(im, th); g.Clip = old; }
                    else using (var b = new SolidBrush(Theme.Hex(0x22252F))) g.FillPath(b, path);
                }
                if (im == null) Theme.DrawText(g, "▶", Theme.F(11f, FontStyle.Bold), Theme.Bad, th, StringAlignment.Center, StringAlignment.Center);
                // 제목 · 길이
                float tx = th.Right + Theme.S(12), tw = Pill(i).Left - tx - Theme.S(8);
                Theme.DrawText(g, it.Title.Length > 0 ? it.Title : "제목 불러오는 중…  (" + it.Id + ")", Theme.F(9.5f, FontStyle.Bold), it.Title.Length > 0 ? Theme.Text : Theme.Dim,
                    new RectangleF(tx, r.Y + Theme.S(8), tw, Theme.S(22)), StringAlignment.Near, StringAlignment.Center);
                string sub = YtStore.Time(it.Seconds);
                if (cur) sub = (CurrentPlaying ? "♫ 재생 중" : "❚❚ 멈춤") + "   " + sub;
                Theme.DrawText(g, sub, Theme.F(8.5f, cur ? FontStyle.Bold : FontStyle.Regular), cur ? Theme.Gold : Theme.Dim,
                    new RectangleF(tx, r.Y + Theme.S(30), tw, Theme.S(20)), StringAlignment.Near, StringAlignment.Center);
                // [소리만] / [영상 창]
                Rectangle pr = Pill(i);
                Color pc = it.Video ? Theme.Hex(0x38D6FF) : Theme.Good;
                using (var b = new SolidBrush(Theme.A(pc, 34))) Theme.FillRound(g, pr, pr.Height / 2f, b);
                using (var p = new Pen(Theme.A(pc, 150), 1f)) Theme.StrokeRound(g, pr, pr.Height / 2f, p);
                Theme.DrawText(g, it.Video ? "▣ 영상 창" : "♪ 소리만", Theme.F(8.5f, FontStyle.Bold), pc, pr, StringAlignment.Center, StringAlignment.Center);
                // ✕
                Rectangle dr = Del(i);
                Theme.DrawText(g, "✕", Theme.F(10f, FontStyle.Bold), i == rowHover ? Theme.Bad : Theme.Dim, dr, StringAlignment.Center, StringAlignment.Center);
            }
            if (MaxScroll > 0)
            {
                float vh = Height * (float)Height / (Items.Count * RowH);
                float vy = (Height - vh) * scroll / MaxScroll;
                using (var b = new SolidBrush(Theme.A(Color.White, 40))) Theme.FillRound(g, new RectangleF(Width - Theme.S(5), vy, Theme.S(4), vh), Theme.S(2), b);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta / 120 * RowH));
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag >= 0)
            {
                int to = Math.Max(0, Math.Min(Items.Count - 1, (e.Y + scroll) / RowH));
                if (to != drag)
                {
                    YtItem it = Items[drag];
                    Items.RemoveAt(drag); Items.Insert(to, it);
                    if (Current == drag) Current = to;
                    else if (drag < Current && to >= Current) Current--;
                    else if (drag > Current && to <= Current) Current++;
                    drag = to;
                    Invalidate();
                }
                return;
            }
            int h = RowAt(e.Y);
            if (h != rowHover) { rowHover = h; Invalidate(); }
            Cursor = h >= 0 && (Grip(h).Contains(e.Location)) ? Cursors.SizeNS : h >= 0 && (Pill(h).Contains(e.Location) || Del(h).Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (drag < 0) { rowHover = -1; Invalidate(); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Y);
            if (i < 0) return;
            if (Grip(i).Contains(e.Location)) { drag = i; Capture = true; Invalidate(); return; }
            if (Pill(i).Contains(e.Location)) { if (ToggleMode != null) ToggleMode(i); return; }
            if (Del(i).Contains(e.Location)) { if (RemoveItem != null) RemoveItem(i); return; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag >= 0) { drag = -1; Capture = false; Invalidate(); if (Reordered != null) Reordered(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = RowAt(e.Y);
            if (i < 0 || Grip(i).Contains(e.Location) || Pill(i).Contains(e.Location) || Del(i).Contains(e.Location)) return;
            if (PlayItem != null) PlayItem(i);
        }
    }

    // ── 소리만 들을 때 출력창 위에 붙는 작은 재생 막대 (버튼 위에서만 눌림, 나머진 클릭 통과) ──
    class YtMiniForm : OverlayForm
    {
        public string Title = "";
        public bool Playing;
        public event Action<string> Clicked; // prev / toggle / next / video
        readonly System.Windows.Forms.Timer hoverTimer = new System.Windows.Forms.Timer { Interval = 80 };
        int hoverBtn = -1;

        public YtMiniForm()
        {
            Text = MainForm.AppTitle + " 미니 플레이어";
            ShowClock = false;
            MinimumSize = new Size(20, 10);
            locked = true;
            hoverTimer.Tick += delegate { CheckHover(); };
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) hoverTimer.Start(); else hoverTimer.Stop(); }

        Rectangle Btn(int i)
        {
            int b = Height - Theme.S(6);
            if (i < 3) return new Rectangle(Width - Theme.S(66) - (3 - i) * b - Theme.S(6), Theme.S(3), b, b);
            return new Rectangle(Width - Theme.S(66), Theme.S(3), Theme.S(62), b);
        }

        void CheckHover()
        {
            Point p = PointToClient(Cursor.Position);
            int h = -1;
            for (int i = 0; i < 4; i++) if (Btn(i).Contains(p)) h = i;
            int ex = Native.GetWindowLong(Handle, -20);
            int want = h >= 0 ? (ex & ~0x20) : (ex | 0x20);
            if (want != ex) Native.SetWindowLong(Handle, -20, want);
            if (h != hoverBtn) { hoverBtn = h; Render(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < 4; i++)
                if (Btn(i).Contains(e.Location) && Clicked != null) { Clicked(i == 0 ? "prev" : i == 1 ? "toggle" : i == 2 ? "next" : "video"); return; }
        }

        public void Place(Rectangle overlayRect)
        {
            int h = Theme.S(36);
            Bounds = new Rectangle(overlayRect.Left, overlayRect.Top - h - Theme.S(3), overlayRect.Width, h);
            Render();
        }

        protected override void RenderCore()
        {
            int W = Width, H = Height;
            if (W < 10 || H < 6) return;
            float u = Theme.Scale, w = W / u, h = H / u;
            FontFamily ff = MainFont.FontFamily;
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    g.ScaleTransform(u, u);
                    Deco.Plate(g, 3, 2, w - 6, h - 6);
                    float m = (h - 2) / 2;
                    Deco.Text(g, ff, "♪", 14, m + 6, 15, Playing ? Deco.Gold : Deco.Faded, 0);
                    float tx = 34, tw = Btn(0).Left / u - 6 - tx;
                    if (tw > 20) Deco.Text(g, ff, Deco.Cut(ff, Title.Length > 0 ? Title : "불러오는 중…", 13, tw), tx, m + 5, 13, Deco.Cream, 0);
                    for (int i = 0; i < 4; i++)
                    {
                        Rectangle r = Btn(i);
                        float c = (r.X + r.Width / 2f) / u;
                        Color col = i == hoverBtn ? Deco.Gold : i == 3 ? Deco.Label : Deco.Cream;
                        if (i == 3) { Deco.Text(g, ff, "영상 ▲", c, m + 4.5f, 12, col, 1); continue; }
                        using (var b = new SolidBrush(col))
                        {
                            if (i == 1 && Playing) { g.FillRectangle(b, c - 5, m - 6, 3.6f, 12); g.FillRectangle(b, c + 1.4f, m - 6, 3.6f, 12); }
                            else if (i == 1) g.FillPolygon(b, new[] { new PointF(c - 4, m - 6), new PointF(c + 6, m), new PointF(c - 4, m + 6) });
                            else
                            {
                                int d = i == 0 ? -1 : 1;
                                g.FillPolygon(b, new[] { new PointF(c - d * 6, m - 5), new PointF(c, m), new PointF(c - d * 6, m + 5) });
                                g.FillPolygon(b, new[] { new PointF(c, m - 5), new PointF(c + d * 6, m), new PointF(c, m + 5) });
                                g.FillRectangle(b, d > 0 ? c + 6 : c - 8, m - 5, 2, 10);
                            }
                        }
                    }
                }
                Finish(bmp);
            }
        }
    }

    // ── 메인 창: 유튜브 화면·재생 ──
    partial class MainForm
    {
        const string PYt = "유튜브";
        static readonly Rectangle YList = new Rectangle(CX, 104, 560, 544);
        static readonly Rectangle YNow = new Rectangle(CX + 572, 104, CR - CX - 572, 178);
        static readonly Rectangle YOpt = new Rectangle(CX + 572, 294, CR - CX - 572, 354);
        const int HotYtNext = 3, HotYtPrev = 4, HotYtPause = 5, HotYtVideo = 6;

        List<YtItem> ytItems = new List<YtItem>();
        readonly YtListBox ytList = new YtListBox();
        readonly TextBox ytLink = new TextBox();
        readonly FxButton ytAddBtn = new FxButton(), ytPrevBtn = new FxButton(), ytPlayBtn = new FxButton(), ytNextBtn = new FxButton(), ytStopBtn = new FxButton();
        readonly FxButton[] ytSizeBtns = { new FxButton(), new FxButton(), new FxButton() };
        readonly ToggleSwitch tYtNewVideo = new ToggleSwitch(), tYtShuffle = new ToggleSwitch(), tYtRepeat = new ToggleSwitch(), tYtClick = new ToggleSwitch();
        readonly FxSlider ytAlpha = new FxSlider { Minimum = 30, Maximum = 100, LabelWidth = 84 }, ytVol = new FxSlider { Minimum = 0, Maximum = 100, LabelWidth = 84 };
        readonly YtMiniForm ytMini = new YtMiniForm();
        YtVideoForm ytVideo;
        int ytCur = -1, ytSize = 1;
        double ytAt, ytDur;
        bool ytPlaying, ytFailedOnce;
        Rectangle ytBounds = Rectangle.Empty;
        readonly Random ytRnd = new Random();
        string ytStatus = "";

        void BuildYtUi()
        {
            ytLink.BorderStyle = BorderStyle.FixedSingle;
            ytLink.BackColor = Theme.Panel2;
            ytLink.ForeColor = Theme.Text;
            ytLink.Font = Theme.F(10f, FontStyle.Regular);
            ytLink.Multiline = false;
            ytLink.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; YtAddFromBox(); } };
            Put(ytLink, PYt, YList.X + 16, YList.Y + 52, YList.Width - 32 - 112, 28);
            ytLink.HandleCreated += delegate { Native.SendMessage(ytLink.Handle, 0x1501, (IntPtr)1, "유튜브 링크를 여기에 붙여 넣기 (Ctrl+V)"); };
            ytAddBtn.Text = "추가"; ytAddBtn.Icon = "+"; ytAddBtn.Primary = true;
            ytAddBtn.Click += delegate { YtAddFromBox(); };
            Put(ytAddBtn, PYt, YList.Right - 16 - 100, YList.Y + 48, 100, 34);
            Put(ytList, PYt, YList.X + 12, YList.Y + 96, YList.Width - 24, YList.Height - 108);
            ytList.Items = ytItems;
            ytList.PlayItem += delegate(int i) { YtPlay(i); };
            ytList.ToggleMode += delegate(int i) { ytItems[i].Video = !ytItems[i].Video; YtStore.Save(ytItems); if (i == ytCur) YtApplyMode(); ytList.Invalidate(); };
            ytList.RemoveItem += YtRemove;
            ytList.Reordered += delegate { ytCur = ytList.Current; YtStore.Save(ytItems); };

            FxButton[] ctl = { ytPrevBtn, ytPlayBtn, ytNextBtn, ytStopBtn };
            string[] ic = { "⏮", "▶", "⏭", "⏹" };
            int bw = (YNow.Width - 32 - 3 * 8) / 4;
            for (int i = 0; i < 4; i++)
            {
                ctl[i].Text = ""; ctl[i].Icon = ic[i];
                Put(ctl[i], PYt, YNow.X + 16 + i * (bw + 8), YNow.Y + 124, bw, 36);
            }
            ytPlayBtn.Primary = true;
            ytPrevBtn.Click += delegate { YtPrev(); };
            ytPlayBtn.Click += delegate { YtToggle(); };
            ytNextBtn.Click += delegate { YtNext(true); };
            ytStopBtn.Click += delegate { YtStop(); };

            int ox = YOpt.X + 16, ow = YOpt.Width - 32;
            tYtNewVideo.Text = "새로 넣는 곡은 영상 창으로";
            tYtNewVideo.CheckedChanged += delegate { SaveSettings(); };
            Put(tYtNewVideo, PYt, ox, YOpt.Y + 48, ow, 24);
            string[] sz = { "작게", "보통", "크게" };
            int sw = (ow - 2 * 6 - 64) / 3;
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                ytSizeBtns[i].Text = sz[i];
                ytSizeBtns[i].Click += delegate { ytSize = k; YtSizeButtons(); YtResizeVideo(); SaveSettings(); };
                Put(ytSizeBtns[i], PYt, ox + 64 + i * (sw + 6), YOpt.Y + 82, sw, 28);
            }
            ytAlpha.Text = "영상 투명도";
            ytAlpha.ValueChanged += delegate { if (ytVideo != null) ytVideo.Opacity = Math.Min(0.99, ytAlpha.Value / 100.0); DelaySave(); };
            Put(ytAlpha, PYt, ox, YOpt.Y + 120, ow, 28);
            ytVol.Text = "소리 크기";
            ytVol.ValueChanged += delegate { if (ytVideo != null) ytVideo.Volume(ytVol.Value); DelaySave(); };
            Put(ytVol, PYt, ox, YOpt.Y + 154, ow, 28);
            tYtShuffle.Text = "섞어 듣기";
            tYtShuffle.CheckedChanged += delegate { SaveSettings(); };
            Put(tYtShuffle, PYt, ox, YOpt.Y + 192, ow, 24);
            tYtRepeat.Text = "목록 반복";
            tYtRepeat.CheckedChanged += delegate { SaveSettings(); };
            Put(tYtRepeat, PYt, ox, YOpt.Y + 222, ow, 24);
            tYtClick.Text = "영상 창 클릭은 게임으로";
            tYtClick.CheckedChanged += delegate { if (ytVideo != null) ytVideo.ClickThrough = tYtClick.Checked; SaveSettings(); };
            Put(tYtClick, PYt, ox, YOpt.Y + 252, ow, 24);

            ytMini.Clicked += YtCommand;
            overlay.LocationChanged += delegate { YtPlaceMini(); };
            overlay.SizeChanged += delegate { YtPlaceMini(); };
            overlay.VisibleChanged += delegate { YtUpdateMini(); };
        }

        void YtSizeButtons() { for (int i = 0; i < 3; i++) { ytSizeBtns[i].Primary = i == ytSize; ytSizeBtns[i].Invalidate(); } }

        void PaintYtPage(Graphics g)
        {
            PaintHeader(g, "유튜브", "링크를 넣어 재생 목록을 만들고 게임하면서 들어요");
            PaintCard(g, YList, "재생 목록", null);
            Theme.DrawText(g, ytItems.Count + "곡", Theme.F(8.5f, FontStyle.Bold), Theme.Dim, Sc(YList.Right - 116, YList.Y + 10, 100, 28), StringAlignment.Far, StringAlignment.Center);
            PaintCard(g, YNow, "지금 재생", null);
            YtItem cur = ytCur >= 0 && ytCur < ytItems.Count ? ytItems[ytCur] : null;
            string t = cur == null ? "재생 중인 곡 없음" : cur.Title.Length > 0 ? cur.Title : "불러오는 중…";
            Theme.DrawText(g, t, Theme.F(10f, FontStyle.Bold), cur == null ? Theme.Dim : Theme.Text, Sc(YNow.X + 16, YNow.Y + 46, YNow.Width - 32, 24), StringAlignment.Near, StringAlignment.Center);
            string st = ytStatus.Length > 0 ? ytStatus : cur == null ? "목록에서 두 번 눌러 재생" : (ytPlaying ? "♫ 재생 중" : "❚❚ 멈춤") + (cur.Video ? " · 영상 창" : " · 소리만");
            Theme.DrawText(g, st, Theme.F(8.5f, FontStyle.Regular), ytStatus.Length > 0 ? Theme.Bad : Theme.Dim, Sc(YNow.X + 16, YNow.Y + 70, YNow.Width - 32, 20), StringAlignment.Near, StringAlignment.Center);
            RectangleF bar = Sc(YNow.X + 16, YNow.Y + 100, YNow.Width - 32 - 92, 6);
            using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, bar, bar.Height / 2, b);
            if (ytDur > 0)
            {
                RectangleF f = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * (float)Math.Min(1, ytAt / ytDur)), bar.Height);
                using (var b = Theme.Grad(f, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, f, f.Height / 2, b);
            }
            Theme.DrawText(g, YtStore.Time(ytAt) + " / " + YtStore.Time(ytDur), Theme.F(8.5f, FontStyle.Bold), Theme.Dim, Sc(YNow.Right - 16 - 88, YNow.Y + 92, 88, 22), StringAlignment.Far, StringAlignment.Center);

            PaintCard(g, YOpt, "설정", null);
            Theme.DrawText(g, "영상 크기", Theme.F(9f, FontStyle.Regular), Theme.Text, Sc(YOpt.X + 16, YOpt.Y + 82, 64, 28), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, "단축키 (게임 중에도)\nCtrl+Alt+→ 다음 곡 · Ctrl+Alt+← 이전 곡\nCtrl+Alt+Space 멈춤·재생 · Ctrl+Alt+V 영상 창",
                Theme.F(8f, FontStyle.Regular), Theme.Dim, Sc(YOpt.X + 16, YOpt.Y + 286, YOpt.Width - 32, 60), StringAlignment.Near, StringAlignment.Near);
        }

        // ── 목록 ──
        void YtAddFromBox()
        {
            List<string> ids = YtStore.ParseIds(ytLink.Text);
            if (ids.Count == 0)
            {
                if (ytLink.Text.Trim().Length > 0)
                    MessageBox.Show(this, ytLink.Text.Contains("list=") ? "재생목록 링크는 아직 안 돼요. 곡 하나하나의 링크를 넣어 주세요." : "유튜브 영상 링크를 찾지 못했어요.", AppTitle);
                return;
            }
            int added = 0;
            foreach (string id in ids)
            {
                if (ytItems.Exists(x => x.Id == id)) continue;
                var it = new YtItem { Id = id, Video = tYtNewVideo.Checked };
                ytItems.Add(it);
                added++;
                YtFetchInfo(it);
            }
            ytLink.Text = "";
            YtStore.Save(ytItems);
            ytList.Invalidate();
            ytList.ScrollTo(ytItems.Count - 1);
            Invalidate(false);
            if (added == 0) MessageBox.Show(this, "이미 목록에 있는 곡이에요.", AppTitle);
        }

        // 제목·썸네일을 뒤에서 받아 옴
        void YtFetchInfo(YtItem it)
        {
            string id = it.Id;
            bool needTitle = it.Title.Length == 0;
            new Thread(delegate()
            {
                string title = needTitle ? YtStore.FetchTitle(id) : null;
                bool th = YtStore.FetchThumb(id);
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (title != null) { it.Title = title; YtStore.Save(ytItems); }
                        if (th) ytList.ForgetThumb(id);
                        ytList.Invalidate(); Invalidate(false);
                    });
                }
                catch { }
            }) { IsBackground = true }.Start();
        }

        void YtRemove(int i)
        {
            if (i < 0 || i >= ytItems.Count) return;
            bool wasCur = i == ytCur;
            ytItems.RemoveAt(i);
            if (wasCur) { ytCur = -1; YtStop(); }
            else if (i < ytCur) ytCur--;
            ytList.Current = ytCur;
            YtStore.Save(ytItems);
            ytList.Invalidate(); Invalidate(false);
        }

        // ── 재생 ──
        void YtPlay(int i)
        {
            if (i < 0 || i >= ytItems.Count) return;
            ytCur = i; ytList.Current = i; ytList.CurrentPlaying = true;
            ytAt = 0; ytDur = ytItems[i].Seconds; ytStatus = ""; ytFailedOnce = false;
            if (ytVideo == null || ytVideo.IsDisposed)
            {
                try { ytVideo = YtCreateVideo(); }
                catch (Exception ex) { ytVideo = null; ytStatus = "재생 준비 실패: " + ex.Message; Invalidate(false); return; }
            }
            ytVideo.LoadVideo(ytItems[i].Id, 0);
            ytVideo.Volume(ytVol.Value);
            ytPlaying = true;
            ytPlayBtn.Icon = "⏸"; ytPlayBtn.Invalidate();
            YtApplyMode();
            ytList.ScrollTo(i);
            ytList.Invalidate(); Invalidate(false);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        YtVideoForm YtCreateVideo()
        {
            var v = new YtVideoForm();
            v.ClickThrough = tYtClick.Checked;
            v.Opacity = Math.Min(0.99, ytAlpha.Value / 100.0);
            v.Bounds = YtVideoBounds();
            v.CaptureVisible(overlay.CaptureVisible);
            v.Message += delegate(string m) { YtOnMessage(m); };
            v.BarClick += YtCommand;
            v.Moved += delegate { if (!v.OffScreen) { ytBounds = v.Bounds; DelaySave(); } };
            v.LocationChanged += delegate { if (!v.OffScreen && v.Visible) { ytBounds = v.Bounds; DelaySave(); } };
            v.SizeChanged += delegate { if (!v.OffScreen && v.Visible) { ytBounds = v.Bounds; DelaySave(); } };
            v.Show();
            v.Start();
            return v;
        }

        // 영상 창 기본 자리: 게임 오른쪽 판 위 (아이템 창 자리) — 크기는 작게/보통/크게
        Rectangle YtVideoBounds()
        {
            Size s = YtSize();
            if (!ytBounds.IsEmpty)
            {
                var r = new Rectangle(ytBounds.Location, ytBounds.Width > 0 ? ytBounds.Size : s);
                foreach (Screen sc in Screen.AllScreens) if (sc.WorkingArea.IntersectsWith(new Rectangle(r.X, r.Y, Math.Min(r.Width, 80), 30))) return r;
            }
            Rectangle client = CamModel.GameClient();
            double k, ox, oy;
            CamModel.View(client, out k, out ox, out oy);
            int right = (int)(ox + (1920 - CamModel.Bar1920 - 22) * k);
            return new Rectangle(right - s.Width, (int)(oy + 40 * k), s.Width, s.Height);
        }

        Size YtSize()
        {
            int w = Theme.S(ytSize == 0 ? 320 : ytSize == 1 ? 440 : 600);
            return new Size(w, w * 9 / 16 + Theme.S(30) + Theme.S(5));
        }

        void YtResizeVideo()
        {
            Size s = YtSize();
            if (ytVideo != null && !ytVideo.IsDisposed && !ytVideo.OffScreen) { ytVideo.Size = s; ytBounds = ytVideo.Bounds; }
            else if (!ytBounds.IsEmpty) ytBounds.Size = s;
        }

        // 지금 곡이 영상 창이면 창을 보이고, 소리만이면 화면 밖으로 + 미니 플레이어
        void YtApplyMode()
        {
            if (ytVideo == null || ytVideo.IsDisposed) { YtUpdateMini(); return; }
            bool video = ytCur >= 0 && ytCur < ytItems.Count && ytItems[ytCur].Video;
            if (video)
            {
                if (ytVideo.OffScreen) { ytVideo.OffScreen = false; ytVideo.Bounds = YtVideoBounds(); }
            }
            else if (!ytVideo.OffScreen)
            {
                if (ytVideo.Visible) ytBounds = ytVideo.Bounds;
                ytVideo.OffScreen = true;
                Rectangle vs = SystemInformation.VirtualScreen;
                ytVideo.Location = new Point(vs.Right + 200, vs.Bottom + 200); // 화면 밖 (소리는 계속 남)
            }
            YtUpdateMini();
        }

        void YtUpdateMini()
        {
            if (!IsHandleCreated) return;
            bool want = ytVideo != null && !ytVideo.IsDisposed && ytCur >= 0 && ytCur < ytItems.Count && !ytItems[ytCur].Video && overlay.Visible;
            if (want)
            {
                YtItem it = ytItems[ytCur];
                ytMini.Title = it.Title; ytMini.Playing = ytPlaying;
                ytMini.MainFont = overlay.MainFont; ytMini.TextColor = overlay.TextColor; ytMini.BgColor = overlay.BgColor; ytMini.BgAlpha = overlay.BgAlpha;
                ytMini.CaptureVisible = overlay.CaptureVisible;
                if (!ytMini.Visible) { ytMini.Show(); YtPlaceMini(); PlaceClock(); PlacePet(); }
                else ytMini.Render();
            }
            else if (ytMini.Visible) { ytMini.Hide(); PlaceClock(); PlacePet(); }
        }

        void YtPlaceMini() { if (ytMini.Visible) { ytMini.Place(StagePics.RealBounds(overlay)); PlaceClock(); PlacePet(); } }

        // 시계·펫이 설 자리: 미니 플레이어가 보이면 그 위
        Rectangle YtMiniAnchor(Rectangle ob)
        {
            if (!ytMini.Visible) return ob;
            Rectangle mb = StagePics.RealBounds(ytMini);
            return Rectangle.FromLTRB(ob.Left, Math.Min(ob.Top, mb.Top), ob.Right, ob.Bottom);
        }

        void YtOnMessage(string m)
        {
            if (ytCur < 0 || ytCur >= ytItems.Count) return;
            YtItem it = ytItems[ytCur];
            string[] a = m.Split(new[] { '|' }, 5);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (a[0] == "tick" && a.Length >= 4)
            {
                double at, dur;
                double.TryParse(a[1], System.Globalization.NumberStyles.Float, inv, out at);
                double.TryParse(a[2], System.Globalization.NumberStyles.Float, inv, out dur);
                ytAt = at;
                if (dur > 0) { ytDur = dur; if (Math.Abs(it.Seconds - (int)dur) > 1) { it.Seconds = (int)dur; YtStore.Save(ytItems); } }
                bool p = a[3] == "1" || a[3] == "3";
                bool changed = p != ytPlaying;
                ytPlaying = p;
                if (a.Length >= 5 && a[4].Length > 0 && it.Title.Length == 0) { it.Title = a[4]; YtStore.Save(ytItems); changed = true; }
                ytList.CurrentPlaying = ytPlaying;
                if (changed) { ytList.Invalidate(); YtUpdateMini(); }
                if (page == PYt) Invalidate(Sc(YNow), false);
                ytPlayBtn.Icon = ytPlaying ? "⏸" : "▶"; ytPlayBtn.Invalidate();
            }
            else if (a[0] == "state" && a.Length >= 2 && a[1] == "0") YtNext(false);  // 끝남 → 다음 곡
            else if (a[0] == "error" && a.Length >= 2)
            {
                // 퍼가기 막힌 영상(101·150·153) → 유튜브 페이지로 직접 한 번 더
                if ((a[1] == "101" || a[1] == "150" || a[1] == "153") && !ytFailedOnce) { ytFailedOnce = true; ytVideo.LoadWatchPage(it.Id); }
                else { ytStatus = "이 영상은 재생할 수 없어요 → 다음 곡"; Invalidate(false); YtNext(false); }
            }
            else if (a[0] == "fail")
            {
                ytStatus = "재생기를 켜지 못했어요: " + (a.Length > 1 ? a[1] : "");
                Invalidate(false);
            }
        }

        void YtCommand(string c)
        {
            if (c == "prev") YtPrev();
            else if (c == "next") YtNext(true);
            else if (c == "toggle") YtToggle();
            else if (c == "close") YtStop();
            else if (c == "audio" || c == "video")
            {
                if (ytCur < 0 || ytCur >= ytItems.Count) return;
                ytItems[ytCur].Video = c == "video";
                YtStore.Save(ytItems);
                ytList.Invalidate();
                YtApplyMode();
                Invalidate(false);
            }
        }

        void YtToggle()
        {
            if (ytVideo == null || ytVideo.IsDisposed) { YtPlay(ytCur >= 0 ? ytCur : 0); return; }
            if (ytPlaying) ytVideo.Pause(); else ytVideo.Play();
            ytPlaying = !ytPlaying;
            ytList.CurrentPlaying = ytPlaying; ytList.Invalidate();
            ytPlayBtn.Icon = ytPlaying ? "⏸" : "▶"; ytPlayBtn.Invalidate();
            YtUpdateMini();
            Invalidate(false);
        }

        void YtNext(bool user)
        {
            int n = ytItems.Count;
            if (n == 0) return;
            int next;
            if (tYtShuffle.Checked && n > 1) { do next = ytRnd.Next(n); while (next == ytCur); }
            else next = ytCur + 1;
            if (next >= n)
            {
                if (!tYtRepeat.Checked && !user) { ytPlaying = false; ytList.CurrentPlaying = false; YtStop(); return; }
                next = 0;
            }
            YtPlay(next);
        }

        void YtPrev()
        {
            if (ytItems.Count == 0) return;
            if (ytAt > 5 && ytCur >= 0) { YtPlay(ytCur); return; } // 5초 넘게 들었으면 처음부터
            YtPlay(ytCur <= 0 ? ytItems.Count - 1 : ytCur - 1);
        }

        // 멈추고 재생기를 닫음 (메모리 돌려줌)
        void YtStop()
        {
            if (ytVideo != null && !ytVideo.IsDisposed)
            {
                if (!ytVideo.OffScreen) ytBounds = ytVideo.Bounds;
                ytVideo.Close();
            }
            ytVideo = null;
            ytPlaying = false; ytAt = 0;
            ytList.CurrentPlaying = false;
            ytPlayBtn.Icon = "▶"; ytPlayBtn.Invalidate();
            YtUpdateMini();
            ytList.Invalidate();
            Invalidate(false);
            SaveSettings();
        }

        // ── 단축키 ──
        void RegisterYtKeys()
        {
            if (SnapDir != null || !IsHandleCreated) return;
            const uint M = 0x2 | 0x1 | 0x4000; // Ctrl + Alt, 누르고 있어도 한 번만
            Native.RegisterHotKey(Handle, HotYtNext, M, 0x27);
            Native.RegisterHotKey(Handle, HotYtPrev, M, 0x25);
            Native.RegisterHotKey(Handle, HotYtPause, M, 0x20);
            Native.RegisterHotKey(Handle, HotYtVideo, M, 0x56);
        }

        bool YtHotkey(int id)
        {
            if (id == HotYtNext) { if (ytCur >= 0 || ytItems.Count > 0) YtNext(true); return true; }
            if (id == HotYtPrev) { YtPrev(); return true; }
            if (id == HotYtPause) { if (ytItems.Count > 0) YtToggle(); return true; }
            if (id == HotYtVideo) { if (ytVideo != null && ytCur >= 0 && ytCur < ytItems.Count) YtCommand(ytItems[ytCur].Video ? "audio" : "video"); return true; }
            return false;
        }

        // ── 설정·종료 (출력창 펫 포함) ──
        void LoadExtras()
        {
            petShow = cfg.Get("PetShow", "1") == "1";
            LoadMagi();
            tPet.Checked = petShow;
            pet.SleepSec = Math.Max(30, cfg.GetInt("PetSleepSec", 180));
            ytItems.Clear();
            ytItems.AddRange(YtStore.Load());
            tYtNewVideo.Checked = cfg.Get("YtNewVideo", "0") == "1";
            tYtShuffle.Checked = cfg.Get("YtShuffle", "0") == "1";
            tYtRepeat.Checked = cfg.Get("YtRepeat", "1") == "1";
            tYtClick.Checked = cfg.Get("YtClickThrough", "0") == "1";
            ytSize = Math.Max(0, Math.Min(2, cfg.GetInt("YtSize", 1)));
            YtSizeButtons();
            ytAlpha.Value = Math.Max(30, Math.Min(100, cfg.GetInt("YtAlpha", 100)));
            ytVol.Value = Math.Max(0, Math.Min(100, cfg.GetInt("YtVol", 60)));
            int w = cfg.GetInt("YtW", 0), h = cfg.GetInt("YtH", 0);
            if (w > 0 && h > 0) ytBounds = new Rectangle(cfg.GetInt("YtX", 0), cfg.GetInt("YtY", 0), w, h);
            foreach (YtItem it in ytItems)
                if (it.Title.Length == 0 || !File.Exists(YtStore.ThumbPath(it.Id))) YtFetchInfo(it);
        }

        void SaveExtras()
        {
            cfg.Set("PetShow", petShow ? "1" : "0");
            SaveMagi();
            cfg.Set("YtNewVideo", tYtNewVideo.Checked ? "1" : "0");
            cfg.Set("YtShuffle", tYtShuffle.Checked ? "1" : "0");
            cfg.Set("YtRepeat", tYtRepeat.Checked ? "1" : "0");
            cfg.Set("YtClickThrough", tYtClick.Checked ? "1" : "0");
            cfg.Set("YtSize", ytSize);
            cfg.Set("YtAlpha", ytAlpha.Value);
            cfg.Set("YtVol", ytVol.Value);
            if (!ytBounds.IsEmpty) { cfg.Set("YtX", ytBounds.X); cfg.Set("YtY", ytBounds.Y); cfg.Set("YtW", ytBounds.Width); cfg.Set("YtH", ytBounds.Height); }
        }

        // --yttest 폴더: 실제로 틀어 보고 기록 (영상 창 10초 → 소리만 8초 → 다음 곡)
        public static string YtTestDir;
        void YtSelfTest()
        {
            var log = new StringBuilder();
            Action<string> L = delegate(string msg) { log.AppendLine(DateTime.Now.ToString("HH:mm:ss") + " " + msg); File.WriteAllText(Path.Combine(YtTestDir, "yt_log.txt"), log.ToString(), Encoding.UTF8); };
            ytItems.Clear();
            ytItems.Add(new YtItem { Id = "M7lc1UVf-VE", Video = true });
            ytItems.Add(new YtItem { Id = "jNQXAC9IVRw", Video = false });
            ytList.Invalidate();
            YtFetchInfo(ytItems[0]); YtFetchInfo(ytItems[1]);
            ytBounds = new Rectangle(1200, 200, 0, 0);
            ytVol.Value = 3; // 시험 중엔 아주 작게
            YtPlay(0);
            int step = 0;
            var t = new System.Windows.Forms.Timer { Interval = 1000 };
            t.Tick += delegate
            {
                step++;
                L("step " + step + " cur=" + ytCur + " at=" + ytAt + " dur=" + ytDur + " playing=" + ytPlaying + " status=" + ytStatus
                    + " video=" + (ytVideo != null ? ytVideo.Bounds + " off=" + ytVideo.OffScreen + " title=" + ytVideo.Title : "null") + " mini=" + ytMini.Visible + " title0=" + ytItems[0].Title);
                if (step == 10)
                {
                    Rectangle r = ytVideo.Bounds;
                    using (Bitmap b = new Bitmap(r.Width, r.Height)) { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); b.Save(Path.Combine(YtTestDir, "yt_video.png")); }
                    YtCommand("audio");
                    L("→ 소리만");
                }
                if (step == 18) { YtNext(true); L("→ 다음 곡"); }
                if (step == 26)
                {
                    Rectangle u = Rectangle.Union(StagePics.RealBounds(overlay), StagePics.RealBounds(ytMini));
                    if (pet.Visible) u = Rectangle.Union(u, StagePics.RealBounds(pet));
                    if (clock.Visible) u = Rectangle.Union(u, StagePics.RealBounds(clock));
                    u.Inflate(10, 10);
                    L("pet=" + pet.Visible + " " + pet.Bounds + " mini=" + ytMini.Bounds + " clock=" + clock.Bounds + " ov=" + overlay.Bounds);
                    using (Bitmap b = new Bitmap(u.Width, u.Height)) { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(u.Location, Point.Empty, u.Size); b.Save(Path.Combine(YtTestDir, "yt_mini.png")); }
                    ShowPage(PYt); Application.DoEvents();
                    using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(YtTestDir, "yt_page.png")); }
                }
                if (step == 27) { YtStop(); YtPlay(0); L("→ 멈춤 후 바로 다시 재생"); }
                if (step == 35) { t.Stop(); YtStop(); L("끝"); Close(); }
            };
            t.Start();
        }

        void CloseExtras()
        {
            try { if (ytVideo != null && !ytVideo.IsDisposed) ytVideo.Close(); } catch { }
            try { ytMini.Close(); } catch { }
            try { if (IsHandleCreated) for (int id = HotYtNext; id <= HotYtVideo; id++) Native.UnregisterHotKey(Handle, id); } catch { }
        }
    }
}
