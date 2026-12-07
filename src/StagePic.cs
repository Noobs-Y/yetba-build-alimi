using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 굴 그림: exe 옆 "굴그림\사냥터\9.png" (없으면 "굴그림\9.png")를 출력창 옆에 띄움
    static class StagePics
    {
        public static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr h, out RECT r);
        struct RECT { public int L, T, R, B; }

        // UpdateLayeredWindow로 크기가 바뀐 창은 Form.Bounds가 옛 크기라 실제 창 크기를 읽음
        public static Rectangle RealBounds(Form f)
        {
            RECT r;
            if (f.IsHandleCreated && GetWindowRect(f.Handle, out r)) return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            return f.Bounds;
        }

        public static string Root { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "굴그림"); } }

        static string Clean(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }

        public static string GroundDir(string ground)
        {
            return string.IsNullOrEmpty(ground) ? Root : Path.Combine(Root, Clean(ground));
        }

        // 사냥터 폴더 → 굴그림 폴더 순서로, "9.png" 또는 "9굴.png"
        // 흉노족5-2 (코드 5002) 는 "5-2.png"·"5-2굴.png", plainToo 면 그다음 "2.png"·"2굴.png" 도 찾음
        public static string Find(string ground, int stage, bool plainToo)
        {
            if (stage < 0) return null;
            try
            {
                var names = new List<string>();
                string lb = StageCode.Label(stage);
                names.Add(lb); names.Add(lb + "굴");
                if (stage >= 1000 && plainToo) { string x = StageCode.X(stage).ToString(); names.Add(x); names.Add(x + "굴"); }
                string[] dirs = { GroundDir(ground), Root };
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string name in names)
                        foreach (string ext in Exts)
                        {
                            string p = Path.Combine(d, name + ext);
                            if (File.Exists(p)) return p;
                        }
                }
            }
            catch { }
            return null;
        }

        static string cachePath;
        static DateTime cacheTime;
        static Bitmap cacheBmp;

        // 파일을 잠그지 않게 복사해서 읽음 (사용자가 그림을 바꿔 저장해도 됨)
        public static Bitmap Load(string path)
        {
            if (path == null) return null;
            try
            {
                DateTime t = File.GetLastWriteTimeUtc(path);
                if (path == cachePath && t == cacheTime && cacheBmp != null) return cacheBmp;
                Bitmap bmp;
                using (var ms = new MemoryStream(File.ReadAllBytes(path)))
                using (var img = Image.FromStream(ms))
                    bmp = new Bitmap(img);
                if (cacheBmp != null) cacheBmp.Dispose();
                cachePath = path; cacheTime = t; cacheBmp = bmp;
                return bmp;
            }
            catch { return null; }
        }
    }

    // 출력창 옆에 붙는 굴 그림 창 (항상 클릭 통과, 캡처 제외는 출력창 설정을 따름)
    class StagePicForm : Form
    {
        public const int SideRight = 0, SideLeft = 1, SideBelow = 2;
        public static readonly int[] Sizes = { 160, 240, 340, 460 };
        public static readonly string[] SizeNames = { "작게", "보통", "크게", "아주 크게" };
        public static readonly int[] Alphas = { 100, 85, 70, 50 };
        public static readonly string[] SideNames = { "출력창 오른쪽", "출력창 왼쪽", "출력창 아래" };

        public int Side = SideRight, SizeIndex = 1, Alpha = 100;
        public Color BgColor = Color.FromArgb(12, 13, 20);
        public string Label;
        public string DebugSavePath;
        Bitmap pic;

        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;

        public StagePicForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = MainForm.AppTitle + " 굴 그림";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        bool captureVisible;
        public bool CaptureVisible
        {
            get { return captureVisible; }
            set { captureVisible = value; if (IsHandleCreated) ApplyCapture(); }
        }

        void ApplyCapture()
        {
            try { Native.SetWindowDisplayAffinity(Handle, captureVisible ? 0u : 0x11u); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyCapture();
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        public bool HasPic { get { return pic != null; } }

        public void SetPic(Bitmap b) { pic = b; }

        // 그림 크기 (긴 쪽이 Sizes 기준, 작은 그림은 키우지 않음)
        Size PicSize()
        {
            int max = Theme.S(Sizes[Math.Max(0, Math.Min(Sizes.Length - 1, SizeIndex))]);
            float k = Math.Min(1f, max / (float)Math.Max(pic.Width, pic.Height));
            if (Math.Max(pic.Width, pic.Height) < max / 2) k = max / 2f / Math.Max(pic.Width, pic.Height); // 너무 작은 그림은 절반 크기까지는 키움
            return new Size(Math.Max(8, (int)(pic.Width * k)), Math.Max(8, (int)(pic.Height * k)));
        }

        // 출력창 위치 기준으로 자리 잡고 다시 그림
        public void Place(Rectangle anchor)
        {
            if (pic == null) return;
            Size ps = PicSize();
            int pad = Theme.S(5), gap = Theme.S(6);
            int labelH = string.IsNullOrEmpty(Label) ? 0 : Theme.S(20);
            int w = ps.Width + pad * 2, h = ps.Height + pad * 2 + labelH;
            Point p;
            if (Side == SideLeft) p = new Point(anchor.Left - gap - w, anchor.Top);
            else if (Side == SideBelow) p = new Point(anchor.Left, anchor.Bottom + gap);
            else p = new Point(anchor.Right + gap, anchor.Top);
            Bounds = new Rectangle(p, new Size(w, h));
            Render(w, h, ps, pad, labelH);
        }

        void Render(int w, int h, Size ps, int pad, int labelH)
        {
            if (!IsHandleCreated) return;
            try
            {
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.Clear(Color.Transparent);
                        int a = (int)(Alpha * 2.55f);
                        RectangleF panel = new RectangleF(0.5f, 0.5f, w - 1.5f, h - 1.5f);
                        float rad = Theme.S(8);
                        using (var b = new SolidBrush(Color.FromArgb(a * 200 / 255, BgColor))) Theme.FillRound(g, panel, rad, b);
                        if (labelH > 0)
                            using (var f = new Font(Theme.FontName, labelH * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (var tb = new SolidBrush(Color.FromArgb(a, 235, 235, 240)))
                                g.DrawString(Label, f, tb, pad + 2, pad + (labelH - f.Height) / 2f + 1);
                        var dst = new Rectangle(pad, pad + labelH, ps.Width, ps.Height);
                        using (var ia = new ImageAttributes())
                        {
                            var cm = new ColorMatrix { Matrix33 = Alpha / 100f };
                            ia.SetColorMatrix(cm);
                            ia.SetWrapMode(WrapMode.TileFlipXY); // 가장자리 번짐 방지
                            g.DrawImage(pic, dst, 0, 0, pic.Width, pic.Height, GraphicsUnit.Pixel, ia);
                        }
                        using (var pn = new Pen(Color.FromArgb(a * 60 / 255, 255, 255, 255), 1f))
                            Theme.StrokeRound(g, panel, rad, pn);
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
            }
            catch { }
        }

        void Push(Bitmap bmp)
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
