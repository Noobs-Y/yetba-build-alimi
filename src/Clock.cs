using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 출력창 왼쪽 위에 붙는 큰 시계 (HH:mm:ss, 굵게). 항상 클릭 통과
    class ClockForm : OverlayForm
    {
        public ClockForm()
        {
            Text = MainForm.AppTitle + " 시계";
            ShowClock = true;  // 1초마다 다시 그림
            MinimumSize = new Size(20, 20);
            locked = true;
        }

        // 출력창 위 왼쪽에 붙임 (위에 자리가 없으면 화면 위 끝)
        public void PlaceAbove(Rectangle r)
        {
            Rectangle wa = Screen.FromRectangle(r).WorkingArea;
            int y = r.Top - Height - Theme.S(6);
            if (y < wa.Top) y = wa.Top;
            Location = new Point(r.Left, y);
            Render();
        }

        protected override void RenderCore()
        {
            if (!locked) Locked = true;
            string txt = DateTime.Now.ToString("HH:mm:ss");
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f * 1.6f;
            Color ca = Theme.Gold, cb = Theme.Orange;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var font = new Font(MainFont.FontFamily, em, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var mb = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(mb))
            {
                // 숫자 폭이 초마다 흔들리지 않게 가장 넓은 모양으로 잼
                SizeF sz = mg.MeasureString("00:00:00", font, 2000, sf);
                float padX = em * 0.45f, padY = em * 0.22f;
                int W = (int)Math.Ceiling(sz.Width + padX * 2 + em * 0.2f), H = (int)Math.Ceiling(sz.Height + padY * 2);
                if (Width != W || Height != H) { Size = new Size(W, H); }
                using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        RectangleF panel = new RectangleF(1, 1, W - 2.5f, H - 2.5f);
                        float rad = em * 0.3f;
                        int a = (int)(BgAlpha * 2.55f);
                        if (a > 0)
                        {
                            using (var b = Theme.Grad(panel, Color.FromArgb(a, Theme.Mix(BgColor, Color.White, 0.07f)), Color.FromArgb(a, BgColor), 90f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(ca, Math.Min(220, a + 60)), Theme.A(cb, Math.Min(220, a + 60)), 0f))
                            using (var p = new Pen(b, Math.Max(1.2f, em * 0.035f))) Theme.StrokeRound(g, panel, rad, p);
                        }
                        float x = (W - sz.Width) / 2f;
                        RectangleF tr = new RectangleF(x, padY + em * 0.02f, sz.Width + em, sz.Height + 4);
                        // 글자마다 고정 칸에 그려서 숫자가 바뀌어도 위치가 안 흔들림
                        float cell = mg.MeasureString("0", font, 2000, sf).Width;
                        float colon = mg.MeasureString(":", font, 2000, sf).Width;
                        using (var path = new GraphicsPath())
                        {
                            float cx = x;
                            foreach (char ch in txt)
                            {
                                float w = ch == ':' ? colon : cell;
                                float cw = mg.MeasureString(ch.ToString(), font, 2000, sf).Width;
                                path.AddString(ch.ToString(), font.FontFamily, (int)FontStyle.Bold, em, new PointF(cx + (w - cw) / 2f, tr.Y), sf);
                                cx += w;
                            }
                            DrawFancyText(g, path, em, Theme.Mix(TextColor, Color.White, 0.45f), TextColor, Color.Empty, tr);
                        }
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
            }
        }
    }
}
