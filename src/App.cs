using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BuildAlimi
{
    // ───────────────────────── 설정 (exe 옆 ini 파일) ─────────────────────────
    class Settings
    {
        readonly Dictionary<string, string> d = new Dictionary<string, string>();
        readonly string path;

        public Settings()
        {
            path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "빌드알리미설정.ini");
            try
            {
                if (File.Exists(path))
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var kv in d) sb.AppendLine(kv.Key + "=" + kv.Value);
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public string Get(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
        public int GetInt(string k, int def) { int v; return int.TryParse(Get(k, ""), out v) ? v : def; }
        public float GetFloat(string k, float def)
        {
            float v;
            return float.TryParse(Get(k, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
        }
        public void Set(string k, object v) { d[k] = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public static void MakeDpiAware()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }
    }

    // ───────────────────────── 인식 범위 선택 ─────────────────────────
    class RegionSelectForm : Form
    {
        readonly Bitmap shot;
        readonly Rectangle virt;
        Point start, mouse;
        Rectangle sel;
        bool dragging;
        public Rectangle Result = Rectangle.Empty;
        public string Title = "맵 이름 위치설정";
        public string Hint = "흉노족5-2 처럼 맵 이름 글자가 들어가게 드래그하세요";

        public RegionSelectForm()
        {
            virt = SystemInformation.VirtualScreen;
            shot = new Bitmap(virt.Width, virt.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(virt.Location, Point.Empty, virt.Size);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = virt;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            dragging = true; start = e.Location; sel = new Rectangle(e.Location, Size.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.Location;
            if (dragging)
                sel = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            if (sel.Width >= 10 && sel.Height >= 8)
            {
                Result = new Rectangle(sel.X + virt.X, sel.Y + virt.Y, sel.Width, sel.Height);
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(shot, 0, 0);
            using (Brush dimB = new SolidBrush(Color.FromArgb(150, 5, 6, 10))) g.FillRectangle(dimB, ClientRectangle);
            Theme.Smooth(g);
            if (sel.Width > 0 && sel.Height > 0)
            {
                g.DrawImage(shot, sel, sel, GraphicsUnit.Pixel);
                using (var b = Theme.Grad(sel, Theme.Gold, Theme.Orange, 0f))
                using (Pen p = new Pen(b, Theme.S(2))) g.DrawRectangle(p, sel);
                string sz = sel.Width + " × " + sel.Height;
                Font f = Theme.F(9f, FontStyle.Bold);
                SizeF ts = g.MeasureString(sz, f);
                RectangleF tag = new RectangleF(sel.X, sel.Bottom + Theme.S(6), ts.Width + Theme.S(12), ts.Height + Theme.S(4));
                using (var b = Theme.Grad(tag, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, tag, Theme.S(6), b);
                Theme.DrawText(g, sz, f, Theme.Hex(0x1A1205), tag, StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                using (var p = new Pen(Theme.A(Theme.Gold, 120), 1f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(p, mouse.X, 0, mouse.X, Height);
                    g.DrawLine(p, 0, mouse.Y, Width, mouse.Y);
                }
            }

            Rectangle scr = Screen.PrimaryScreen.Bounds;
            string t1 = Title;
            string t2 = Hint + "   ·   ESC / 우클릭 = 취소";
            Font f1 = Theme.F(16f, FontStyle.Bold), f2 = Theme.F(10f, FontStyle.Regular);
            SizeF s1 = g.MeasureString(t1, f1), s2 = g.MeasureString(t2, f2);
            float bw = Math.Max(s1.Width, s2.Width) + Theme.S(40), bh = s1.Height + s2.Height + Theme.S(28);
            RectangleF box = new RectangleF(scr.X - virt.X + (scr.Width - bw) / 2, scr.Y - virt.Y + Theme.S(40), bw, bh);
            using (var b = new SolidBrush(Color.FromArgb(235, 20, 22, 31))) Theme.FillRound(g, box, Theme.S(14), b);
            using (var b = Theme.Grad(box, Theme.Gold, Theme.Orange, 0f))
            using (var p = new Pen(b, Theme.S(1.5f))) Theme.StrokeRound(g, box, Theme.S(14), p);
            using (var b = Theme.Grad(box, Theme.Gold, Theme.Orange, 0f))
                g.DrawString(t1, f1, b, box.X + (bw - s1.Width) / 2, box.Y + Theme.S(12));
            Theme.DrawText(g, t2, f2, Theme.Text, new RectangleF(box.X, box.Y + Theme.S(14) + s1.Height, bw, s2.Height), StringAlignment.Center, StringAlignment.Near);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) shot.Dispose();
            base.Dispose(disposing);
        }
    }

    // ───────────────────────── 메인 창 ─────────────────────────
    class MainForm : Form
    {
        readonly Settings cfg = new Settings();
        readonly OverlayForm overlay = new OverlayForm();
        public const string AppTitle = "옛바 빌드 알리미";
        readonly List<BuildCard> cards = new List<BuildCard>();
        readonly FxButton regionBtn = new FxButton(), fontBtn = new FxButton(), colorBtn = new FxButton(), bgBtn = new FxButton();
        readonly FxButton groundBtn = new FxButton(), editBtn = new FxButton();
        readonly ContextMenuStrip groundMenu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer reloadTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        GroundDef curGround;
        BuildDef curBuild;
        readonly PreviewBox preview = new PreviewBox();
        readonly ToggleSwitch tShow = new ToggleSwitch(), tNext = new ToggleSwitch(), tClock = new ToggleSwitch(), tLock = new ToggleSwitch(), tCapture = new ToggleSwitch();
        readonly FxSlider slider = new FxSlider();
        readonly StepList stepList = new StepList();
        readonly IconButton btnMin = new IconButton(), btnClose = new IconButton { Danger = true };
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer { Interval = 800 };
        readonly System.Windows.Forms.Timer clockTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        static readonly System.Globalization.CultureInfo Ko = new System.Globalization.CultureInfo("ko-KR");

        const int W0 = 1096, H0 = 668, TitleH = 62;
        static readonly Rectangle CardBuild = new Rectangle(20, 74, 400, 170);
        static readonly Rectangle CardMap = new Rectangle(20, 256, 400, 184);
        static readonly Rectangle CardOut = new Rectangle(20, 452, 400, 196);
        static readonly Rectangle CardSteps = new Rectangle(436, 74, 324, 466);
        static readonly Rectangle CardVoice = new Rectangle(436, 552, 324, 96);
        readonly ToggleSwitch tVoice = new ToggleSwitch();
        readonly ToggleSwitch tSaveFail = new ToggleSwitch();
        readonly FxSlider volSlider = new FxSlider();
        readonly FxButton voiceTestBtn = new FxButton();

        // 사냥 기록
        static readonly Rectangle CardHunt = new Rectangle(776, 74, 300, 574);
        readonly ExpOverlayForm expOv = new ExpOverlayForm();
        readonly ExpTracker tracker = new ExpTracker();
        readonly FxButton huntStartBtn = new FxButton(), huntEndBtn = new FxButton(), expRegionBtn = new FxButton();
        readonly ToggleSwitch tExpShow = new ToggleSwitch();
        readonly PreviewBox expPreview = new PreviewBox { Placeholder = "경험치 위치 미설정" };
        Rectangle expRegion = Rectangle.Empty;
        readonly object expLock = new object();
        long expLastRead = -2;
        bool hotkeyOk = true;
        readonly List<string[]> recentHunts = new List<string[]>(); // {날짜, 시간, 획득}
        const int HotStart = 1, HotEnd = 2;
        Keys keyStart = HuntKeys.DefaultStart, keyEnd = HuntKeys.DefaultEnd;
        int keyPick; Keys pickStart; // 단축키 바꾸는 중: 1 = 시작 키 기다림, 2 = 종료 키 기다림
        readonly FxButton hotkeyBtn = new FxButton();
        readonly HuntSession session = new HuntSession(); // 굴별·바퀴별 기록
        readonly FxButton statsBtn = new FxButton();
        StatsForm statsForm;
        string ocrMethod = "";

        // 굴 그림
        readonly StagePicForm pic = new StagePicForm();
        readonly ClockForm clock = new ClockForm(); // 출력창 왼쪽 위 큰 시계
        // 숙제 체크리스트
        readonly TodoForm todo = new TodoForm();
        readonly FxButton todoBtn = new FxButton();
        TodoList todoList;
        DateTime todoStamp;
        bool todoShow = true;
        static string TodoPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TodoList.FileName); } }
        // 스킬 범위 (내 캐릭 주변 칸)
        readonly SkillGridForm skillGrid = new SkillGridForm();
        readonly SkillPanelForm skillPanel = new SkillPanelForm();
        readonly FxButton skillBtn = new FxButton();
        bool skillShow;
        // 내 캐릭 따라가기 (저장한 캐릭 모양을 화면에서 찾음)
        Point skillCoord = new Point(-1, -1); // 마지막으로 읽은 내 좌표 (스킬 범위용, 0.1초마다)
        int skillCoordFails;
        DateTime skillCoordAt;
        int skillMapW, skillMapH; // 마지막으로 쓴 맵 크기 (칸)
        bool skillPosOk; // 좌표·맵 크기를 알아서 칸 자리를 계산할 수 있음
        Point skillJump = new Point(-1, -1); // 크게 바뀐 좌표 (한 번 더 같게 읽히면 인정)
        double skillOffX, skillOffY; // 위치 버튼으로 맞춘 값: 찾은 캐릭 자리 + 이만큼
        readonly FxButton picBtn = new FxButton();
        readonly ContextMenuStrip picMenu = new ContextMenuStrip();
        bool picShow = true;
        string picPath;
        // 내 위치 점 (프로필 창 좌표를 읽어 굴 그림 위에 표시)
        bool picDot = true;
        Point lastCoord = new Point(-1, -1);
        string lastCoordPic;
        int coordFails;

        Rectangle region = Rectangle.Empty;
        volatile bool running = true;
        Thread worker;
        readonly object regionLock = new object();
        bool loading;

        int shownStage = -1, candStage = -2, candCount = 0;
        string ocrText = "";
        int lastRead = -1;
        string lastCorrectedFrom; // 보정 전 숫자 (보정 안 했으면 null)
        bool ocrReady;
        string ocrError;

        static Rectangle Sc(Rectangle r) { return new Rectangle(Theme.S(r.X), Theme.S(r.Y), Theme.S(r.Width), Theme.S(r.Height)); }
        static Rectangle Sc(int x, int y, int w, int h) { return Sc(new Rectangle(x, y, w, h)); }

        public MainForm()
        {
            Text = AppTitle;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W0), Theme.S(H0));
            Location = new Point(cfg.GetInt("MainX", 100), cfg.GetInt("MainY", 100));
            Icon = MakeIcon();
            BuildUi();
            LoadSettings();

            saveTimer.Tick += delegate { saveTimer.Stop(); SaveSettings(); };
            overlay.LocationChanged += delegate { DelaySave(); Invalidate(Sc(CardMap), false); };
            overlay.SizeChanged += delegate { DelaySave(); PlacePic(); };
            overlay.LocationChanged += delegate { PlacePic(); };
            overlay.VisibleChanged += delegate { UpdatePic(); UpdateClock(); };
            overlay.LocationChanged += delegate { PlaceClock(); };
            clock.SizeChanged += delegate { PlaceClock(); };
            expOv.T = tracker;
            expOv.S = session;
            expOv.LocationChanged += delegate { DelaySave(); };
            todo.LocationChanged += delegate { DelaySave(); };
            todo.SizeChanged += delegate { DelaySave(); };
            todo.Changed += delegate { SaveTodo(); };
            skillPanel.LocationChanged += delegate { DelaySave(); };
            skillPanel.Toggled += delegate { skillGrid.Render(); SaveSettings(); };
            skillPanel.PickChar += PickCharPos;
            skillPanel.Adjust += delegate(int dx, int dy, double dt)
            {
                skillGrid.CenterX += dx;
                skillGrid.CenterY += dy;
                skillOffX += dx; skillOffY += dy;
                skillGrid.Pct = Math.Max(30, Math.Min(150, skillGrid.Pct + dt));
                skillPanel.Pct = skillGrid.Pct;
                skillGrid.Place();
                skillPanel.Render();
                DelaySave();
            };
            expOv.SizeChanged += delegate { DelaySave(); };
            LoadRecentHunts();
            clockTimer.Tick += delegate
            {
                Invalidate(Sc(0, 0, W0, TitleH));
                if (tracker.Hunting) Invalidate(Sc(CardHunt), false);
                TodoTick();
            };
            clockTimer.Start();
            // 빌드목록.txt 저장되면 자동 반영
            reloadTimer.Tick += delegate { if (BuildData.Stamp() != BuildData.LoadedStamp) ReloadBuilds(); };
            reloadTimer.Start();

            ocrReady = MapOcr.Init(out ocrError);
        }

        void DelaySave() { saveTimer.Stop(); saveTimer.Start(); }

        static Icon MakeIcon()
        {
            try
            {
                using (Bitmap b = new Bitmap(64, 64))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        Theme.Smooth(g);
                        using (var br = Theme.Grad(new RectangleF(0, 0, 64, 64), Theme.Gold, Theme.Orange, 45f)) g.FillEllipse(br, 2, 2, 60, 60);
                        using (var f = new Font(Theme.FontName, 30f, FontStyle.Bold, GraphicsUnit.Pixel))
                            Theme.DrawText(g, "옛", f, Theme.Hex(0x1A1205), new RectangleF(0, 2, 64, 62), StringAlignment.Center, StringAlignment.Center);
                    }
                    IntPtr h = b.GetHicon();
                    Icon ic = (Icon)Icon.FromHandle(h).Clone();
                    Native.DestroyIcon(h);
                    return ic;
                }
            }
            catch { return null; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x20000 | 0x80000; // WS_MINIMIZEBOX | WS_SYSMENU (작업표시줄 최소화/복원)
                cp.ClassStyle |= 0x20000;      // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; Native.DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { }   // 둥근 모서리 (Win11)
            try { int v = 1; Native.DwmSetWindowAttribute(Handle, 20, ref v, 4); } catch { }   // 다크 모드
            RegisterHuntKeys();
        }

        // 사냥 시작·종료 단축키 등록 (게임 창이 앞에 있어도 동작)
        void RegisterHuntKeys()
        {
            UpdateKeyTexts();
            if (SnapDir != null || !IsHandleCreated) return;
            Native.UnregisterHotKey(Handle, HotStart); Native.UnregisterHotKey(Handle, HotEnd);
            bool a = Native.RegisterHotKey(Handle, HotStart, HuntKeys.Mods(keyStart), HuntKeys.Vk(keyStart));
            bool b = Native.RegisterHotKey(Handle, HotEnd, HuntKeys.Mods(keyEnd), HuntKeys.Vk(keyEnd));
            hotkeyOk = a && b;
            Invalidate();
        }

        void UpdateKeyTexts()
        {
            huntStartBtn.Text = "사냥 시작  " + HuntKeys.Name(keyStart);
            huntEndBtn.Text = "사냥 종료  " + HuntKeys.Name(keyEnd);
            huntStartBtn.Invalidate(); huntEndBtn.Invalidate();
            expOv.KeyStart = HuntKeys.Name(keyStart); expOv.KeyEnd = HuntKeys.Name(keyEnd);
            if (expOv.Visible) expOv.Render();
        }

        // 단축키 변경: 버튼 누른 뒤 시작 키 → 종료 키 순서로 누름 (Esc 취소)
        void BeginKeyPick()
        {
            if (keyPick != 0) { CancelKeyPick(); return; }
            if (IsHandleCreated) { Native.UnregisterHotKey(Handle, HotStart); Native.UnregisterHotKey(Handle, HotEnd); }
            keyPick = 1;
            hotkeyBtn.Text = "취소";
            Activate(); Focus();
            Invalidate();
        }

        void CancelKeyPick()
        {
            if (keyPick == 0) return;
            keyPick = 0;
            hotkeyBtn.Text = "단축키 변경";
            RegisterHuntKeys();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyPick != 0)
            {
                if ((keyData & Keys.KeyCode) == Keys.Escape) { CancelKeyPick(); return true; }
                if (!HuntKeys.Usable(keyData)) return true;
                if (keyPick == 1) { pickStart = keyData; keyPick = 2; Invalidate(); return true; }
                if (keyData == pickStart) return true; // 시작과 같은 키는 안 됨
                keyStart = pickStart; keyEnd = keyData;
                keyPick = 0;
                hotkeyBtn.Text = "단축키 변경";
                RegisterHuntKeys();
                SaveSettings();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CancelKeyPick();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312) // WM_HOTKEY
            {
                int id = m.WParam.ToInt32();
                if (id == HotStart) StartHunt();
                else if (id == HotEnd) EndHunt();
                return;
            }
            base.WndProc(ref m);
        }

        void BuildUi()
        {
            btnMin.Bounds = Sc(W0 - 92, 14, 36, 32);
            btnClose.Bounds = Sc(W0 - 52, 14, 36, 32);
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnMin); Controls.Add(btnClose);

            editBtn.Text = "빌드 목록 편집"; editBtn.Icon = "✎";
            editBtn.Bounds = Sc(W0 - 330, 15, 128, 30);
            editBtn.Click += delegate { OpenBuildFile(); };
            Controls.Add(editBtn);

            todoBtn.Text = "숙제 체크"; todoBtn.Icon = "☑";
            todoBtn.Bounds = Sc(W0 - 466, 15, 128, 30);
            todoBtn.Click += delegate { todoShow = !todoShow; UpdateTodo(); SaveSettings(); };
            Controls.Add(todoBtn);

            skillBtn.Text = "스킬 범위"; skillBtn.Icon = "▦";
            skillBtn.Bounds = Sc(W0 - 602, 15, 128, 30);
            skillBtn.Click += delegate { skillShow = !skillShow; UpdateSkill(); SaveSettings(); };
            Controls.Add(skillBtn);

            groundBtn.Bounds = Sc(236, 82, 168, 30);
            groundBtn.Click += delegate { ShowGroundMenu(); };
            Controls.Add(groundBtn);
            groundMenu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            groundMenu.ShowImageMargin = false;
            groundMenu.ShowCheckMargin = true;
            groundMenu.Font = Theme.F(10f, FontStyle.Bold);

            regionBtn.Text = "맵 이름 위치설정"; regionBtn.Icon = "◎"; regionBtn.Primary = true;
            regionBtn.Bounds = Sc(36, 292, 176, 40);
            regionBtn.Click += delegate { SelectRegion(); };
            Controls.Add(regionBtn);

            preview.Bounds = Sc(36, 342, 368, 54);
            Controls.Add(preview);

            tSaveFail.Text = "실패 화면 저장";
            tSaveFail.Bounds = Sc(262, 265, 142, 24);
            tSaveFail.CheckedChanged += delegate { SaveSettings(); };
            Controls.Add(tSaveFail);

            fontBtn.Text = "글꼴 · 크기"; fontBtn.Icon = "Aa";
            fontBtn.Bounds = Sc(36, 488, 118, 38);
            fontBtn.Click += delegate
            {
                using (FontDialog fd = new FontDialog { Font = overlay.MainFont, ShowEffects = false, MinSize = 8, MaxSize = 72 })
                    if (fd.ShowDialog(this) == DialogResult.OK) { overlay.MainFont = fd.Font; overlay.Render(); SyncExp(); SaveSettings(); }
            };
            colorBtn.Text = "글자 색"; colorBtn.HasSwatch = true;
            colorBtn.Bounds = Sc(161, 488, 118, 38);
            colorBtn.Click += delegate
            {
                using (ColorDialog cd = new ColorDialog { Color = overlay.TextColor, FullOpen = true })
                    if (cd.ShowDialog(this) == DialogResult.OK) { overlay.TextColor = cd.Color; colorBtn.Swatch = cd.Color; colorBtn.Invalidate(); overlay.Render(); SyncExp(); SaveSettings(); }
            };
            bgBtn.Text = "배경 색"; bgBtn.HasSwatch = true;
            bgBtn.Bounds = Sc(286, 488, 118, 38);
            bgBtn.Click += delegate
            {
                using (ColorDialog cd = new ColorDialog { Color = overlay.BgColor, FullOpen = true })
                    if (cd.ShowDialog(this) == DialogResult.OK) { overlay.BgColor = cd.Color; bgBtn.Swatch = cd.Color; bgBtn.Invalidate(); overlay.Render(); SyncExp(); SaveSettings(); }
            };
            Controls.Add(fontBtn); Controls.Add(colorBtn); Controls.Add(bgBtn);

            slider.Text = "배경 불투명도";
            slider.Bounds = Sc(36, 534, 368, 28);
            slider.ValueChanged += delegate { overlay.BgAlpha = slider.Value; overlay.Render(); SyncExp(); DelaySave(); };
            Controls.Add(slider);

            tShow.Text = "출력창 표시"; tShow.Bounds = Sc(36, 568, 180, 24);
            tNext.Text = "다음 굴 표시"; tNext.Bounds = Sc(224, 568, 180, 24);
            tClock.Text = "현재 시각 표시"; tClock.Bounds = Sc(36, 594, 180, 24);
            tLock.Text = "출력창 고정 (클릭 통과)"; tLock.Bounds = Sc(224, 594, 190, 24);
            tShow.CheckedChanged += delegate { overlay.Visible = tShow.Checked; SaveSettings(); };
            tNext.CheckedChanged += delegate { overlay.ShowNext = tNext.Checked; overlay.Render(); SyncExp(); SaveSettings(); };
            tClock.CheckedChanged += delegate { UpdateClock(); SaveSettings(); };
            tLock.CheckedChanged += delegate { overlay.Locked = tLock.Checked; SyncExp(); SaveSettings(); };
            Controls.Add(tShow); Controls.Add(tNext); Controls.Add(tClock); Controls.Add(tLock);

            tCapture.Text = "캡처·녹화에 출력창 보이기"; tCapture.Bounds = Sc(36, 620, 368, 24);
            tCapture.CheckedChanged += delegate { overlay.CaptureVisible = tCapture.Checked; SyncExp(); SaveSettings(); Invalidate(Sc(CardMap), false); };
            Controls.Add(tCapture);

            picBtn.Text = "굴 그림  ▾"; picBtn.Icon = "▣";
            picBtn.Bounds = Sc(284, 461, 120, 26);
            picBtn.Click += delegate { ShowPicMenu(); };
            Controls.Add(picBtn);
            picMenu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            picMenu.ShowImageMargin = false;
            picMenu.ShowCheckMargin = true;
            picMenu.Font = Theme.F(9.5f, FontStyle.Bold);

            stepList.Bounds = Sc(448, 116, 300, 412);

            // 음성 알림
            voiceTestBtn.Text = "듣기"; voiceTestBtn.Icon = "▶";
            voiceTestBtn.Bounds = Sc(654, 560, 90, 28);
            voiceTestBtn.Click += delegate
            {
                string t = null;
                if (curBuild != null) t = curBuild.Get(shownStage) ?? curBuild.Get(curBuild.Min);
                Voice.Speak(t ?? "력 분혼경천");
            };
            tVoice.Text = "음성 알림"; tVoice.Bounds = Sc(452, 604, 120, 24);
            tVoice.CheckedChanged += delegate { if (!tVoice.Checked) Voice.Stop(); SaveSettings(); };
            volSlider.Text = "볼륨"; volSlider.LabelWidth = 36;
            volSlider.Bounds = Sc(580, 602, 164, 28);
            volSlider.ValueChanged += delegate { Voice.Volume = volSlider.Value; DelaySave(); };
            Controls.Add(voiceTestBtn); Controls.Add(tVoice); Controls.Add(volSlider);
            Controls.Add(stepList);

            // 사냥 기록
            tExpShow.Text = "기록창 표시"; tExpShow.Bounds = Sc(944, 83, 120, 24);
            tExpShow.CheckedChanged += delegate { expOv.Visible = tExpShow.Checked; SaveSettings(); };
            huntStartBtn.Text = "사냥 시작  F1"; huntStartBtn.Icon = "▶"; huntStartBtn.Primary = true;
            huntStartBtn.Bounds = Sc(792, 316, 130, 44);
            huntStartBtn.Click += delegate { StartHunt(); };
            huntEndBtn.Text = "사냥 종료  F2"; huntEndBtn.Icon = "■";
            huntEndBtn.Bounds = Sc(930, 316, 130, 44);
            huntEndBtn.Click += delegate { EndHunt(); };
            hotkeyBtn.Text = "단축키 변경";
            hotkeyBtn.Bounds = Sc(980, 364, 80, 24);
            hotkeyBtn.Click += delegate { BeginKeyPick(); };
            Controls.Add(hotkeyBtn);
            expRegionBtn.Text = "경험치 위치설정"; expRegionBtn.Icon = "◎";
            expRegionBtn.Bounds = Sc(792, 396, 268, 36);
            expRegionBtn.Click += delegate { SelectRegion(true); };
            expPreview.Bounds = Sc(792, 440, 268, 40);
            statsBtn.Text = "통계 · 굴별"; statsBtn.Icon = "▤";
            statsBtn.Bounds = Sc(948, 513, 112, 24);
            statsBtn.Click += delegate { ShowStats(); };
            Controls.Add(statsBtn);
            Controls.Add(tExpShow); Controls.Add(huntStartBtn); Controls.Add(huntEndBtn); Controls.Add(expRegionBtn); Controls.Add(expPreview);
        }

        // 사냥 기록 창은 빌드 출력창과 같은 글꼴·색·배경·고정·캡처 설정을 씀
        void SyncExp()
        {
            expOv.MainFont = overlay.MainFont;
            expOv.TextColor = overlay.TextColor;
            expOv.BgColor = overlay.BgColor;
            expOv.BgAlpha = overlay.BgAlpha;
            expOv.CaptureVisible = overlay.CaptureVisible;
            pic.CaptureVisible = overlay.CaptureVisible;
            pic.BgColor = overlay.BgColor;
            clock.MainFont = overlay.MainFont;
            clock.TextColor = overlay.TextColor;
            clock.BgColor = overlay.BgColor;
            clock.BgAlpha = overlay.BgAlpha;
            clock.CaptureVisible = overlay.CaptureVisible;
            clock.Render();
            UpdateClock();
            todo.MainFont = overlay.MainFont;
            todo.TextColor = overlay.TextColor;
            todo.BgColor = overlay.BgColor;
            todo.BgAlpha = overlay.BgAlpha;
            todo.CaptureVisible = overlay.CaptureVisible;
            todo.MoveLocked = overlay.Locked; // 다시 그림
            UpdateTodo();
            skillPanel.MainFont = overlay.MainFont;
            skillPanel.TextColor = overlay.TextColor;
            skillPanel.BgColor = overlay.BgColor;
            skillPanel.BgAlpha = overlay.BgAlpha;
            skillPanel.CaptureVisible = overlay.CaptureVisible;
            skillPanel.MoveLocked = overlay.Locked; // 다시 그림 (고정 해제 = 위치·칸 크기 맞추기 버튼)
            skillGrid.CaptureVisible = overlay.CaptureVisible;
            skillGrid.ShowMine = !overlay.Locked;
            UpdateSkillStatus();
            skillGrid.Render();
            UpdateSkill();
            expOv.HasRegion = !expRegion.IsEmpty;
            if (expOv.Locked != overlay.Locked) expOv.Locked = overlay.Locked; // Locked 설정 시 다시 그림
            else expOv.Render();
            UpdatePic();
        }

        // ── 굴 그림 ──
        void UpdatePic()
        {
            if (!IsHandleCreated) return;
            bool want = picShow && overlay.Visible && overlay.Mode == OverlayForm.ModeShow && curGround != null;
            picPath = want ? StagePics.Find(curGround.Name, shownStage, PicPlainToo) : null;
            Bitmap b = StagePics.Load(picPath);
            if (b == null) { if (pic.Visible) pic.Hide(); return; }
            pic.SetPic(b);
            if (!pic.Visible) pic.Show();
            PlacePic();
        }

        // 숫자만 적은 빌드면 5-2굴 그림이 없을 때 2.png 도 씀 (앞번호까지 적은 빌드는 정확한 이름만)
        bool PicPlainToo { get { return curBuild == null || !curBuild.Floored; } }

        // 좌표를 읽을 때마다 (화면 스레드). 못 읽으면 c = (-1,-1)
        void UpdateDot(Point c)
        {
            if (c.X < 0) { if (++coordFails >= 3 && pic.Dot.HasValue) { pic.Dot = null; pic.Redraw(); } return; }
            coordFails = 0;
            // 걸어서 이어진 좌표만 맵 크기 학습에 씀 (순간이동·굴 바뀐 직후는 그림이 아직 이전 굴일 수 있음)
            bool learn = lastCoord.X >= 0 && lastCoordPic == picPath
                && Math.Abs(c.X - lastCoord.X) <= 3 && Math.Abs(c.Y - lastCoord.Y) <= 3;
            lastCoord = c; lastCoordPic = picPath;
            PointF? p = null; float tile = 0;
            if (picDot && pic.Visible && picPath != null)
            {
                PicGrid g = PicGrid.For(picPath, StagePics.Load(picPath));
                if (g != null)
                {
                    p = g.ToPixel(c.X, c.Y, learn);
                    if (g.Cur != null) tile = g.Cur.Tx;
                }
            }
            if (p == pic.Dot) return;
            pic.Dot = p; pic.DotTile = tile;
            pic.Redraw();
        }

        // ── 숙제 체크리스트 ──
        void LoadTodo()
        {
            todoList = TodoList.LoadOrCreate(TodoPath);
            todoList.ApplyState(cfg.Get("TodoState", "").Replace("\\n", "\n"), DateTime.Now);
            todoStamp = TodoFileTime();
            todo.List = todoList;
        }

        static DateTime TodoFileTime()
        {
            try { return File.GetLastWriteTimeUtc(TodoPath); } catch { return DateTime.MinValue; }
        }

        void SaveTodo()
        {
            if (todoList == null) return;
            todoList.Save(TodoPath);
            todoStamp = TodoFileTime();
            SaveSettings();
        }

        // 1초마다: 0시·월요일 0시 넘으면 체크 풀기, 메모장으로 고친 목록 다시 읽기
        void TodoTick()
        {
            if (todoList == null) return;
            bool changed = todoList.ResetIfNeeded(DateTime.Now);
            DateTime st = TodoFileTime();
            if (st != todoStamp)
            {
                todoStamp = st;
                if (File.Exists(TodoPath)) { todoList.MergeFrom(TodoList.LoadOrCreate(TodoPath)); changed = true; }
            }
            if (changed) { todo.Render(); SaveSettings(); }
        }

        void UpdateTodo()
        {
            if (!IsHandleCreated) return;
            todoBtn.Primary = todoShow; todoBtn.Invalidate();
            if (todoShow && !todo.Visible) todo.Show();
            else if (!todoShow && todo.Visible) todo.Hide();
        }

        // ── 스킬 범위 ──
        void UpdateSkill()
        {
            if (!IsHandleCreated) return;
            skillBtn.Primary = skillShow; skillBtn.Invalidate();
            if (skillShow)
            {
                // 맵 크기를 아는 곳(굴 그림이 있는 굴)에서만 칸을 그림: 모르면 엉뚱한 곳에 그려짐
                if (skillPosOk) { if (!skillGrid.Visible) skillGrid.Show(); }
                else if (skillGrid.Visible) skillGrid.Hide();
                if (!skillPanel.Visible) skillPanel.Show();
                skillGrid.Place();
            }
            else
            {
                if (skillGrid.Visible) skillGrid.Hide();
                if (skillPanel.Visible) skillPanel.Hide();
            }
        }

        // 고정 풀고 [캐릭 짚기]: 화면에서 내 캐릭 발밑을 클릭 → 좌표로 계산한 자리와의 차이를 보정값으로 기억
        void PickCharPos()
        {
            var pick = new PickPointForm("내 캐릭 발밑(그림자 가운데)을 클릭하세요   ·   Esc 취소");
            pick.Picked += delegate(Point p)
            {
                double t = skillGrid.Step;
                double cx = p.X, cy = p.Y; // 발밑(그림자 가운데) = 서 있는 땅 칸 가운데
                // 좌표를 방금(0.3초 안) 읽었을 때만: 안 그러면 예전 좌표 기준으로 엉뚱한 보정값이 생김
                PointF? m = skillCoordFails == 0 && (DateTime.Now - skillCoordAt).TotalSeconds < 0.3 ? SkillModelPos(skillCoord) : null;
                if (!m.HasValue) { MessageBox.Show(this, "지금 좌표를 못 읽고 있어요. 게임 화면에서 프로필 창 좌표가 보일 때 다시 해 주세요.", AppTitle); return; }
                double ox = cx - m.Value.X, oy = cy - m.Value.Y;
                // 보정은 1칸 안쪽만 (그보다 멀면 계산이 이 맵에서 틀린 것 → 보정값으로 덮으면 다른 곳에서 더 어긋남)
                if (Math.Abs(ox) > t || Math.Abs(oy) > t)
                {
                    MessageBox.Show(this, "클릭한 자리가 계산한 자리와 1칸 넘게 달라요 (" + (int)ox + ", " + (int)oy + "px).\r\n이 맵 계산이 틀린 것 같아요. 맵 이름·좌표가 보이게 스샷을 보내 주세요.", AppTitle);
                    return;
                }
                skillOffX = ox; skillOffY = oy;
                skillGrid.CenterX = cx; skillGrid.CenterY = cy;
                skillGrid.Place();
                UpdateSkillStatus();
                DelaySave();
            };
            pick.Show();
        }

        void UpdateSkillStatus()
        {
            string st = null;
            if (expRegion.IsEmpty) st = "경험치 영역(프로필 창) 지정 필요";
            else if (skillCoordFails >= 20) st = "좌표를 못 읽음 (프로필 창)";
            else if (!skillPosOk) st = "굴 그림 없는 맵이라 칸 숨김";
            if (st == skillPanel.Status) return;
            skillPanel.Status = st;
            skillPanel.Render();
        }

        // ── 맵 이름 글자 수 (숫자만 같은 다른 맵 가리기: 흉노족4 ↔ 만리장성4) ──
        //   사냥터마다 가장 자주 본 글자 수를 그 사냥터 이름 길이로 봄 (ini NameChars_사냥터 에 기억)
        int lastNameChars = -1;
        readonly Dictionary<string, int[]> nameCharTally = new Dictionary<string, int[]>();

        void NoteNameChars(OcrResultInfo res)
        {
            lastNameChars = res.Stage >= 0 ? res.NameChars : -1;
            if (curGround == null || lastNameChars < 1 || lastNameChars > 15) return;
            int[] t;
            if (!nameCharTally.TryGetValue(curGround.Name, out t))
            {
                t = new int[16];
                int saved = cfg.GetInt("NameChars_" + curGround.Name, 0);
                if (saved > 0 && saved < 16) t[saved] = 30; // 전에 확인한 값은 30번 본 것으로 시작
                nameCharTally[curGround.Name] = t;
            }
            if (t[lastNameChars] < 100000) t[lastNameChars]++;
        }

        // 지금 맵 이름 글자 수가 이 사냥터 이름 길이와 다르면 true (확실할 때만: 5번 넘게 본 값 기준)
        bool OtherMapSameNumber()
        {
            if (curGround == null || lastNameChars < 1) return false;
            int[] t;
            if (!nameCharTally.TryGetValue(curGround.Name, out t)) return false;
            int mode = 0;
            for (int i = 1; i < t.Length; i++) if (t[i] > t[mode]) mode = i;
            return t[mode] >= 5 && lastNameChars != mode;
        }
        // 좌표 + 맵 크기 → 칸 가운데 (보정값 빼고). 좌표 모르면 null
        PointF? SkillModelPos(Point c)
        {
            if (c.X < 0) return null;
            int mw = 0, mh = 0;
            bool other = OtherMapSameNumber(); // 예: 흉노족 빌드인데 만리장성4 → 굴 그림 크기를 쓰면 안 됨
            if (curGround != null && !other)
            {
                string path = StagePics.Find(curGround.Name, shownStage, PicPlainToo);
                PicGrid g = path != null ? PicGrid.For(path, StagePics.Load(path)) : null;
                if (g != null && g.Cur != null) { mw = g.Cur.Nx; mh = g.Cur.Ny; }
            }
            // 맵 이름을 잠깐 못 읽었을 때(굴을 모름): 걸어서 이어진 좌표면 직전 맵 크기를 그대로 씀
            if (mw == 0 && !other && skillMapW > 0 && skillCoord.X >= 0 && Math.Abs(c.X - skillCoord.X) <= 3 && Math.Abs(c.Y - skillCoord.Y) <= 3) { mw = skillMapW; mh = skillMapH; }
            skillMapW = mw; skillMapH = mh;
            // 게임은 창 크기에 맞춰 그림판을 늘려 그림 → 게임 창 안쪽 영역으로 1920×1200 기준값을 옮김 (칸 간격도 같이 늘어남)
            double k, ox, oy;
            CamModel.View(CamModel.GameClient(), out k, out ox, out oy);
            double step = CfgDouble("SkillStep", CamModel.Step1920) * k;
            skillGrid.Step = step;
            double x = CamModel.Pos(c.X, mw, CfgDouble("SkillHX", CamModel.HalfX), step,
                ox + CfgDouble("SkillVX", CamModel.V1920X) * k, ox + CfgDouble("SkillSX", CamModel.Small1920X) * k);
            double y = CamModel.Pos(c.Y, mh, CfgDouble("SkillHY", CamModel.HalfY), step,
                oy + CfgDouble("SkillVY", CamModel.V1920Y) * k, oy + CfgDouble("SkillSY", CamModel.Small1920Y) * k);
            return new PointF((float)x, (float)y);
        }

        // 좌표 줄만 0.1초마다 찍어 읽음 (경험치 읽기는 1초마다라 칸이 늦게 따라감)
        void SkillCoordLoop()
        {
            while (running)
            {
                Thread.Sleep(100);
                if (!skillShow) continue;
                Rectangle r;
                lock (expLock) r = expRegion;
                if (r.IsEmpty) continue;
                Point c = new Point(-1, -1);
                try
                {
                    Rectangle line = ExpOcr.CoordLine(r.Size);
                    if (line.IsEmpty) CoordLog(null, "좌표 줄 자리 모름 (경험치 아이콘 못 찾음)", c);
                    else
                        using (var b = new Bitmap(line.Width, line.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.X + line.X, r.Y + line.Y, 0, 0, line.Size);
                            var log = new StringBuilder();
                            c = ExpOcr.ReadCoordLine(b, log);
                            Point prev = skillCoord;
                            if (c.X < 0) CoordLog(b, "못 읽음: " + log, c);
                            else if (prev.X >= 0 && (Math.Abs(c.X - prev.X) > 3 || Math.Abs(c.Y - prev.Y) > 3)) CoordLog(b, "크게 바뀜 " + prev.X + "," + prev.Y + " → " + log, c);
                        }
                }
                catch (Exception ex) { CoordLog(null, "오류: " + ex.Message, c); }
                try { BeginInvoke(new Action(delegate { OnSkillCoord(c); })); } catch { }
            }
        }

        // "인식 실패한 그림 저장"이 켜져 있으면 좌표 줄 문제를 인식실패\좌표_*.png + 기록.txt 에 남김 (3초에 한 번까지)
        DateTime coordLogAt = DateTime.MinValue;
        void CoordLog(Bitmap line, string why, Point c)
        {
            if (!tSaveFail.Checked || (DateTime.Now - coordLogAt).TotalSeconds < 3) return;
            coordLogAt = DateTime.Now;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "인식실패");
                Directory.CreateDirectory(dir);
                string name = "좌표_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                if (line != null) line.Save(Path.Combine(dir, name), ImageFormat.Png);
                Rectangle r; lock (expLock) r = expRegion;
                File.AppendAllText(Path.Combine(dir, "기록.txt"), (line != null ? name : "좌표_" + DateTime.Now.ToString("HHmmss_fff")) + "  " + why + "  (영역 " + r + ", 줄 " + ExpOcr.CoordLine(r.Size) + ")\r\n", Encoding.UTF8);
            }
            catch { }
        }
        void OnSkillCoord(Point c)
        {
            if (c.X < 0)
            {
                if (skillCoordFails < 1000) skillCoordFails++;
                if (skillCoordFails >= 20 && skillPosOk) { skillPosOk = false; UpdateSkill(); } // 2초 넘게 못 읽으면 예전 자리에 남기지 않음
                UpdateSkillStatus();
                return;
            }
            skillCoordFails = 0;
            UpdateSkillStatus();
            // 걸어서는 한 번에 2칸 넘게 못 감 → 크게 바뀐 좌표는 같은 값을 두 번 연속 읽어야 인정 (가끔 잘못 읽힘: 31,0 · 19,5 등)
            if (skillCoord.X < 0 || Math.Abs(c.X - skillCoord.X) > 2 || Math.Abs(c.Y - skillCoord.Y) > 2)
            {
                if (c != skillJump) { skillJump = c; return; }
            }
            skillJump = new Point(-1, -1);
            double oldStep = skillGrid.Step;
            PointF? m = SkillModelPos(c); // 직전 좌표와 비교하므로 skillCoord 바꾸기 전에 (칸 간격도 여기서 지금 화면 기준으로)
            if (Math.Abs(oldStep - skillGrid.Step) > 0.01 && skillGrid.Visible) skillGrid.Place();
            skillCoord = c; skillCoordAt = DateTime.Now;
            bool ok = m.HasValue && skillMapW > 0;
            if (ok != skillPosOk) { skillPosOk = ok; UpdateSkill(); UpdateSkillStatus(); }
            if (!ok) return;
            double x = m.Value.X + skillOffX, y = m.Value.Y + skillOffY;
            if (Math.Abs(x - skillGrid.CenterX) < 0.5 && Math.Abs(y - skillGrid.CenterY) < 0.5) return;
            skillGrid.CenterX = x; skillGrid.CenterY = y;
            if (skillGrid.Visible) skillGrid.Place();
        }
        double CfgDouble(string key, double def)
        {
            double v;
            return double.TryParse(cfg.Get(key, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
        }

        // ── 큰 시계 ──
        void UpdateClock()
        {
            if (!IsHandleCreated) return;
            bool want = tClock.Checked && overlay.Visible;
            if (want && !clock.Visible) { clock.Show(); PlaceClock(); }
            else if (!want && clock.Visible) clock.Hide();
        }

        void PlaceClock()
        {
            if (clock.Visible) clock.PlaceAbove(StagePics.RealBounds(overlay));
        }

        void PlacePic()
        {
            if (pic.Visible && pic.HasPic) pic.Place(StagePics.RealBounds(overlay));
        }

        void OpenPicFolder()
        {
            try
            {
                string dir = StagePics.GroundDir(curGround != null ? curGround.Name : null);
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex) { MessageBox.Show(this, "폴더를 열 수 없습니다: " + ex.Message, AppTitle); }
        }

        void ShowPicMenu()
        {
            picMenu.Items.Clear();
            Padding pd = new Padding(0, Theme.S(3), 0, Theme.S(3));
            var show = new ToolStripMenuItem("굴 그림 보이기") { Checked = picShow, ForeColor = picShow ? Theme.Gold : Theme.Text, Padding = pd };
            show.Click += delegate { picShow = !picShow; UpdatePic(); SaveSettings(); };
            picMenu.Items.Add(show);
            var dot = new ToolStripMenuItem("내 위치 표시 (프로필 창 좌표)") { Checked = picDot, ForeColor = picDot ? Theme.Gold : Theme.Text, Padding = pd };
            dot.Click += delegate { picDot = !picDot; if (!picDot) { pic.Dot = null; pic.Redraw(); } SaveSettings(); };
            picMenu.Items.Add(dot);
            picMenu.Items.Add(new ToolStripSeparator());

            var side = new ToolStripMenuItem("위치") { ForeColor = Theme.Text, Padding = pd };
            for (int i = 0; i < StagePicForm.SideNames.Length; i++)
            {
                int k = i;
                var it = new ToolStripMenuItem(StagePicForm.SideNames[i]) { Checked = pic.Side == k, ForeColor = pic.Side == k ? Theme.Gold : Theme.Text, Padding = pd };
                it.Click += delegate { pic.Side = k; PlacePic(); SaveSettings(); };
                side.DropDownItems.Add(it);
            }
            var size = new ToolStripMenuItem("크기") { ForeColor = Theme.Text, Padding = pd };
            for (int i = 0; i < StagePicForm.SizeNames.Length; i++)
            {
                int k = i;
                var it = new ToolStripMenuItem(StagePicForm.SizeNames[i]) { Checked = pic.SizeIndex == k, ForeColor = pic.SizeIndex == k ? Theme.Gold : Theme.Text, Padding = pd };
                it.Click += delegate { pic.SizeIndex = k; PlacePic(); SaveSettings(); };
                size.DropDownItems.Add(it);
            }
            var alpha = new ToolStripMenuItem("불투명도") { ForeColor = Theme.Text, Padding = pd };
            foreach (int v in StagePicForm.Alphas)
            {
                int k = v;
                var it = new ToolStripMenuItem(v + "%") { Checked = pic.Alpha == k, ForeColor = pic.Alpha == k ? Theme.Gold : Theme.Text, Padding = pd };
                it.Click += delegate { pic.Alpha = k; PlacePic(); SaveSettings(); };
                alpha.DropDownItems.Add(it);
            }
            foreach (ToolStripMenuItem m in new[] { side, size, alpha })
            {
                ((ToolStripDropDownMenu)m.DropDown).ShowImageMargin = false;
                ((ToolStripDropDownMenu)m.DropDown).ShowCheckMargin = true;
                m.DropDown.Font = picMenu.Font;
                picMenu.Items.Add(m);
            }
            picMenu.Items.Add(new ToolStripSeparator());

            string g = curGround != null ? curGround.Name : "";
            var open = new ToolStripMenuItem("굴 그림 폴더 열기" + (g.Length > 0 ? "  (" + g + ")" : "")) { ForeColor = Theme.Text, Padding = pd };
            open.Click += delegate { OpenPicFolder(); };
            picMenu.Items.Add(open);

            // 지금 굴 상태 안내
            string info;
            if (curBuild == null || !curBuild.Has(shownStage)) info = "굴을 읽으면 그 굴 그림이 나와요";
            else
            {
                string p = StagePics.Find(g, shownStage, PicPlainToo);
                string lb = StageCode.Label(shownStage);
                info = p != null ? lb + "굴 그림: " + Path.GetFileName(p) : lb + "굴 그림 없음 → " + lb + ".png 로 넣기";
            }
            picMenu.Items.Add(new ToolStripMenuItem(info) { Enabled = false, Padding = pd });
            if (picDot)
            {
                string di;
                if (expRegion.IsEmpty) di = "내 위치: 경험치 위치를 프로필 창 전체로 잡아야 좌표를 읽어요";
                else if (lastCoord.X < 0) di = "내 위치: 좌표를 아직 못 읽음";
                else
                {
                    di = "내 위치: 좌표 " + lastCoord.X + ", " + lastCoord.Y;
                    PicGrid gr = picPath != null ? PicGrid.For(picPath, StagePics.Load(picPath)) : null;
                    if (gr != null) di += "  ·  " + gr.Status;
                }
                picMenu.Items.Add(new ToolStripMenuItem(di) { Enabled = false, Padding = pd });
            }
            picMenu.MinimumSize = new Size(picBtn.Width, 0);
            picMenu.Show(picBtn, new Point(0, picBtn.Height + Theme.S(4)));
        }

        // ── 사냥터 / 빌드 ──
        void ShowGroundMenu()
        {
            groundMenu.Items.Clear();
            foreach (GroundDef gd in BuildData.Grounds)
            {
                GroundDef g = gd;
                var item = new ToolStripMenuItem(g.Name + "   (" + g.Builds.Count + "개 빌드)")
                {
                    Checked = g == curGround,
                    ForeColor = g == curGround ? Theme.Gold : Theme.Text,
                    Padding = new Padding(0, Theme.S(3), 0, Theme.S(3))
                };
                item.Click += delegate { SelectGround(g); };
                groundMenu.Items.Add(item);
            }
            groundMenu.Items.Add(new ToolStripSeparator());
            var add = new ToolStripMenuItem("＋ 사냥터 추가 / 빌드 편집...") { ForeColor = Theme.Dim };
            add.Click += delegate { OpenBuildFile(); };
            groundMenu.Items.Add(add);
            groundMenu.MinimumSize = new Size(groundBtn.Width, 0);
            groundMenu.Show(groundBtn, new Point(0, groundBtn.Height + Theme.S(4)));
        }

        void SelectGround(GroundDef g)
        {
            if (g == curGround) return;
            curGround = g;
            curBuild = null;
            RebuildCards();
            RefreshAll();
            SaveSettings();
        }

        void RebuildCards()
        {
            foreach (BuildCard c in cards) { Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            groundBtn.Text = "사냥터 · " + (curGround != null ? curGround.Name : "없음") + "  ▾";
            groundBtn.Invalidate();
            if (curGround == null) return;

            int n = curGround.Builds.Count;
            int cols, rows;
            if (n <= 2) { cols = 2; rows = 1; }
            else { cols = n <= 4 ? 2 : 3; rows = (n + cols - 1) / cols; }
            const int ax = 36, ay = 120, aw = 368, ah = 108, gap = 8;
            int cw = (aw - gap * (cols - 1)) / cols;
            int ch = (ah - gap * (rows - 1)) / rows;
            for (int i = 0; i < n; i++)
            {
                BuildDef b = curGround.Builds[i];
                BuildCard c = new BuildCard
                {
                    Title = b.Name, Sub = string.IsNullOrEmpty(b.Sub) ? StageCode.Label(b.Min) + "~" + StageCode.Label(b.Max) + "굴" : b.Sub, Glyph = b.Glyph,
                    ColA = b.A, ColB = b.B,
                    Bounds = Sc(ax + (i % cols) * (cw + gap), ay + (i / cols) * (ch + gap), cw, ch),
                    Selected = b == curBuild
                };
                c.Click += delegate
                {
                    curBuild = curBuild == b ? null : b;
                    RefreshAll();
                    if (curBuild != null && curBuild.Has(shownStage)) overlay.Flash();
                    SaveSettings();
                };
                cards.Add(c);
                Controls.Add(c);
            }
        }

        void ReloadBuilds()
        {
            string g = curGround != null ? curGround.Name : null;
            string b = curBuild != null ? curBuild.Name : null;
            BuildData.Load();
            curGround = BuildData.FindGround(g ?? "");
            if (curGround == null && BuildData.Grounds.Count > 0) curGround = BuildData.Grounds[0];
            curBuild = curGround != null && b != null ? curGround.Find(b) : null;
            RebuildCards();
            RefreshAll();
        }

        void OpenBuildFile()
        {
            BuildData.EnsureFile();
            try { System.Diagnostics.Process.Start("notepad.exe", "\"" + BuildData.FilePath + "\""); }
            catch (Exception ex) { MessageBox.Show(this, "메모장을 열 수 없습니다: " + ex.Message, AppTitle); }
        }

        bool IsValid(int stage) { return curBuild != null ? curBuild.Has(stage) : stage >= 0; }

        // ── 화면 그리기 ──
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            Rectangle all = ClientRectangle;

            // 배경 은은한 빛
            using (var b = Theme.Grad(new RectangleF(0, 0, all.Width, Theme.S(260)), Theme.A(Theme.Gold, 16), Theme.A(Theme.Gold, 0), 90f))
                g.FillRectangle(b, 0, 0, all.Width, Theme.S(260));

            PaintTitle(g);
            PaintCard(g, CardBuild, "빌드 선택", null);
            if (curGround == null)
                Theme.DrawText(g, BuildData.LoadError ?? "빌드목록.txt에 빌드가 없습니다", Theme.F(9f, FontStyle.Regular), Theme.Bad,
                    Sc(36, 120, 368, 108), StringAlignment.Center, StringAlignment.Center);
            else if (BuildData.LoadError != null)
                Theme.DrawText(g, BuildData.LoadError, Theme.F(8f, FontStyle.Regular), Theme.Bad, Sc(36, 226, 368, 16), StringAlignment.Near, StringAlignment.Center);
            PaintCard(g, CardMap, "맵 인식", null);
            PaintCard(g, CardOut, "출력창", null);
            PaintCard(g, CardSteps, "빌드 순서", null);
            PaintCard(g, CardVoice, "음성 알림", null);
            PaintCard(g, CardHunt, "사냥 기록", null);
            PaintMapStatus(g);
            PaintStepsHeader(g);
            PaintHunt(g);

            using (var p = new Pen(Theme.Border, 1f)) g.DrawRectangle(p, 0, 0, all.Width - 1, all.Height - 1);
        }

        void PaintTitle(Graphics g)
        {
            RectangleF logo = Sc(20, 14, 36, 36);
            using (var b = Theme.Grad(logo, Theme.Gold, Theme.Orange, 45f)) g.FillEllipse(b, logo);
            Theme.DrawText(g, "옛", Theme.F(13f, FontStyle.Bold), Theme.Hex(0x1A1205), logo, StringAlignment.Center, StringAlignment.Center);

            RectangleF tr = Sc(66, 12, 300, 26);
            using (var b = Theme.Grad(new RectangleF(tr.X, tr.Y, Theme.S(190), tr.Height), Color.White, Theme.Gold, 0f))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(AppTitle, Theme.F(14f, FontStyle.Bold), b, tr, sf);
            Theme.DrawText(g, "YETBA  BUILD  NAVIGATOR   v" + Updater.CurrentText, Theme.F(7.5f, FontStyle.Bold), Theme.Dim, Sc(68, 38, 300, 16), StringAlignment.Near, StringAlignment.Center);

            string clock = DateTime.Now.ToString("tt h:mm:ss", Ko);
            Theme.DrawText(g, clock, Theme.F(10f, FontStyle.Bold), Theme.Text, Sc(W0 - 196, 14, 96, 32), StringAlignment.Far, StringAlignment.Center);

            using (var b = new LinearGradientBrush(new RectangleF(0, 0, ClientSize.Width, 2), Color.Transparent, Color.Transparent, 0f))
            {
                var cb = new ColorBlend
                {
                    Colors = new Color[] { Theme.A(Theme.Gold, 0), Theme.A(Theme.Gold, 200), Theme.A(Theme.Orange, 200), Theme.A(Theme.Orange, 0) },
                    Positions = new float[] { 0f, 0.3f, 0.7f, 1f }
                };
                b.InterpolationColors = cb;
                g.FillRectangle(b, 0, Theme.S(TitleH), ClientSize.Width, Math.Max(1, Theme.S(1)));
            }
        }

        void PaintCard(Graphics g, Rectangle r0, string title, string sub)
        {
            RectangleF r = Sc(r0);
            float rad = Theme.S(16);
            using (var b = new SolidBrush(Theme.Panel)) Theme.FillRound(g, r, rad, b);
            using (var p = new Pen(Theme.Border, 1f)) Theme.StrokeRound(g, r, rad, p);
            RectangleF bar = new RectangleF(r.X + Theme.S(16), r.Y + Theme.S(16), Theme.S(4), Theme.S(16));
            using (var b = Theme.Grad(bar, Theme.Gold, Theme.Orange, 90f)) Theme.FillRound(g, bar, Theme.S(2), b);
            Theme.DrawText(g, title, Theme.F(10.5f, FontStyle.Bold), Theme.Text,
                new RectangleF(bar.Right + Theme.S(8), r.Y + Theme.S(10), Theme.S(200), Theme.S(28)), StringAlignment.Near, StringAlignment.Center);
            if (sub != null)
                Theme.DrawText(g, sub, Theme.F(8.5f, FontStyle.Regular), Theme.Dim,
                    new RectangleF(r.X, r.Y + Theme.S(10), r.Width - Theme.S(16), Theme.S(28)), StringAlignment.Far, StringAlignment.Center);
        }

        void PaintPill(Graphics g, RectangleF r, string text, Color c)
        {
            using (var b = new SolidBrush(Theme.A(c, 34))) Theme.FillRound(g, r, r.Height / 2, b);
            using (var p = new Pen(Theme.A(c, 150), 1f)) Theme.StrokeRound(g, r, r.Height / 2, p);
            float d = Theme.S(7);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r.X + Theme.S(10), r.Y + (r.Height - d) / 2, d, d);
            Theme.DrawText(g, text, Theme.F(8.5f, FontStyle.Bold), c, new RectangleF(r.X + Theme.S(22), r.Y, r.Width - Theme.S(26), r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        void PaintMapStatus(Graphics g)
        {
            bool set = !region.IsEmpty;
            PaintPill(g, Sc(224, 292, 180, 20), set ? "위치 설정됨" : "위치 미설정", set ? Theme.Good : Theme.Bad);
            bool overlap = set && tCapture.Checked && overlay.Visible && overlay.Bounds.IntersectsWith(region);
            string info = overlap ? "⚠ 출력창이 인식 영역과 겹침!"
                : set ? string.Format("{0}, {1}  ·  {2}×{3}", region.X, region.Y, region.Width, region.Height) : "버튼을 눌러 영역을 지정하세요";
            Theme.DrawText(g, info, Theme.F(8.5f, overlap ? FontStyle.Bold : FontStyle.Regular), overlap ? Theme.Bad : Theme.Dim,
                Sc(226, 314, 180, 18), StringAlignment.Near, StringAlignment.Center);

            bool byShape = ocrMethod == MapOcr.MethodDigits;
            Theme.DrawText(g, byShape ? "숫자 그림" : "읽은 글자",Theme.F(8f, byShape ? FontStyle.Bold : FontStyle.Regular), byShape ? Theme.Good : Theme.Dim, Sc(36, 402, 70, 26), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, string.IsNullOrEmpty(ocrText) ? "—" : ocrText, Theme.F(9.5f, FontStyle.Bold), Theme.Text, Sc(100, 402, 200, 26), StringAlignment.Near, StringAlignment.Center);
            bool ok = IsValid(lastRead);
            RectangleF res = Sc(304, 402, 100, 26);
            if (ok && lastCorrectedFrom != null)
            {
                // 보정됨: "121→11굴"
                using (var b = Theme.Grad(res, Theme.Hex(0x38D6FF), Theme.Hex(0x8B5CF6), 0f)) Theme.FillRound(g, res, res.Height / 2, b);
                Theme.DrawText(g, lastCorrectedFrom + "→" + StageCode.Label(lastRead) + "굴", Theme.F(8.5f, FontStyle.Bold), Color.White, res, StringAlignment.Center, StringAlignment.Center);
            }
            else if (ok)
            {
                using (var b = Theme.Grad(res, Theme.Gold, Theme.Orange, 0f)) Theme.FillRound(g, res, res.Height / 2, b);
                Theme.DrawText(g, StageCode.Label(lastRead) + "굴 인식", Theme.F(9f, FontStyle.Bold), Theme.Hex(0x1A1205), res, StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                using (var p = new Pen(Theme.Border, 1f)) Theme.StrokeRound(g, res, res.Height / 2, p);
                Theme.DrawText(g, set ? "대기중" : "—", Theme.F(9f, FontStyle.Bold), Theme.Dim, res, StringAlignment.Center, StringAlignment.Center);
            }
        }

        void PaintHunt(Graphics g)
        {
            ExpTracker t = tracker;
            RectangleF box = Sc(792, 116, 268, 188);
            using (var b = new SolidBrush(Theme.Hex(0x0E1017))) Theme.FillRound(g, box, Theme.S(12), b);
            Color acc = Theme.Good;
            using (var p = new Pen(t.Hunting ? Theme.A(acc, 160) : Theme.Border, 1f)) Theme.StrokeRound(g, box, Theme.S(12), p);

            string st; Color c;
            if (t.Hunting && t.Start < 0) { st = "시작값 읽는 중"; c = Theme.Gold; }
            else if (t.Hunting) { st = "사냥중"; c = Theme.Bad; }
            else if (t.Finished) { st = "종료"; c = Theme.Dim; }
            else { st = "대기"; c = Theme.Dim; }
            PaintPill(g, Sc(804, 128, 118, 22), st, c);
            Theme.DrawText(g, ExpOverlayForm.Clock(t.Elapsed), Theme.F(15f, FontStyle.Bold), t.Hunting ? Theme.Text : Theme.Dim,
                Sc(926, 122, 122, 34), StringAlignment.Far, StringAlignment.Center);

            bool active = t.Hunting || t.Finished;
            Theme.DrawText(g, "획득 경험치", Theme.F(8.5f, FontStyle.Regular), Theme.Dim, Sc(804, 160, 120, 18), StringAlignment.Near, StringAlignment.Center);
            RectangleF gr = Sc(804, 178, 244, 40);
            string gain = active ? "+" + ExpOcr.Korean(t.Gained) : "—";
            if (active)
                using (var b = Theme.Grad(gr, Color.White, acc, 90f))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(gain, Theme.F(20f, FontStyle.Bold), b, gr, sf);
            else Theme.DrawText(g, gain, Theme.F(20f, FontStyle.Bold), Theme.Dim, gr, StringAlignment.Near, StringAlignment.Center);

            Theme.DrawText(g, "EXP/h", Theme.F(8.5f, FontStyle.Bold), Theme.Hex(0x38D6FF), Sc(804, 222, 60, 22), StringAlignment.Near, StringAlignment.Center);
            long ph = t.PerHour;
            string rate = !active ? "—" : ph >= 0 ? "시간당 " + ExpOcr.Korean(ph) : "계산 중… (10초 후)";
            Theme.DrawText(g, rate, Theme.F(12f, FontStyle.Bold), active ? Theme.Text : Theme.Dim, Sc(856, 220, 192, 26), StringAlignment.Near, StringAlignment.Center);

            string foot;
            if (active && t.Start >= 0) foot = "시작 " + ExpOcr.Korean(t.Start) + "  →  " + ((t.Finished ? t.EndValue : t.Current) >= 0 ? ExpOcr.Korean(t.Finished ? t.EndValue : t.Current) : "?");
            else if (t.Current >= 0) foot = "현재 " + ExpOcr.Korean(t.Current) + "  ·  " + HuntKeys.Name(keyStart) + " 누르면 기록 시작";
            else foot = expRegion.IsEmpty ? "아래에서 경험치 위치를 먼저 설정하세요" : "경험치 읽는 중…";
            if (active)
                Theme.DrawText(g, t.StartTime.ToString("HH:mm") + " 시작" + (t.Finished ? " ~ " + t.EndTime.ToString("HH:mm") : ""), Theme.F(8f, FontStyle.Regular), Theme.Dim,
                    Sc(926, 156, 122, 20), StringAlignment.Far, StringAlignment.Center);
            string sl = StageLine();
            if (sl != null)
            {
                Theme.DrawText(g, foot, Theme.F(8f, FontStyle.Regular), Theme.Dim, Sc(804, 250, 244, 20), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawText(g, sl, Theme.F(8.5f, FontStyle.Bold), Theme.Hex(0x38D6FF), Sc(804, 272, 244, 22), StringAlignment.Near, StringAlignment.Center);
            }
            else Theme.DrawText(g, foot, Theme.F(8f, FontStyle.Regular), Theme.Dim, Sc(804, 254, 244, 40), StringAlignment.Near, StringAlignment.Center);

            // 단축키 안내
            string hk; Color hc; FontStyle hs = FontStyle.Bold;
            if (keyPick == 1) { hk = "▶ 사냥 시작에 쓸 키를 누르세요 (Esc 취소)"; hc = Theme.Gold; }
            else if (keyPick == 2) { hk = "■ 이제 사냥 종료 키 (시작 " + HuntKeys.Name(pickStart) + ")"; hc = Theme.Gold; }
            else if (hotkeyOk) { hk = "게임 중에도 " + HuntKeys.Name(keyStart) + " 시작 · " + HuntKeys.Name(keyEnd) + " 종료"; hc = Theme.Dim; hs = FontStyle.Regular; }
            else { hk = "⚠ 다른 프로그램이 쓰는 키 — 바꿔주세요"; hc = Theme.Bad; }
            Theme.DrawText(g, hk, Theme.F(8f, hs), hc, Sc(792, 364, 184, 24), StringAlignment.Near, StringAlignment.Center);

            // 읽은 값
            string rd = expRegion.IsEmpty ? "—" : expLastRead >= 0 ? ExpOcr.Korean(expLastRead) + "   (" + expLastRead.ToString("#,0") + ")" : expLastRead == -1 ? "못 읽음 — 위치를 다시 잡아보세요" : "읽는 중…";
            Theme.DrawText(g, "읽은 값", Theme.F(8f, FontStyle.Regular), Theme.Dim, Sc(792, 484, 60, 22), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, rd, Theme.F(8.5f, FontStyle.Bold), expLastRead == -1 ? Theme.Bad : Theme.Text, Sc(846, 484, 214, 22), StringAlignment.Near, StringAlignment.Center);

            // 최근 기록
            using (var p = new Pen(Theme.Border, 1f)) g.DrawLine(p, Theme.S(792), Theme.S(510), Theme.S(1060), Theme.S(510));
            Theme.DrawText(g, "최근 기록", Theme.F(8.5f, FontStyle.Bold), Theme.Dim, Sc(792, 516, 120, 22), StringAlignment.Near, StringAlignment.Center);
            if (recentHunts.Count == 0)
                Theme.DrawText(g, "아직 기록이 없어요", Theme.F(8.5f, FontStyle.Regular), Theme.Dim, Sc(792, 540, 268, 96), StringAlignment.Center, StringAlignment.Center);
            for (int i = 0; i < recentHunts.Count && i < 4; i++)
            {
                string[] r = recentHunts[i];
                RectangleF row = Sc(792, 540 + i * 25, 268, 23);
                using (var b = new SolidBrush(Theme.Hex(0x0E1017))) Theme.FillRound(g, row, Theme.S(6), b);
                Theme.DrawText(g, r[0] + "   " + r[1], Theme.F(8f, FontStyle.Regular), Theme.Dim, RectangleF.Inflate(row, -Theme.S(8), 0), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawText(g, r[2], Theme.F(8.5f, FontStyle.Bold), Theme.Good, RectangleF.Inflate(row, -Theme.S(8), 0), StringAlignment.Far, StringAlignment.Center);
            }
        }

        void PaintStepsHeader(Graphics g)
        {
            if (curBuild == null) return;
            RectangleF r = Sc(548, 84, 196, 22);
            using (var b = Theme.Grad(r, curBuild.A, curBuild.B, 0f)) Theme.FillRound(g, r, r.Height / 2, b);
            string t = curBuild.FullName + (curBuild.Has(shownStage) ? "  ·  " + StageCode.Label(shownStage) + "굴" : "");
            Theme.DrawText(g, t, Theme.F(8.5f, FontStyle.Bold), Color.White, r, StringAlignment.Center, StringAlignment.Center);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < Theme.S(TitleH))
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        }

        // ── 상태 갱신 ──
        void RefreshAll()
        {
            if (curGround != null)
                for (int i = 0; i < cards.Count && i < curGround.Builds.Count; i++) cards[i].Selected = curGround.Builds[i] == curBuild;
            bool valid = curBuild != null && curBuild.Has(shownStage);
            stepList.SetState(curBuild, valid ? shownStage : -1);

            overlay.Def = curBuild;
            overlay.Stage = shownStage;
            if (curBuild == null) overlay.Mode = OverlayForm.ModeSelect;
            else if (region.IsEmpty) overlay.Mode = OverlayForm.ModeRegion;
            else if (!valid) overlay.Mode = OverlayForm.ModeWait;
            else overlay.Mode = OverlayForm.ModeShow;
            overlay.Render();
            UpdatePic();
            Invalidate(false);
        }

        void SelectRegion() { SelectRegion(false); }

        void SelectRegion(bool exp)
        {
            Hide();
            bool ovVisible = overlay.Visible, expVisible = expOv.Visible;
            overlay.Hide();
            expOv.Hide();
            Application.DoEvents();
            Thread.Sleep(250);
            using (RegionSelectForm f = new RegionSelectForm())
            {
                if (exp)
                {
                    f.Title = "경험치 위치설정";
                    f.Hint = "프로필 창을 통째로 잡거나, 경험치 줄을 앞의 아이콘까지 포함해 드래그하세요";
                }
                if (f.ShowDialog() == DialogResult.OK)
                {
                    if (exp)
                    {
                        lock (expLock) expRegion = f.Result;
                        tracker.ResetReading();
                        ExpOcr.ResetIcon();
                        expLastRead = -2;
                    }
                    else
                    {
                        lock (regionLock) region = f.Result;
                        shownStage = -1; candStage = -2; candCount = 0; lastRead = -1;
                    }
                    SaveSettings();
                }
            }
            Show();
            Activate();
            if (ovVisible) overlay.Show();
            if (expVisible) expOv.Show();
            SyncExp();
            RefreshAll();
        }

        // ── 사냥 기록 ──
        void StartHunt()
        {
            if (tracker.Hunting) return; // 사냥 중에 실수로 눌러도 기록이 지워지지 않게
            if (expRegion.IsEmpty)
            {
                expOv.Flash();
                if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus)
                    MessageBox.Show(this, "먼저 '경험치 위치설정'으로 경험치 숫자 줄을 지정해주세요.", AppTitle);
                return;
            }
            tracker.Begin();
            session.Begin(DateTime.Now, curBuild != null ? curBuild.FullName : "", curBuild != null ? curBuild.Min : -1, curBuild != null ? curBuild.Max : -1,
                IsValid, shownStage, tracker.Current);
            expOv.Flash();
            expOv.Render();
            Invalidate(Sc(CardHunt), false);
        }

        void EndHunt()
        {
            if (!tracker.Hunting) return;
            tracker.End();
            session.End(tracker.EndTime, tracker.EndValue);
            SaveHuntRecord();
            if (statsForm != null && !statsForm.IsDisposed) statsForm.Reload(true);
            expOv.Flash();
            expOv.Render();
            Invalidate(Sc(CardHunt), false);
        }

        static string HuntPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "사냥기록.txt"); } }

        static string Dur(TimeSpan t) { return (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00"); }

        void SaveHuntRecord()
        {
            if (tracker.Start < 0) return; // 시작 경험치를 못 읽었으면 기록 안 함
            try
            {
                long ph = tracker.PerHour;
                string line = tracker.StartTime.ToString("yyyy-MM-dd HH:mm:ss") + " ~ " + tracker.EndTime.ToString("HH:mm:ss")
                    + " | " + Dur(tracker.Elapsed)
                    + " | 획득 " + ExpOcr.Korean(tracker.Gained) + " (" + tracker.Gained + ")"
                    + " | 시간당 " + (ph >= 0 ? ExpOcr.Korean(ph) : "-")
                    + " | 시작 " + tracker.Start + " → 종료 " + tracker.EndValue;
                if (session.Build.Length > 0) line += " | 빌드 " + session.Build + " | 바퀴 " + session.LapsDone;
                line += "\r\n" + HuntFile.DetailLines(session, tracker.EndTime, tracker.EndValue);

                File.AppendAllText(HuntPath, line, new UTF8Encoding(true));
            }
            catch { }
            LoadRecentHunts();
        }

        void ShowStats()
        {
            if (statsForm == null || statsForm.IsDisposed) { statsForm = new StatsForm(HuntPath); statsForm.Show(this); }
            else { statsForm.Reload(true); if (statsForm.WindowState == FormWindowState.Minimized) statsForm.WindowState = FormWindowState.Normal; statsForm.Activate(); }
        }

        // 지금 굴 한 줄 요약 (사냥 중·종료 후)
        string StageLine()
        {
            return ExpOverlayForm.StageText(session, tracker);
        }

        void LoadRecentHunts()
        {
            recentHunts.Clear();
            try
            {
                if (!File.Exists(HuntPath)) return;
                string[] lines = File.ReadAllLines(HuntPath, Encoding.UTF8);
                for (int i = lines.Length - 1; i >= 0 && recentHunts.Count < 4; i--)
                {
                    string[] p = lines[i].Split('|');
                    if (p.Length < 3 || p[0].Trim().Length < 16) continue;
                    string when = p[0].Trim().Substring(5, 11).Replace('-', '/');
                    string gain = p[2].Trim();
                    if (gain.StartsWith("획득 ")) gain = gain.Substring(3);
                    int k = gain.IndexOf(" (");
                    if (k > 0) gain = gain.Substring(0, k);
                    recentHunts.Add(new string[] { when, p[1].Trim(), "+" + gain });
                }
            }
            catch { }
        }

        void ExpLoop()
        {
            while (running)
            {
                Rectangle r;
                lock (expLock) r = expRegion;
                if (!r.IsEmpty)
                {
                    try
                    {
                        Bitmap bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                        ExpReadInfo info = ExpOcr.Read(bmp);
                        Point coord = new Point(-1, -1);
                        try { coord = ExpOcr.ReadCoords(bmp, null); } catch { }
                        if (!running) { bmp.Dispose(); break; }
                        BeginInvoke(new Action(delegate { OnExpRead(bmp, info); UpdateDot(coord); }));
                    }
                    catch { }
                }
                Thread.Sleep(1000);
            }
        }

        void OnExpRead(Bitmap bmp, ExpReadInfo info)
        {
            if (tSaveFail.Checked && info.Value < 0) SaveExpFail(bmp, info);
            expPreview.Ok = info.Value >= 0;
            expPreview.Image = bmp;
            expLastRead = info.Value;
            bool waiting = tracker.Hunting && tracker.Start < 0;
            tracker.Feed(info.Value, info.Method == "모양");
            if (tracker.Hunting) session.OnExp(tracker.Current);
            if (waiting && tracker.Start >= 0) expOv.Flash(); // 시작 경험치 잡힘
            expOv.Render();
            Invalidate(Sc(CardHunt), false);
        }

        DateTime lastExpFailSave = DateTime.MinValue;

        void SaveExpFail(Bitmap bmp, ExpReadInfo info)
        {
            try
            {
                if ((DateTime.Now - lastExpFailSave).TotalSeconds < 5) return;
                lastExpFailSave = DateTime.Now;
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "인식실패");
                Directory.CreateDirectory(dir);
                string name = "경험치_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                bmp.Save(Path.Combine(dir, name), ImageFormat.Png);
                var sb = new StringBuilder();
                sb.AppendLine(name + "  경험치 못 읽음  (인정된 값=" + tracker.Current + ")");
                foreach (string l in info.Lines) sb.AppendLine("    " + l);
                File.AppendAllText(Path.Combine(dir, "기록.txt"), sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        void LoadSettings()
        {
            loading = true;
            BuildData.Load();
            string gName = cfg.Get("Ground", "");
            string bName = cfg.Get("BuildName", "");
            if (gName.Length == 0) // 이전 버전 설정(Build=0/1) 이어받기
            {
                gName = "흉노족";
                int old = cfg.GetInt("Build", -1);
                bName = old == 0 ? "태성빌드" : old == 1 ? "검성빌드" : "";
            }
            curGround = BuildData.FindGround(gName);
            if (curGround == null && BuildData.Grounds.Count > 0) curGround = BuildData.Grounds[0];
            curBuild = curGround != null ? curGround.Find(bName) : null;
            RebuildCards();
            int rw = cfg.GetInt("RegionW", 0), rh = cfg.GetInt("RegionH", 0);
            if (rw > 0 && rh > 0) region = new Rectangle(cfg.GetInt("RegionX", 0), cfg.GetInt("RegionY", 0), rw, rh);

            try { overlay.MainFont = new Font(cfg.Get("FontName", Theme.FontName), cfg.GetFloat("FontSize", 18f), (FontStyle)cfg.GetInt("FontStyle", (int)FontStyle.Bold)); }
            catch { overlay.MainFont = new Font(Theme.FontName, 18f, FontStyle.Bold); }
            overlay.TextColor = Color.FromArgb(255, Color.FromArgb(cfg.GetInt("TextColor", Color.FromArgb(255, 236, 140).ToArgb())));
            overlay.BgColor = Color.FromArgb(255, Color.FromArgb(cfg.GetInt("BackColor", Color.FromArgb(12, 13, 20).ToArgb())));
            colorBtn.Swatch = overlay.TextColor;
            bgBtn.Swatch = overlay.BgColor;
            overlay.Bounds = new Rectangle(cfg.GetInt("OverlayX", 300), cfg.GetInt("OverlayY", 120), Math.Max(Theme.S(180), cfg.GetInt("OverlayW", Theme.S(340))), 60);
            EnsureOnScreen(overlay);
            EnsureOnScreen(this);
            slider.Value = Math.Max(0, Math.Min(100, cfg.GetInt("BgAlpha", 78)));
            overlay.BgAlpha = slider.Value;
            tNext.Checked = cfg.Get("ShowNext", "1") == "1";
            overlay.ShowNext = tNext.Checked;
            tClock.Checked = cfg.Get("ShowClock", "1") == "1";
            overlay.ShowClock = false; // 시계는 따로 (ClockForm)
            tLock.Checked = cfg.Get("Locked", "0") == "1";
            overlay.Locked = tLock.Checked;
            tShow.Checked = cfg.Get("ShowOverlay", "1") == "1";
            tCapture.Checked = cfg.Get("CaptureVisible", "0") == "1";
            tVoice.Checked = cfg.Get("Voice", "1") == "1";
            tSaveFail.Checked = cfg.Get("SaveFail", "0") == "1";
            volSlider.Value = Math.Max(0, Math.Min(100, cfg.GetInt("VoiceVol", 80)));
            Voice.Volume = volSlider.Value;
            overlay.CaptureVisible = tCapture.Checked;
            int ew = cfg.GetInt("ExpRegionW", 0), eh = cfg.GetInt("ExpRegionH", 0);
            if (ew > 0 && eh > 0) expRegion = new Rectangle(cfg.GetInt("ExpRegionX", 0), cfg.GetInt("ExpRegionY", 0), ew, eh);
            expOv.Bounds = new Rectangle(cfg.GetInt("ExpX", overlay.Left), cfg.GetInt("ExpY", overlay.Top + Theme.S(170)), Math.Max(Theme.S(180), cfg.GetInt("ExpW", Theme.S(300))), 60);
            EnsureOnScreen(expOv);
            tExpShow.Checked = cfg.Get("ShowExp", "1") == "1";
            keyStart = HuntKeys.Parse(cfg.Get("HuntKeyStart", ""), HuntKeys.DefaultStart);
            keyEnd = HuntKeys.Parse(cfg.Get("HuntKeyEnd", ""), HuntKeys.DefaultEnd);
            if (keyEnd == keyStart) { keyStart = HuntKeys.DefaultStart; keyEnd = HuntKeys.DefaultEnd; }
            UpdateKeyTexts();
            picShow = cfg.Get("PicShow", "1") == "1";
            picDot = cfg.Get("PicDot", "1") == "1";
            pic.Side = Math.Max(0, Math.Min(2, cfg.GetInt("PicSide", 0)));
            pic.SizeIndex = Math.Max(0, Math.Min(StagePicForm.Sizes.Length - 1, cfg.GetInt("PicSize", 1)));
            pic.Alpha = Math.Max(20, Math.Min(100, cfg.GetInt("PicAlpha", 100)));
            LoadTodo();
            todoShow = cfg.Get("TodoShow", "1") == "1";
            Rectangle twa = Screen.PrimaryScreen.WorkingArea;
            todo.Bounds = new Rectangle(cfg.GetInt("TodoX", twa.Right - Theme.S(260)), cfg.GetInt("TodoY", twa.Top + Theme.S(120)), Math.Max(Theme.S(150), cfg.GetInt("TodoW", Theme.S(230))), 60);
            EnsureOnScreen(todo);
            // 스킬 범위: 기본값은 1920x1200 전체창모드에서 잰 내 캐릭 칸 (중심 893.5,448 / 한 칸 55)
            skillShow = cfg.Get("SkillShow", "0") == "1";
            skillPanel.On = SkillRange.Parse(cfg.Get("SkillOn", ""));
            skillGrid.On = skillPanel.On;
            // 선 표시·색 채우기 (처음엔 전부 색 채우기만 = 예전 모양)
            skillPanel.Line = SkillRange.Parse(cfg.Get("SkillLine", ""));
            skillPanel.Fill = SkillRange.Parse(cfg.Get("SkillFill", string.Join(",", Array.ConvertAll(SkillRange.All, s => s.Name))));
            skillGrid.Line = skillPanel.Line;
            skillGrid.Fill = skillPanel.Fill;
            Rectangle ps = Screen.PrimaryScreen.Bounds;
            double kx = ps.Width / 1920.0, ky = ps.Height / 1200.0;
            skillGrid.CenterX = CfgDouble("SkillCX", ps.X + 893.5 * kx);
            skillGrid.CenterY = CfgDouble("SkillCY", ps.Y + 448 * ky);
            // 칸 간격 = 땅 한 칸 (좌표 계산과 같은 값), 칸 그림 크기 = 그 % (예전 SkillTile px 설정은 안 씀)
            skillGrid.Step = CfgDouble("SkillStep", CamModel.Step1920);
            skillGrid.Pct = Math.Max(30, Math.Min(150, CfgDouble("SkillPct", 100)));
            skillOffX = CfgDouble("SkillDX", 0); skillOffY = CfgDouble("SkillDY", 0); // (예전 SkillOX/OY는 게임 창 크기 반영 전 값이라 안 씀)
            if (Math.Abs(skillOffX) > 60 || Math.Abs(skillOffY) > 60) { skillOffX = 0; skillOffY = 0; } // 1칸 넘는 보정은 잘못 짚은 것
            skillPanel.Pct = skillGrid.Pct;
            skillPanel.Location = new Point(cfg.GetInt("SkillPX", ps.X + (int)(1205 * kx)), cfg.GetInt("SkillPY", ps.Y + (int)(58 * ky)));
            EnsureOnScreen(skillPanel);
            loading = false;
            SyncExp();
            RefreshAll();
        }

        static void EnsureOnScreen(Form f)
        {
            foreach (Screen s in Screen.AllScreens)
                if (s.WorkingArea.IntersectsWith(new Rectangle(f.Left, f.Top, Math.Min(f.Width, 60), 30))) return;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            f.Location = new Point(wa.X + 100, wa.Y + 100);
        }

        void SaveSettings()
        {
            if (loading) return;
            cfg.Set("Ground", curGround != null ? curGround.Name : "");
            cfg.Set("BuildName", curBuild != null ? curBuild.Name : "");
            cfg.Set("RegionX", region.X); cfg.Set("RegionY", region.Y);
            cfg.Set("RegionW", region.Width); cfg.Set("RegionH", region.Height);
            cfg.Set("FontName", overlay.MainFont.Name);
            cfg.Set("FontSize", overlay.MainFont.Size);
            cfg.Set("FontStyle", (int)overlay.MainFont.Style);
            cfg.Set("TextColor", overlay.TextColor.ToArgb());
            cfg.Set("BackColor", overlay.BgColor.ToArgb());
            cfg.Set("OverlayX", overlay.Left); cfg.Set("OverlayY", overlay.Top);
            cfg.Set("OverlayW", overlay.Width);
            cfg.Set("BgAlpha", slider.Value);
            cfg.Set("ShowNext", tNext.Checked ? "1" : "0");
            cfg.Set("ShowClock", tClock.Checked ? "1" : "0");
            cfg.Set("Locked", tLock.Checked ? "1" : "0");
            cfg.Set("ShowOverlay", tShow.Checked ? "1" : "0");
            cfg.Set("CaptureVisible", tCapture.Checked ? "1" : "0");
            cfg.Set("Voice", tVoice.Checked ? "1" : "0");
            cfg.Set("SaveFail", tSaveFail.Checked ? "1" : "0");
            cfg.Set("VoiceVol", volSlider.Value);
            cfg.Set("ExpRegionX", expRegion.X); cfg.Set("ExpRegionY", expRegion.Y);
            cfg.Set("ExpRegionW", expRegion.Width); cfg.Set("ExpRegionH", expRegion.Height);
            cfg.Set("ExpX", expOv.Left); cfg.Set("ExpY", expOv.Top); cfg.Set("ExpW", expOv.Width);
            cfg.Set("ShowExp", tExpShow.Checked ? "1" : "0");
            cfg.Set("HuntKeyStart", (int)keyStart); cfg.Set("HuntKeyEnd", (int)keyEnd);
            cfg.Set("PicShow", picShow ? "1" : "0");
            cfg.Set("PicDot", picDot ? "1" : "0");
            cfg.Set("TodoShow", todoShow ? "1" : "0");
            cfg.Set("TodoX", todo.Left); cfg.Set("TodoY", todo.Top); cfg.Set("TodoW", todo.Width);
            if (todoList != null) cfg.Set("TodoState", todoList.StateText().Replace("\n", "\\n"));
            cfg.Set("SkillShow", skillShow ? "1" : "0");
            cfg.Set("SkillOn", SkillRange.Join(skillPanel.On));
            cfg.Set("SkillLine", SkillRange.Join(skillPanel.Line));
            cfg.Set("SkillFill", SkillRange.Join(skillPanel.Fill));
            cfg.Set("SkillCX", skillGrid.CenterX); cfg.Set("SkillCY", skillGrid.CenterY); cfg.Set("SkillPct", skillGrid.Pct); cfg.Set("SkillDX", skillOffX); cfg.Set("SkillDY", skillOffY);
            foreach (KeyValuePair<string, int[]> kv in nameCharTally)
            {
                int mode = 0; for (int i = 1; i < kv.Value.Length; i++) if (kv.Value[i] > kv.Value[mode]) mode = i;
                if (kv.Value[mode] >= 30) cfg.Set("NameChars_" + kv.Key, mode);
            }
            cfg.Set("SkillPX", skillPanel.Left); cfg.Set("SkillPY", skillPanel.Top);
            cfg.Set("PicSide", pic.Side); cfg.Set("PicSize", pic.SizeIndex); cfg.Set("PicAlpha", pic.Alpha);
            if (WindowState == FormWindowState.Normal) { cfg.Set("MainX", Left); cfg.Set("MainY", Top); }
            cfg.Save();
        }

        public static string SnapDir;

        void DebugSnap()
        {
            loading = true; // ini 덮어쓰지 않음
            curGround = BuildData.Grounds[0]; curBuild = curGround.Builds[0]; RebuildCards();
            region = new Rectangle(700, 15, 200, 32);
            shownStage = 6; lastRead = 6; ocrText = "흉노족5-6";
            RefreshAll();
            Application.DoEvents();
            using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "main.png")); }
            if (BuildData.Grounds.Count > 1)
            {
                SelectGround(BuildData.Grounds[1]);
                curBuild = curGround.Builds[0]; RefreshAll();
                Application.DoEvents();
                using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "main2.png")); }
                SelectGround(BuildData.Grounds[0]);
            }
            // 굴 그림 (출력창 오른쪽 / 왼쪽 / 아래)
            {
                string pd = StagePics.GroundDir(curGround.Name);
                Directory.CreateDirectory(pd);
                using (Bitmap t = new Bitmap(320, 220))
                {
                    using (Graphics g = Graphics.FromImage(t))
                    {
                        g.Clear(Color.FromArgb(40, 42, 38));
                        using (var wall = new SolidBrush(Color.FromArgb(95, 94, 90)))
                        { g.FillRectangle(wall, 80, 60, 16, 110); g.FillRectangle(wall, 200, 0, 16, 90); g.FillRectangle(wall, 150, 160, 120, 16); }
                        using (var mob = new SolidBrush(Color.FromArgb(226, 75, 74)))
                            foreach (Point p in new[] { new Point(40, 50), new Point(150, 50), new Point(270, 70), new Point(40, 190), new Point(170, 120), new Point(290, 200) })
                                g.FillEllipse(mob, p.X - 7, p.Y - 7, 14, 14);
                        using (var pen = new Pen(Color.FromArgb(93, 202, 165), 3) { DashStyle = DashStyle.Dash })
                            g.DrawLines(pen, new[] { new Point(20, 205), new Point(120, 205), new Point(120, 130), new Point(260, 130) });
                    }
                    t.Save(Path.Combine(pd, "6.png"));
                }
                overlay.Locked = true; overlay.CaptureVisible = true; pic.CaptureVisible = true;
                overlay.Location = new Point(420, 260);
                overlay.Visible = true;
                curBuild = curGround.Builds[0]; shownStage = 6;
                RefreshAll();
                string[] sideNames = { "pic_right.png", "pic_left.png", "pic_below.png" };
                for (int s = 0; s < 3; s++)
                {
                    pic.Side = s; PlacePic();
                    Rectangle u = Rectangle.Union(StagePics.RealBounds(overlay), StagePics.RealBounds(pic));
                    u.Inflate(10, 10);
                    for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(40); }
                    using (Bitmap b = new Bitmap(u.Width, u.Height))
                    {
                        using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(u.Location, Point.Empty, u.Size);
                        b.Save(Path.Combine(SnapDir, sideNames[s]));
                    }
                }
                File.WriteAllText(Path.Combine(SnapDir, "pic_info.txt"), "visible=" + pic.Visible + " path=" + picPath + " ov=" + overlay.Bounds + " pic=" + pic.Bounds, Encoding.UTF8);
                pic.Side = 0;
                // 내 위치 점: exe 옆 굴그림\흉노족\16굴.jpg 가 있으면 그 위에 좌표 몇 개 찍어 봄
                string real = Path.Combine(StagePics.Root, "흉노족", "16굴.jpg");
                if (File.Exists(real))
                {
                    picPath = real; pic.SetPic(StagePics.Load(real)); PlacePic();
                    Point[] pts = { new Point(20, 20), new Point(28, 16), new Point(3, 37), new Point(37, 2) };
                    string[] dn = { "pic_dot_20_20.png", "pic_dot_28_16.png", "pic_dot_3_37.png", "pic_dot_37_2.png" };
                    for (int k = 0; k < pts.Length; k++)
                    {
                        lastCoord = new Point(-1, -1);
                        UpdateDot(pts[k]);
                        for (int i = 0; i < 6; i++) { Application.DoEvents(); Thread.Sleep(40); }
                        Rectangle u = StagePics.RealBounds(pic);
                        using (Bitmap b = new Bitmap(u.Width, u.Height))
                        {
                            using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(u.Location, Point.Empty, u.Size);
                            b.Save(Path.Combine(SnapDir, dn[k]));
                        }
                    }
                }
                ShowPicMenu();
                ((ToolStripMenuItem)picMenu.Items[3]).ShowDropDown();
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(40); }
                Rectangle mr = Rectangle.Union(picMenu.Bounds, ((ToolStripMenuItem)picMenu.Items[3]).DropDown.Bounds);
                using (Bitmap b = new Bitmap(mr.Width, mr.Height))
                {
                    using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(mr.Location, Point.Empty, mr.Size);
                    b.Save(Path.Combine(SnapDir, "pic_menu.png"));
                }
                picMenu.Close();
            }
            string[] names = { "ov_show.png", "ov_wait.png", "ov_last.png", "ov_select.png", "ov_unlocked.png", "ov_flash.png" };
            for (int i = 0; i < names.Length; i++)
            {
                overlay.Locked = i != 4;
                overlay.Def = i == 3 ? null : BuildData.Grounds[0].Builds[i == 2 ? 1 : 0];
                overlay.Stage = i == 2 ? 20 : 6;
                overlay.Mode = i == 1 ? OverlayForm.ModeWait : i == 3 ? OverlayForm.ModeSelect : OverlayForm.ModeShow;
                if (i == 5) { overlay.Flash(); Thread.Sleep(150); }
                overlay.DebugSavePath = Path.Combine(SnapDir, names[i]);
                overlay.Render();
            }

            // 사냥 기록 화면
            overlay.Locked = true;
            expRegion = new Rectangle(250, 147, 245, 28);
            expOv.DebugSavePath = Path.Combine(SnapDir, "exp_idle.png"); SyncExp();
            tracker.Current = 7347681815; expLastRead = tracker.Current;
            expOv.DebugSavePath = Path.Combine(SnapDir, "exp_idle2.png"); expOv.Render();
            tracker.Begin(); tracker.StartTime = DateTime.Now.AddMinutes(-72).AddSeconds(-33);
            DateTime st0 = tracker.StartTime;
            curBuild = curGround.Builds[0];
            session.Begin(st0, curBuild.FullName, curBuild.Min, curBuild.Max, IsValid, 9, 7347681815);
            int[] route = { 10, 11, 12, -1, 13, 14, 15, 16, 17, 18, 19, 20, 2, 3, 4, 5, 6 };
            long ex = 7347681815;
            for (int i = 0; i < route.Length; i++) { ex += 15000000 + i * 1000000; session.OnStage(st0.AddMinutes(4 * (i + 1)), route[i], ex); }
            tracker.Current = ex + 4000000;
            recentHunts.Clear();
            recentHunts.Add(new string[] { "12/06 13:20", "1:05:12", "+2억 8120만" });
            recentHunts.Add(new string[] { "12/05 22:41", "0:42:07", "+1억 9034만" });
            expOv.DebugSavePath = Path.Combine(SnapDir, "exp_hunt.png"); expOv.Render();
            Invalidate(); Application.DoEvents();
            using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "main_hunt.png")); }
            EndHunt();
            expOv.DebugSavePath = Path.Combine(SnapDir, "exp_end.png"); expOv.Render();
            // 통계 창
            ShowStats();
            statsForm.TopMost = true;
            statsForm.SnapPeriod(2);
            SnapScreen(statsForm, "stats.png");
            statsForm.SnapSelectFirst();
            SnapScreen(statsForm, "stats2.png");
            Close();
        }

        // 화면에 실제로 보이는 그대로 캡처 (표는 DrawToBitmap으로 안 그려짐)
        void SnapScreen(Form f, string name)
        {
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
            using (Bitmap b = new Bitmap(f.Width, f.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(f.Location, Point.Empty, f.Size);
                b.Save(Path.Combine(SnapDir, name));
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            overlay.Show();
            overlay.Visible = tShow.Checked;
            expOv.Show();
            expOv.Visible = tExpShow.Checked;
            UpdatePic();
            UpdateClock();
            UpdateTodo();
            UpdateSkill();
            if (SnapDir != null)
            {
                BeginInvoke(new Action(delegate
                {
                    try { DebugSnap(); }
                    catch (Exception ex) { File.WriteAllText(Path.Combine(SnapDir, "error.txt"), ex.ToString(), Encoding.UTF8); Close(); }
                }));
                return;
            }
            new Thread(SkillCoordLoop) { IsBackground = true }.Start();
            new Thread(ExpLoop) { IsBackground = true }.Start(); // 경험치는 모양 비교라 OCR 없이도 동작
            if (JustUpdated)
                BeginInvoke(new Action(delegate
                {
                    string msg = "v" + Updater.CurrentText + " 으로 업데이트했어요.";
                    if (AddedBuilds != null && AddedBuilds.Count > 0)
                        msg += "\r\n\r\n새 빌드를 빌드목록에 추가했어요:\r\n  " + string.Join("\r\n  ", AddedBuilds.ToArray());
                    MessageBox.Show(this, msg, AppTitle);
                }));
            else
                new Thread(delegate()
                {
                    Thread.Sleep(2000);
                    string err;
                    UpdateInfo u = Updater.Check(out err);
                    if (u != null && running) BeginInvoke(new Action(delegate { OfferUpdate(u); }));
                }) { IsBackground = true }.Start();
            // 맵 이름은 숫자 그림 대조로 읽어서 OCR이 없어도 동작 (OCR은 경험치 예비용으로만 씀)
            worker = new Thread(WorkerLoop) { IsBackground = true };
            worker.Start();
        }

        public static bool JustUpdated;
        public static List<string> AddedBuilds;

        // 새 버전 안내 → 예 누르면 받아서 바꾸고 다시 켬
        void OfferUpdate(UpdateInfo u)
        {
            string notes = u.Notes ?? "";
            if (notes.Length > 500) notes = notes.Substring(0, 500) + " …";
            string msg = "새 버전 v" + Updater.Short(u.Version) + " 이 나왔어요. (지금 v" + Updater.CurrentText + ")\r\n\r\n"
                + (notes.Length > 0 ? notes + "\r\n\r\n" : "")
                + "지금 업데이트할까요?\r\n프로그램이 잠깐 꺼졌다가 다시 켜져요. 설정·빌드목록·사냥기록은 그대로예요.";
            if (MessageBox.Show(this, msg, AppTitle + " 업데이트", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            if (tracker.Hunting) EndHunt(); // 사냥 중이었으면 기록부터 저장
            SaveSettings();
            Cursor = Cursors.WaitCursor;
            string err;
            bool ok = Updater.Apply(u, out err);
            Cursor = Cursors.Default;
            if (ok) { Close(); return; }
            MessageBox.Show(this, "업데이트하지 못했어요.\r\n" + err + "\r\n\r\n지금 버전으로 계속 쓸 수 있어요.", AppTitle);
        }

        void WorkerLoop()
        {
            while (running)
            {
                Rectangle r;
                lock (regionLock) r = region;
                if (!r.IsEmpty)
                {
                    try
                    {
                        Bitmap bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                        // 투표에 쓸 지금 굴 / 다음 굴 (화면 스레드 값을 한 번 복사)
                        BuildDef b = curBuild;
                        int cur = shownStage;
                        int next = b != null && b.Has(cur) ? b.NextStage(cur) : -1;
                        if (b == null || !b.Has(cur)) cur = -1;
                        // 글자 인식은 굴 번호(뒤 숫자)만 다룸. 앞번호는 OnRecognized에서 붙임
                        OcrResultInfo res = MapOcr.Recognize(bmp, StageCode.X(cur), StageCode.X(next), delegate(int s) { return b != null ? b.HasX(s) : s >= 0; });
                        if (!running) { bmp.Dispose(); break; }
                        BeginInvoke(new Action(delegate { OnRecognized(bmp, res); }));
                    }
                    catch { }
                }
                Thread.Sleep(500);
            }
        }

        void OnRecognized(Bitmap bmp, OcrResultInfo res)
        {
            NoteNameChars(res);
            // 앞번호까지 붙인 맵 코드 (흉노족5-2 → 5002, 흉노족2 → 2)
            int floor = MapOcr.FloorOf(res.Text);
            int stage = StageCode.Make(floor, res.Stage);
            // 다음 굴 보정: 직전 굴을 기준으로 잘못 읽은 숫자를 바로잡음 (예: 10 다음 "121" → 11). 앞번호가 같을 때만
            lastCorrectedFrom = null;
            // 숫자 그림으로 읽은 값은 정확하므로 보정하지 않음 (진짜로 다른 굴에 간 것을 '다음 굴'로 바꾸면 안 됨)
            if (res.Method != MapOcr.MethodDigits && curBuild != null && curBuild.Has(shownStage) && res.Stage >= 0 && StageCode.Floor(shownStage) == floor)
            {
                int nx = curBuild.NextStage(shownStage);
                int nextX = nx >= 0 && StageCode.Floor(nx) == floor ? StageCode.X(nx) : -1;
                int fixedX = MapOcr.CorrectToNext(res.Stage, res.Digits, StageCode.X(shownStage), nextX, curBuild.Has(stage));
                if (fixedX != res.Stage) { lastCorrectedFrom = res.Digits; stage = StageCode.Make(floor, fixedX); }
            }
            // 숫자만 같은 다른 맵(흉노족 빌드인데 만리장성4) → 사냥터 밖처럼 굴 없음으로
            if (OtherMapSameNumber()) stage = -1;
            bool ok = IsValid(stage);
            if (tSaveFail.Checked && (!ok || lastCorrectedFrom != null)) SaveFailCapture(bmp, res, stage);
            preview.Ok = ok;
            preview.Image = bmp;
            ocrText = res.Text;
            ocrMethod = res.Method;
            lastRead = stage;
            Invalidate(Sc(CardMap), false);

            // 같은 값이 2번 연속 나와야 바꿈 (오인식 방지)
            if (stage == candStage) candCount++; else { candStage = stage; candCount = 1; }
            // 지금 굴 번호의 앞자리만 읽힌 경우 (20굴인데 "2") 는 뒷자리를 빼먹은 오인식일 수 있어 더 여러 번 확인
            bool truncated = StageCode.Floor(stage) == StageCode.Floor(shownStage) && MapOcr.IsTruncated(StageCode.X(stage), StageCode.X(shownStage));
            int need = truncated ? 4 : 2;
            if (candCount >= need && shownStage != candStage)
            {
                shownStage = candStage;
                if (tracker.Hunting) session.OnStage(DateTime.Now, shownStage, tracker.Current);
                RefreshAll();
                if (curBuild != null && curBuild.Has(shownStage))
                {
                    overlay.Flash();
                    if (tVoice.Checked) Voice.Speak(curBuild.Get(shownStage));
                }
            }
        }

        // ── 인식 실패 화면 저장 ──
        // exe 옆 "인식실패" 폴더에 원본 캡처(png) + 기록.txt 에 각 방식별 OCR 결과를 남김
        DateTime lastFailSave = DateTime.MinValue;
        string lastFailText;

        void SaveFailCapture(Bitmap bmp, OcrResultInfo res, int finalStage)
        {
            try
            {
                // 같은 화면을 계속 저장하지 않도록: 2초에 한 번, 직전과 같은 글자면 건너뜀
                if ((DateTime.Now - lastFailSave).TotalSeconds < 2) return;
                if (res.Text == lastFailText) return;
                lastFailSave = DateTime.Now;
                lastFailText = res.Text;

                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "인식실패");
                Directory.CreateDirectory(dir);
                string name = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                bmp.Save(Path.Combine(dir, name), ImageFormat.Png);

                var sb = new StringBuilder();
                sb.AppendLine(name + "  최종=" + StageCode.Label(finalStage) + (lastCorrectedFrom != null ? " (보정: " + lastCorrectedFrom + ")" : "")
                    + "  표시중=" + StageCode.Label(shownStage) + "  빌드=" + (curBuild != null ? curBuild.FullName : "없음"));
                foreach (OcrCandidate c in res.Candidates)
                    sb.AppendLine("    [" + c.Variant + "] \"" + c.Text + "\" → " + c.Stage + (c.Weak ? " (글자로만 된 숫자)" : ""));
                File.AppendAllText(Path.Combine(dir, "기록.txt"), sb.ToString(), new UTF8Encoding(true));

                // 너무 많이 쌓이지 않게 최근 200장만 유지
                string[] files = Directory.GetFiles(dir, "*.png");
                if (files.Length > 200)
                {
                    Array.Sort(files);
                    for (int i = 0; i < files.Length - 200; i++) File.Delete(files[i]);
                }
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (tracker.Hunting) EndHunt(); // 사냥 중에 끄면 그때까지 기록 저장
            running = false;
            SaveSettings();
            try { Native.UnregisterHotKey(Handle, HotStart); Native.UnregisterHotKey(Handle, HotEnd); } catch { }
            overlay.Close();
            expOv.Close();
            pic.Close();
            clock.Close();
            todo.Close();
            skillGrid.Close();
            skillPanel.Close();
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (Mutex m = new Mutex(true, "YetbaHyungnoBuildAlimi", out created))
            {
                bool updated = args.Length >= 1 && args[0] == "--updated";
                if (!created && updated)
                {
                    // 업데이트 직후: 옛 프로그램이 꺼질 때까지 기다림
                    try { created = m.WaitOne(15000); } catch (AbandonedMutexException) { created = true; }
                }
                if (!created) { MessageBox.Show("이미 실행 중입니다.", MainForm.AppTitle); return; }
                MainForm.JustUpdated = updated;
                if (updated) MainForm.AddedBuilds = BuildData.AddMissingDefaults(); // 화면 만들기(빌드목록 읽기) 전에
                Updater.Cleanup();
                if (args.Length == 2 && args[0] == "--snap") MainForm.SnapDir = args[1];
                if (args.Length == 2 && args[0] == "--say") // 음성 재생 테스트
                {
                    Voice.Speak(args[1]);
                    Thread.Sleep(3000);
                    return;
                }
                if (args.Length == 2 && args[0] == "--voice-list")
                {
                    // 음성 파일 생성용: "파일이름<TAB>읽을문장" 목록 출력
                    BuildData.Load();
                    var seen = new HashSet<string>();
                    var sb = new StringBuilder();
                    foreach (GroundDef gd in BuildData.Grounds)
                        foreach (BuildDef bd in gd.Builds)
                            foreach (string t in bd.Steps.Values)
                                if (seen.Add(Voice.FileKey(t))) sb.AppendLine(Voice.FileKey(t) + "\t" + Voice.Phrase(t));
                    File.WriteAllText(args[1], sb.ToString(), new UTF8Encoding(false));
                    return;
                }
                Native.MakeDpiAware();
                Theme.Init();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
