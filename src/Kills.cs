using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace BuildAlimi
{
    // ── 상태창의 "몬스터 처치: 203마리" 줄 읽기 (OCR 안 씀, 게임 글꼴 그림과 비교) ──
    //   줄 찾기·숫자 비교는 차원의조각(ShardOcr)과 같이 씀. 바탕·글씨 색과 앞뒤 글자 그림만 다름
    public static class KillOcr
    {
        // "몬스터 처치:" 136×22, "마" 20×22 (반 칸 단위). 상태창 캡처(203마리)에서 뽑음
        const string PrefixHex = "3fffc0001000ffe0400000fe0e007e04003fffc0001000ffe0400000fe0e007e04003800c0001000c000400000000c00000400380040001000c000400000000400000400380040001800c00040000fffc40fffc400380040001800c00040000fffc40fffc4003fffe000ec00c000c000003004003004003fffc000ec00c001c00000300400300400003000030300ffcfc00000300400300400003000030380ffcfc00000300c003004000030003c00f0c000c0000030fc003004000030003c00f0c00040000030fc00300400fffff0000000c0004000004e04004e0400fffff0000000c0004000004e04004e0400000000000000c0004000006e04004e0400000000000000c0004000006e0c004e0c00380000000000c000400003830c03810c00380000000000c000400003810c03810c00380000fffff0fff040000c00cc0c00cc00380c00fffff0fff040000c00cc0c00cc003fffc00000000000400000000c00000c003fffc00000000000400000000400000400";
        const string UnitHex = "fff0cfff0cc030cc030cc030cc030cc030cc030cc038cc038cc030fc030fc030cc030cc030cc030cc030cc030cfff0cfff0c0000c0000c";
        static readonly ShardOcr.LineSpec spec = new ShardOcr.LineSpec
        {
            Prefix = ShardOcr.FromHex(PrefixHex, 136, 22), Unit = ShardOcr.FromHex(UnitHex, 20, 22),
            FirstDigit = 78.0, Advance = 6.0, Status = true
        };

        // 맨 아래(가장 새) 처치 줄의 숫자. 없거나 애매하면 -1
        public static int Read(Bitmap src, StringBuilder log) { return ShardOcr.Read(src, spec, log); }

        // 게임 화면에서 상태창이 있는 쪽 (오른쪽 아래)
        public static Rectangle Area(Rectangle game)
        {
            int x = game.Width * 55 / 100, y = game.Height / 2;
            return new Rectangle(game.X + x, game.Y + y, game.Width - x, game.Height - y);
        }
    }

    // ── 지금 처치 수 (화면 스레드에서만 사용). 규칙은 사용자가 쓰던 균열 카운터와 같음 ──
    //   +1~+10: 바로 인정 / 처음 값·크게 늘어남·-1~-10(죽으면 깎임): 두 번 연속 / 더 크게 줄어듦(새 균열): 세 번 연속
    public class KillTracker
    {
        public int Value = -1;      // -1 = 아직 안 뜸
        int cand = -1, candCount;

        public void Reset() { Value = -1; cand = -1; candCount = 0; }

        // v = 읽은 숫자 (-1 = 안 보임). 표시가 바뀌면 true
        public bool Feed(int v)
        {
            if (v < 0 || v == Value) { cand = -1; candCount = 0; return false; }
            if (v == cand) candCount++; else { cand = v; candCount = 1; }
            int need = Value < 0 ? 2 : v > Value && v <= Value + 10 ? 1 : v > Value - 11 ? 2 : 3;
            if (candCount < need) return false;
            Value = v; cand = -1; candCount = 0;
            return true;
        }

        public string Text { get { return Value < 0 ? "처치 대기중" : Value.ToString("#,0") + "마리 처치"; } }

        // 균열 빌드인지 (사냥터 이름에 "균열"이 들어가면)
        public static bool IsRift(string ground) { return ground != null && ground.Contains("균열"); }
    }

    // "203마리 처치" 크게 보이는 창. 고정을 풀면 끌어서 옮김
    class KillForm : OverlayForm
    {
        public KillTracker Kills;

        public KillForm()
        {
            Text = MainForm.AppTitle + " 처치 수";
            ShowClock = false;
            MinimumSize = new Size(20, 20);
            locked = true;
        }

        public void PlaceAbove(Rectangle r)
        {
            Rectangle wa = System.Windows.Forms.Screen.FromRectangle(r).WorkingArea;
            int y = r.Top - Height - Theme.S(6);
            if (y < wa.Top) y = wa.Top;
            Location = new Point(r.Left, y);
            Render();
        }

        protected override void RenderCore()
        {
            string txt = Kills != null ? Kills.Text : "";
            bool on = Kills != null && Kills.Value >= 0;
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f * 1.6f;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var font = new Font(MainFont.FontFamily, em, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var mb = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(mb))
            {
                SizeF sz = mg.MeasureString(txt, font, 2000, sf);
                float padX = em * 0.45f, padY = em * 0.22f;
                int W = (int)Math.Ceiling(sz.Width + padX * 2 + em * 0.2f), H = (int)Math.Ceiling(sz.Height + padY * 2);
                if (Width != W || Height != H) Size = new Size(W, H);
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
                        if (!locked) a = Math.Max(a, 40); // 투명하면 마우스로 못 잡음
                        if (a > 0)
                        {
                            using (var b = Theme.Grad(panel, Color.FromArgb(a, Theme.Mix(BgColor, Color.White, 0.07f)), Color.FromArgb(a, BgColor), 90f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(Theme.Gold, Math.Min(220, a + 60)), Theme.A(Theme.Orange, Math.Min(220, a + 60)), 0f))
                            using (var p = new Pen(b, Math.Max(1.2f, em * 0.035f)))
                            {
                                if (!locked) p.DashStyle = DashStyle.Dash;
                                Theme.StrokeRound(g, panel, rad, p);
                            }
                        }
                        RectangleF tr = new RectangleF((W - sz.Width) / 2f, padY + em * 0.02f, sz.Width + em, sz.Height + 4);
                        using (var path = TextPath(txt, font, em, tr, sf))
                        {
                            Color c = on ? TextColor : Theme.Mix(TextColor, Color.Gray, 0.6f);
                            DrawFancyText(g, path, em, Theme.Mix(c, Color.White, 0.45f), c, Color.Empty, tr);
                        }
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
            }
        }
    }
}