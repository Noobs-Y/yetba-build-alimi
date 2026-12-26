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
            int y = r.Top - Height - Theme.S(4);
            if (y < wa.Top) y = wa.Top;
            Location = new Point(r.Left, y);
            Render();
        }

        protected override void RenderCore()
        {
            if (!locked) Locked = true;
            string txt = DateTime.Now.ToString("HH:mm:ss");
            float u = Deco.Unit(MainFont, 0, 0);
            FontFamily ff = MainFont.FontFamily;
            const float px = 27;
            // 글자마다 고정 칸에 그려서 숫자가 바뀌어도 위치가 안 흔들림
            float cell = Deco.Width(ff, "0", px), colon = Deco.Width(ff, ":", px);
            int W = (int)Math.Ceiling((cell * 6 + colon * 2 + 20) * u), H = (int)Math.Ceiling(42 * u);
            if (Width != W || Height != H) Size = new Size(W, H);
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    DrawBack(g, W, H, false, 0, false);
                    g.ScaleTransform(u, u);
                    float x = 10;
                    FontStyle fs = ff.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : ff.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Italic;
                    using (var path = new GraphicsPath(FillMode.Winding))
                    {
                        float top = 31 - ff.GetCellAscent(fs) * px / ff.GetEmHeight(fs);
                        foreach (char ch in txt)
                        {
                            float w = ch == ':' ? colon : cell;
                            path.AddString(ch.ToString(), ff, (int)fs, px, new PointF(x + (w - Deco.Width(ff, ch.ToString(), px)) / 2f, top), StringFormat.GenericTypographic);
                            x += w;
                        }
                        Deco.Paint(g, path, px, MainColor, new RectangleF(0, 4, 100, px * 1.25f));
                    }
                }
                Finish(bmp);
            }
        }
    }
}
