using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 출력창 펫: 출력창 오른쪽 위에 내 캐릭 상반신이 서 있음 (항상 클릭 통과)
    //   그림은 exe 옆 "펫" 폴더의 평소·웃음·잠·놀람.png (기본 그림 4장은 exe 안에도 들어 있어 폴더가 없으면 풀어 둠)
    //   평소: 가끔 "느에엥" / 경험치 오르면 웃음 + "+12,345" / 오래 쉬면 잠 / 보스방이면 놀람
    //   왼쪽에 굴 팻말 (바뀌면 흔들림), 처음 켜질 때 출력창 뒤에서 쑤욱 올라와 "퐁!"
    class PetForm : OverlayForm
    {
        public const string Dir = "펫";
        public static readonly string[] Names = { "평소", "웃음", "잠", "놀람" };
        const int PNormal = 0, PSmile = 1, PSleep = 2, PSurprise = 3;
        const int BaseW = 212, BaseH = 128, PetW = 96, PetH = 122, HideBottom = 10;

        readonly Bitmap[] img = new Bitmap[4];
        readonly Timer timer = new Timer { Interval = 60 };
        readonly Random rnd = new Random();
        int s = 1; // 그림 배율 (픽셀 그림이라 정수배)

        DateTime born = DateTime.MinValue;       // 쑤욱 올라오기 시작
        DateTime smileUntil, surpriseUntil, bubbleUntil, gainAt = DateTime.MinValue, wobbleAt = DateTime.MinValue;
        DateTime lastActive = DateTime.Now, nextChatter;
        string bubble, gainText, sign = "";
        bool boss;
        public int SleepSec = 180;

        public PetForm()
        {
            Text = MainForm.AppTitle + " 펫";
            ShowClock = false;
            MinimumSize = new Size(10, 10);
            locked = true;
            nextChatter = DateTime.Now.AddSeconds(rnd.Next(90, 240));
            timer.Tick += delegate { Tick(); };
        }

        public static string FolderPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Dir); } }

        // "펫" 폴더가 아예 없으면 exe 안에 든 기본 그림 4장을 풀어 둠 (업데이트로 받은 사람도 바로 나오게).
        // 폴더가 있으면 손대지 않음 → 직접 바꾼 그림은 그대로
        public static void SeedDefault()
        {
            try
            {
                string dir = FolderPath;
                if (Directory.Exists(dir)) return;
                var asm = typeof(PetForm).Assembly;
                if (asm.GetManifestResourceStream("pet0.png") == null) return;
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 4; i++)
                    using (Stream s = asm.GetManifestResourceStream("pet" + i + ".png"))
                    using (FileStream f = File.Create(Path.Combine(dir, Names[i] + ".png"))) s.CopyTo(f);
            }
            catch { }
        }

        // 그림 4장 읽기. 하나라도 없으면 false (펫 안 보임)
        public bool LoadImages()
        {
            for (int i = 0; i < 4; i++)
            {
                if (img[i] != null) { img[i].Dispose(); img[i] = null; }
                string p = Path.Combine(FolderPath, Names[i] + ".png");
                if (!File.Exists(p)) continue;
                try { using (var b = new Bitmap(p)) img[i] = new Bitmap(b); } catch { }
            }
            if (HasImages) vis = Middle(img[0]);
            return HasImages;
        }

        public bool HasImages { get { return img[0] != null; } }
        public Bitmap FaceCopy() { return img[0] != null ? new Bitmap(img[0]) : null; } // 미리보기용

        Bitmap Img(int i) { return img[i] ?? img[0]; }

        // anchor = 펫이 올라설 창(출력창)의 화면 위치. 오른쪽 끝을 맞추고 그 위 테두리에 섬
        //   leftLimit = 이보다 왼쪽으로는 안 그림 (시계와 안 겹치게)
        //   avoid = 가리면 안 되는 창(시계) 화면 위치 → 그 자리는 비워 두고 말풍선은 위쪽에
        Rectangle avoidLocal = Rectangle.Empty, lastAnchor, lastAvoid;
        int baseW = BaseW, baseH = BaseH + HideBottom, fxL, fxT; // 펫 그림판 크기, 기린 효과 때문에 왼쪽·위로 넓힌 만큼
        public void Place(Rectangle anchor, Rectangle avoid)
        {
            lastAnchor = anchor; lastAvoid = avoid;
            s = Math.Max(1, (int)Math.Round(Theme.Scale));
            int w = BaseW * s, h = BaseH * s;
            Rectangle b = new Rectangle(anchor.Right - w, anchor.Top - h, w, h);
            avoidLocal = Rectangle.Empty;
            if (!avoid.IsEmpty && avoid.IntersectsWith(b))
            {
                h += 44 * s; // 말풍선·경험치 글자를 시계 위로 올릴 자리
                b = new Rectangle(anchor.Right - w, anchor.Top - h, w, h);
                avoid.Inflate(Theme.S(3), Theme.S(3));
                avoidLocal = new Rectangle(avoid.X - b.X, avoid.Y - b.Y, avoid.Width, avoid.Height);
            }
            h += HideBottom * s; // 아래 창에 상자가 없으니 발끝까지 다 보이게
            baseW = w; baseH = h;
            b.Height = h;

            fxShown = FxOn; fxL = fxT = 0;
            if (fxShown)
            {
                PointF e = FxCenter;
                int z = 2 * s, wa = Screen.FromRectangle(anchor).WorkingArea.Top;
                Func<double, int> up = v => (int)Math.Max(0, Math.Ceiling(v));
                fxT = up(-(e.Y + (KirinFx.KY - 3) * z));
                fxSide = b.Top - fxT < wa; // 머리 위에 자리가 없으면 옆에
                if (fxSide) { fxT = up(-(e.Y + (KirinFx.SideY - 3) * z)); fxL = up(-(e.X + (KirinFx.SideX - 11) * z)); }
                int right = up(e.X + (KirinFx.EX + KirinFx.EW) * z - w), bottom = up(e.Y + (KirinFx.EY + KirinFx.EH) * z - h);
                b = new Rectangle(b.X - fxL, b.Y - fxT, w + fxL + right, h + fxT + bottom);
            }
            Bounds = b;
            Render();
        }

        // ── 사냥 중 기린 효과 ──
        bool hunting, fxShown, fxSide;
        DateTime fxStart, fxEnd = DateTime.MinValue;
        double debugT = -1;
        PointF vis = new PointF(48.5f, 85.5f); // 펫 그림에서 실제로 보이는 곳의 가운데 (96×122 기준)

        bool FxOn { get { return HasImages && KirinFx.Ready && (hunting || DateTime.Now < fxEnd); } }
        PointF FxCenter { get { return new PointF(baseW - (PetW + 6 - vis.X) * s, baseH - (PetH - vis.Y - 2) * s); } }

        // 사냥 시작·종료. 끝나면 하던 한 바퀴만 마저 돌고 사라짐
        public void SetHunting(bool on)
        {
            if (on == hunting) return;
            hunting = on;
            DateTime n = DateTime.Now;
            if (on) { fxStart = n; fxEnd = DateTime.MinValue; }
            else fxEnd = fxStart.AddSeconds(Math.Ceiling((n - fxStart).TotalSeconds / KirinFx.Cycle) * KirinFx.Cycle);
            if (!Visible) return;
            Place(lastAnchor, lastAvoid);
            Kick();
        }

        // 그림에서 투명하지 않은 곳의 가운데
        static PointF Middle(Bitmap b)
        {
            int x0 = b.Width, x1 = -1, y0 = b.Height, y1 = -1;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).A > 40) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            return x1 < 0 ? new PointF(PetW / 2f, PetH / 2f) : new PointF((x0 + x1 + 1) / 2f * PetW / b.Width, (y0 + y1 + 1) / 2f * PetH / b.Height);
        }

        public void PlayEntrance()
        {
            born = DateTime.Now;
            smileUntil = born.AddSeconds(2.6);
            lastActive = DateTime.Now;
            timer.Interval = 60; timer.Start();
            Render();
        }

        public void Activity()
        {
            bool wasAsleep = Asleep;
            lastActive = DateTime.Now;
            if (wasAsleep) Render();
        }

        public void Gain(long amount)
        {
            Activity();
            if ((DateTime.Now - gainAt).TotalSeconds < 8) return; // 너무 자주는 안 함
            gainAt = DateTime.Now;
            gainText = "+" + amount.ToString("N0");
            smileUntil = gainAt.AddSeconds(2.4);
            Say("느에엥~♪", 2.4);
            Kick();
        }

        public void SetSign(string text, bool isBoss)
        {
            text = text ?? "";
            if (text != sign)
            {
                bool had = sign.Length > 0;
                sign = text;
                if (had && text.Length > 0) wobbleAt = DateTime.Now;
            }
            if (isBoss && !boss)
            {
                surpriseUntil = DateTime.Now.AddSeconds(3.5);
                Say("느에엥?!", 3);
                wobbleAt = DateTime.Now;
            }
            boss = isBoss;
            Kick();
        }

        // 스냅 확인용: 0 평소+말풍선 / 1 웃음+경험치 / 2 잠 / 3 보스방 놀람 / 4 올라오는 중 / 5 퐁 / 6 사냥 중 기린
        public void DebugState(int k)
        {
            DateTime n = DateTime.Now;
            born = n.AddSeconds(-10); smileUntil = surpriseUntil = bubbleUntil = gainAt = wobbleAt = DateTime.MinValue;
            bubble = null; boss = false; lastActive = n;
            if (k == 0) Say("느에엥", 4);
            if (k == 1) { gainAt = n.AddSeconds(-0.6); gainText = "+12,345"; smileUntil = n.AddSeconds(2); Say("느에엥~♪", 2); }
            if (k == 2) { lastActive = n.AddSeconds(-SleepSec - 5); Say("느에엥…", 4); }
            if (k == 3) { boss = true; surpriseUntil = n.AddSeconds(3); Say("느에엥?!", 3); }
            if (k == 4) born = n.AddSeconds(-0.35);
            hunting = k == 6; debugT = k == 6 ? 1.1 : -1; fxEnd = DateTime.MinValue; if (fxShown != FxOn) Place(lastAnchor, lastAvoid);
            if (k == 5) { born = n.AddSeconds(-1.0); smileUntil = n.AddSeconds(2); }
            timer.Stop();
            Render();
        }

        void Say(string t, double sec) { bubble = t; bubbleUntil = DateTime.Now.AddSeconds(sec); }

        void Kick() { timer.Interval = 60; if (!timer.Enabled) timer.Start(); Render(); }

        bool Asleep { get { return (DateTime.Now - lastActive).TotalSeconds > SleepSec; } }

        bool Busy
        {
            get
            {
                DateTime n = DateTime.Now;
                return (n - born).TotalSeconds < 3 || n < smileUntil || n < surpriseUntil || n < bubbleUntil
                    || (n - gainAt).TotalSeconds < 2.6 || (n - wobbleAt).TotalSeconds < 1.2;
            }
        }

        void Tick()
        {
            if (!Visible) { timer.Stop(); return; }
            DateTime n = DateTime.Now;
            if (n >= nextChatter)
            {
                nextChatter = n.AddSeconds(rnd.Next(150, 360));
                if (!Asleep && n >= bubbleUntil) Say("느에엥", 4);
            }
            if (Asleep && bubble == null && (n - lastActive).TotalSeconds < SleepSec + 1.5) Say("느에엥…", 4);
            if (n >= bubbleUntil) bubble = null;
            if (fxShown && !FxOn) { Place(lastAnchor, lastAvoid); return; } // 효과 끝 → 창을 원래 크기로
            timer.Interval = FxOn ? 50 : Busy ? 60 : 500; // 쉴 땐 천천히 (자는 숨쉬기·살랑)
            Render();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) { timer.Interval = 60; timer.Start(); } else timer.Stop();
        }

        static double Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return 1 - Math.Pow(1 - t, 3); }

        protected override void RenderCore()
        {
            if (!locked) Locked = true;
            int W = Width, H = Height;
            if (W < 4 || H < 4) return;
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.TranslateTransform(fxL, fxT);
                    if (HasImages) Draw(g, baseW, baseH);
                }
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }

        void Draw(Graphics g, int W, int H)
        {
            DateTime n = DateTime.Now;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            double ft = debugT >= 0 ? debugT : (n - fxStart).TotalSeconds % KirinFx.Cycle;
            PointF fe = FxCenter;
            if (fxShown) KirinFx.Back(g, fe.X, fe.Y, 2 * s, ft, fxSide);

            // 표정
            int face = PNormal;
            if (n < surpriseUntil) face = PSurprise;
            else if (n < smileUntil) face = PSmile;
            else if (Asleep) face = PSleep;
            else if (boss) face = PSurprise;

            // 쑤욱 올라오기 + "퐁" 살짝 튐
            double age = (n - born).TotalSeconds;
            int drop = 0;
            if (age < 0.9) drop = (int)Math.Round((PetH + 10) * (1 - Ease(age / 0.9)));
            else if (age < 1.15) drop = -(int)Math.Round(3 * Math.Sin((age - 0.9) / 0.25 * Math.PI));
            if (face == PSleep) drop += ((int)(n.Ticks / TimeSpan.TicksPerMillisecond / 1000) % 2) * 2; // 자면서 들썩

            int px = W - (PetW + 6) * s, py = H - PetH * s + drop * s;
            g.SetClip(new Rectangle(0, 0, W, H));
            bool high = false; // 시계가 왼쪽 아래를 차지하면 말풍선·경험치 글자를 위쪽에
            if (!avoidLocal.IsEmpty) { g.ExcludeClip(avoidLocal); high = avoidLocal.Top < H && avoidLocal.Right > px - 110 * s; }

            // 팻말 (펫 뒤, 왼쪽). 기린이 도는 동안은 겹쳐서 안 그림 (굴 번호는 출력창 동그라미에 있음)
            if (sign.Length > 0 && !fxShown)
            {
                double wt = (n - wobbleAt).TotalSeconds;
                float tilt = wt < 1.2 ? (float)(16 * Math.Sin(wt * Math.PI * 4) * (1 - wt / 1.2)) : 0f;
                int sx = px - 34 * s, sy = py + 6 * s;
                if (face == PSurprise) { sx -= 26 * s; sy -= 14 * s; }
                if (face == PSmile) sx -= 22 * s;
                DrawSign(g, sign, sx, sy, H + 12 * s, tilt);
            }

            Bitmap pet = Img(face);
            g.DrawImage(pet, px, py, PetW * s, PetH * s);
            if (fxShown)
            {
                Region clip = g.Clip;
                g.ResetClip();
                KirinFx.Front(g, fe.X, fe.Y, 2 * s, ft);
                g.Clip = clip; clip.Dispose();
            }

            // "퐁!" + 반짝
            if (age >= 0.85 && age < 2.4)
            {
                int u = 52 * s;
                Spark(g, px + 8 * s, py + u + 2 * s, 6 * s); Spark(g, px + 90 * s, py + u + 8 * s, 5 * s);
                Spark(g, px + 16 * s, py + u + 40 * s, 4 * s); Spark(g, px + 84 * s, py + u + 44 * s, 4 * s);
                using (var f = new Font(Theme.FontName, 15f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                    Outlined(g, "퐁!", f, Color.FromArgb(255, 245, 200), px + 66 * s, py + 14 * s, 255);
            }

            // 떠오르는 +경험치
            double gt = (n - gainAt).TotalSeconds;
            if (gainText != null && gt < 2.6)
            {
                int a = (int)(255 * Math.Max(0, Math.Min(1, (2.6 - gt) / 0.9)));
                using (var f = new Font(Theme.FontName, 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    float tw = g.MeasureString(gainText, f).Width;
                    if (high) Outlined(g, gainText, f, Color.FromArgb(255, 214, 90), Math.Max(2, px - tw - 30 * s), py + (-22 - (float)gt * 10) * s, a);
                    else Outlined(g, gainText, f, Color.FromArgb(255, 214, 90), Math.Max(2, px - tw + 4 * s), py + (60 - (float)gt * 18) * s, a);
                }
            }

            // 말풍선
            if (bubble != null)
                using (var f = new Font(Theme.FontName, 12f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    if (high) Bubble(g, bubble, f, Math.Min(px + 4 * s, W - g.MeasureString(bubble, f).Width - 20 * s), py - 40 * s, px + 46 * s, py + 30 * s);
                    else Bubble(g, bubble, f, px - 44 * s + (face == PSurprise ? -40 * s : 0), py + (face == PSurprise ? 92 : 70) * s, px + 26 * s, py + 108 * s);
                }
            g.ResetClip();
        }

        void DrawSign(Graphics g, string text, int x, int y, int stickBottom, float tilt)
        {
            using (var f = new Font(Theme.FontName, 12f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, f);
                int w = (int)sz.Width + 14 * s, h = 26 * s;
                if (x < 2 * s) x = 2 * s;
                GraphicsState st = g.Save();
                g.TranslateTransform(x + w / 2f, stickBottom); g.RotateTransform(tilt); g.TranslateTransform(-(x + w / 2f), -stickBottom);
                var smooth = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
                using (var dk = new SolidBrush(Color.FromArgb(60, 35, 15)))
                using (var stick = new SolidBrush(Color.FromArgb(110, 70, 35)))
                {
                    g.FillRectangle(dk, x + w / 2 - 3 * s, y + h - 2 * s, 6 * s, stickBottom - y - h + 2 * s);
                    g.FillRectangle(stick, x + w / 2 - 2 * s, y + h - 2 * s, 4 * s, stickBottom - y - h + 2 * s);
                    g.FillRectangle(dk, x - 2 * s, y - 2 * s, w + 4 * s, h + 4 * s);
                }
                using (var wood = new LinearGradientBrush(new Rectangle(x, y, w, h), Color.FromArgb(205, 150, 90), Color.FromArgb(165, 110, 60), 90f))
                    g.FillRectangle(wood, x, y, w, h);
                using (var ln = new Pen(Color.FromArgb(70, 90, 55, 25), s))
                {
                    g.DrawLine(ln, x + 2 * s, y + 9 * s, x + w - 3 * s, y + 9 * s);
                    g.DrawLine(ln, x + 2 * s, y + 18 * s, x + w - 3 * s, y + 18 * s);
                }
                using (var nail = new SolidBrush(Color.FromArgb(90, 80, 70)))
                {
                    g.FillRectangle(nail, x + 3 * s, y + 3 * s, 2 * s, 2 * s);
                    g.FillRectangle(nail, x + w - 5 * s, y + 3 * s, 2 * s, 2 * s);
                }
                g.SmoothingMode = smooth;
                using (var b = new SolidBrush(Color.FromArgb(55, 30, 10))) g.DrawString(text, f, b, x + 7 * s, y + 3 * s);
                g.Restore(st);
            }
        }

        static void Spark(Graphics g, int x, int y, int r)
        {
            int t = Math.Max(3, r / 2);
            using (var yb = new SolidBrush(Color.FromArgb(255, 236, 140)))
            {
                g.FillRectangle(yb, x - t / 2, y - r, t, r * 2 + 1);
                g.FillRectangle(yb, x - r, y - t / 2, r * 2 + 1, t);
            }
            using (var wb = new SolidBrush(Color.White)) g.FillRectangle(wb, x - t / 2, y - t / 2, t, t);
        }

        static void Outlined(Graphics g, string t, Font f, Color c, float x, float y, int a)
        {
            using (var ol = new SolidBrush(Color.FromArgb((int)(a * 0.85), 40, 25, 10)))
                foreach (var d in new[] { new PointF(-1, 0), new PointF(1, 0), new PointF(0, -1), new PointF(0, 1), new PointF(1, 1) })
                    g.DrawString(t, f, ol, x + d.X * Math.Max(1, f.Size / 12), y + d.Y * Math.Max(1, f.Size / 12));
            using (var b = new SolidBrush(Color.FromArgb(a, c))) g.DrawString(t, f, b, x, y);
        }

        void Bubble(Graphics g, string text, Font f, float rx, float ry, float tx, float ty)
        {
            SizeF sz = g.MeasureString(text, f);
            float bw = sz.Width + 16 * s, bh = sz.Height + 8 * s, r = 9 * s;
            if (rx < 2) rx = 2;
            using (var path = new GraphicsPath())
            using (var tail = new GraphicsPath())
            using (var fill = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
            using (var pen = new Pen(Color.FromArgb(60, 40, 50), 2 * s))
            using (var tb = new SolidBrush(Color.FromArgb(50, 35, 45)))
            {
                path.AddArc(rx, ry, r * 2, r * 2, 180, 90); path.AddArc(rx + bw - r * 2, ry, r * 2, r * 2, 270, 90);
                path.AddArc(rx + bw - r * 2, ry + bh - r * 2, r * 2, r * 2, 0, 90); path.AddArc(rx, ry + bh - r * 2, r * 2, r * 2, 90, 90);
                path.CloseFigure();
                tail.AddPolygon(new[] { new PointF(rx + bw - 22 * s, ry + bh - 2 * s), new PointF(rx + bw - 8 * s, ry + bh - 2 * s), new PointF(tx, ty) });
                g.FillPath(fill, tail); g.DrawPath(pen, tail); g.FillPath(fill, path); g.DrawPath(pen, path);
                g.FillRectangle(fill, rx + bw - 21 * s, ry + bh - 4 * s, 12 * s, 4 * s);
                g.DrawString(text, f, tb, rx + 8 * s, ry + 4 * s);
            }
        }
    }

    // ── 메인 창: 펫 연결 ──
    partial class MainForm
    {
        readonly PetForm pet = new PetForm();
        bool petShow = true, petEntered;

        void BuildPetUi()
        {
            overlay.LocationChanged += delegate { PlacePet(); };
            overlay.SizeChanged += delegate { PlacePet(); };
            overlay.VisibleChanged += delegate { UpdatePet(); };
            clock.SizeChanged += delegate { PlacePet(); };
        }

        void InitPet()
        {
            PetForm.SeedDefault();
            pet.LoadImages();
            tPet.SetSub(pet.HasImages ? PetSub : PetNone);
            UpdatePet();
            Invalidate(false);
        }

        void UpdatePet()
        {
            if (!IsHandleCreated) return;
            bool want = petShow && overlay.Visible && pet.HasImages;
            if (want && !pet.Visible)
            {
                pet.CaptureVisible = overlay.CaptureVisible;
                pet.Show();
                PlacePet();
                pet.SetHunting(tracker.Hunting);
                // 펫은 글자 창들 뒤로 (고리·구름이 글자를 덮지 않게)
                foreach (Form f in new Form[] { overlay, clock, killForm, ytMini }) if (f.Visible) Native.SetWindowPos(f.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
                PetSync();
                if (!petEntered) { petEntered = true; pet.PlayEntrance(); }
            }
            else if (!want && pet.Visible) pet.Hide();
        }

        void PlacePet()
        {
            if (!pet.Visible) return;
            Rectangle ob = StagePics.RealBounds(overlay);
            Rectangle anchor = YtMiniAnchor(ob);
            if (killForm.Visible && !killMoved) // 처치 수가 시계 줄 오른쪽에 있으면 그 위에 섬
            {
                int top = Math.Min(anchor.Top, StagePics.RealBounds(killForm).Top + Theme.S(2));
                anchor = Rectangle.FromLTRB(anchor.Left, top, anchor.Right, anchor.Bottom);
            }
            pet.Place(anchor, clock.Visible ? StagePics.RealBounds(clock) : Rectangle.Empty);
        }

        // 지금 굴 → 팻말 글자 (이름 맵은 빌드 칸 글자: 해골왕 등)
        void PetSync()
        {
            if (!pet.Visible) return;
            bool valid = curBuild != null && curBuild.Has(shownStage);
            string text = "";
            bool named = false;
            if (valid)
            {
                named = StageCode.IsNamed(shownStage);
                text = named ? (curBuild.Get(shownStage) ?? StageCode.Title(shownStage)) : StageCode.Title(shownStage);
                if (text.Length > 8) text = text.Substring(0, 8);
            }
            pet.SetSign(text, named);
        }

        void PetExp(long before, long after)
        {
            if (!pet.Visible) return;
            if (before >= 0 && after > before) pet.Gain(after - before);
        }

        void PetActivity() { if (pet.Visible) pet.Activity(); }

        // --snap: 펫 · 미니 플레이어 · 유튜브 화면 확인용 그림
        void DebugSnapExtras()
        {
            Func<Rectangle, string, bool> grab = delegate(Rectangle u, string name)
            {
                for (int i = 0; i < 8; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                using (Bitmap b = new Bitmap(u.Width, u.Height))
                {
                    using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(u.Location, Point.Empty, u.Size);
                    b.Save(Path.Combine(SnapDir, name));
                }
                return true;
            };
            overlay.CaptureVisible = true; SyncExp();
            overlay.Location = new Point(420, 380); overlay.Visible = true;
            pet.CaptureVisible = true; clock.CaptureVisible = true;
            petShow = true; petEntered = true;
            pet.LoadImages();
            UpdateClock(); UpdatePet(); PlaceClock(); PlacePet();
            string[] names = { "pet_normal.png", "pet_smile.png", "pet_sleep.png", "pet_boss.png", "pet_rise.png", "pet_pong.png", "pet_hunt.png" };
            for (int k = 0; k < names.Length; k++)
            {
                if (k == 3)
                {
                    GroundDef raid = BuildData.FindGround("레이드");
                    if (raid != null) { curGround = raid; curBuild = raid.Builds[0]; var rk = new List<int>(curBuild.Steps.Keys); shownStage = rk[rk.Count - 1]; RefreshAll(); }
                }
                pet.DebugState(k);
                Rectangle u = Rectangle.Union(StagePics.RealBounds(overlay), StagePics.RealBounds(pet));
                u = Rectangle.Union(u, StagePics.RealBounds(clock));
                u.Inflate(8, 8);
                grab(u, names[k]);
            }
            File.WriteAllText(Path.Combine(SnapDir, "pet_info.txt"), "has=" + pet.HasImages + " vis=" + pet.Visible + " pet=" + pet.Bounds + " ov=" + overlay.Bounds + " clock=" + clock.Bounds, Encoding.UTF8);
            // 미니 플레이어 (소리만)
            ytItems.Clear();
            ytItems.Add(new YtItem { Id = "aaaaaaaaaaa", Title = "비 오는 날 듣기 좋은 노래 모음", Seconds = 3725, Video = false });
            ytItems.Add(new YtItem { Id = "bbbbbbbbbbb", Title = "[MV] 신나는 사냥 BGM", Seconds = 214, Video = false });
            ytItems.Add(new YtItem { Id = "ccccccccccc", Title = "", Seconds = 0, Video = true });
            ytCur = 1; ytPlaying = true; ytAt = 83; ytDur = 214; ytList.Current = 1; ytList.CurrentPlaying = true;
            ytMini.Title = ytItems[1].Title; ytMini.Playing = true;
            ytMini.MainFont = overlay.MainFont; ytMini.TextColor = overlay.TextColor; ytMini.BgColor = overlay.BgColor; ytMini.BgAlpha = overlay.BgAlpha;
            ytMini.CaptureVisible = true;
            ytMini.Show(); YtPlaceMini();
            pet.DebugState(0);
            {
                Rectangle u = Rectangle.Union(StagePics.RealBounds(overlay), StagePics.RealBounds(pet));
                u = Rectangle.Union(u, StagePics.RealBounds(clock)); u = Rectangle.Union(u, StagePics.RealBounds(ytMini));
                u.Inflate(8, 8);
                grab(u, "mini_player.png");
            }
            ytMini.Hide(); PlaceClock(); PlacePet();
            ShowPage(PYt); Application.DoEvents();
            using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "page_youtube.png")); }
            ShowPage(POut); Application.DoEvents();
            using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "page_out.png")); }
            ShowPage(PRecog); Application.DoEvents();
            using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(Path.Combine(SnapDir, "page_recog.png")); }
            // 알림 화면: 전부 켠 모습 / 크게 / 하나만, 출력창 화면: 메뉴·꺼짐
            ShowPage(PVoice);
            tMagiVoice.Checked = tMagiNum.Checked = tMagiBar.Checked = tMagiParty.Checked = true;
            // 실제로 창에 그려진 모습 그대로 (DrawToBitmap은 겹친 버튼 순서가 거꾸로 나옴)
            Action<Control, string> shotOf = delegate(Control c, string n)
            {
                for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                using (Bitmap b = new Bitmap(c.Width, c.Height))
                {
                    using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); Native.PrintWindow(c.Handle, dc, 2); g.ReleaseHdc(dc); }
                    b.Save(Path.Combine(SnapDir, n));
                }
            };
            Action<string> shotPage = delegate(string n) { shotOf(this, n); };
            shotPage("page_alarm_all.png");
            ZoomMagi(false, 200); ZoomMagi(true, 200); tMagiParty.Checked = false; shotPage("page_alarm_big.png");
            ZoomMagi(false, 100); ZoomMagi(true, 100); cMagi.Checked = false; shotPage("page_alarm_par.png");
            cMagi.Checked = true; tMagiVoice.Checked = tMagiNum.Checked = tMagiBar.Checked = false;
            ShowPage(POut); tShow.Checked = false; shotPage("page_out_off.png"); tShow.Checked = true;
            shotPage("page_out_on.png"); ShowSkillMenu(); shotOf(skillMenu, "page_out_menu.png"); skillMenu.Close();
            ytItems.Clear(); ytCur = -1; ytPlaying = false;
            pet.Hide();
            SelectGround(BuildData.Grounds[0]);
        }
    }
}
