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

    // "처치 203" 창. 시계 줄 오른쪽 끝에 붙음. 고정을 풀면 끌어서 옮김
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

        // 출력창(또는 미니 플레이어) 위, 시계와 같은 줄 오른쪽 끝. 시계와 겹치면 시계 위로
        public void PlaceRow(Rectangle r, Rectangle clock)
        {
            Rectangle wa = System.Windows.Forms.Screen.FromRectangle(r).WorkingArea;
            var b = new Rectangle(Math.Max(r.Left, r.Right - Width), clock.IsEmpty ? r.Top - Height - Theme.S(4) : clock.Bottom - Height, Width, Height);
            if (!clock.IsEmpty && b.IntersectsWith(clock)) b.Y = clock.Top - Height;
            if (b.Y < wa.Top) b.Y = wa.Top;
            Location = b.Location;
            Render();
        }

        protected override void RenderCore()
        {
            bool on = Kills != null && Kills.Value >= 0;
            float u = Deco.Unit(MainFont, 0, 0);
            FontFamily ff = MainFont.FontFamily;
            string num = on ? Kills.Value.ToString("#,0") : "";
            float nw = on ? Deco.Width(ff, num, 27) : 0, lw = Deco.Width(ff, on ? "처치" : "처치 대기중", on ? 14 : 15);
            float w = 20 + lw + (on ? 8 + nw : 0);
            int W = (int)Math.Ceiling(w * u), H = (int)Math.Ceiling(42 * u);
            if (Width != W || Height != H) Size = new Size(W, H);
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    DrawBack(g, W, H, !locked, 0, false);
                    g.ScaleTransform(u, u);
                    Deco.Text(g, ff, on ? "처치" : "처치 대기중", 10, 30, on ? 14 : 15, Deco.Label, 0);
                    if (on) Deco.Text(g, ff, num, w - 10, 31, 27, Deco.Gold, 2);
                }
                Finish(bmp);
            }
        }
    }
}
