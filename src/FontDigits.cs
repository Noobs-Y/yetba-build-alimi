using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BuildAlimi
{
    // ── 작은 화면용 숫자 그림 (굴림 12px 점 글꼴로 그 자리에서 만듦) ──
    //   MapDigits 의 숫자 그림은 2560 화면에서 뽑아서, 글자가 작은 화면(1080 창 모드 = 1.81배 등)에서는
    //   3·4·5·8 이 기준을 조금 넘겨 "못 읽음"이 됐음 (2026-12-29). 게임이 글자를 늘려 그리는 방식 그대로 흉내 냄:
    //   점 하나 = k px, 경계에 걸친 칸은 겹친 넓이만큼 흐리게 (실제 캡처와 크기·중간색 비율이 같음)
    public static class FontDigits
    {
        const int SW = 220, SH = 17;
        static readonly double[] Scales = { 1.6, 1.7, 1.81, 1.94, 2.15, 2.45 };

        public static List<KeyValuePair<char, MapDigits.Glyph>> Make()
        {
            var l = new List<KeyValuePair<char, MapDigits.Glyph>>();
            for (char c = '0'; c <= '9'; c++)
            {
                bool[,] d = PixelName.Draw("흉노족" + c, SW, SH, 6, 2);
                foreach (double k in Scales)
                    for (int o = 0; o < 4; o++)
                        using (Bitmap b = Zoom(d, k, o * 0.25, (o * 3 % 4) * 0.25, 70))
                        {
                            List<MapDigits.Glyph> gs = MapDigits.Glyphs(b);
                            if (gs.Count >= 4) l.Add(new KeyValuePair<char, MapDigits.Glyph>(c, gs[gs.Count - 1]));
                        }
            }
            return l;
        }

        // 점 그림을 k배로 (ox, oy = 화면 칸과 어긋난 정도 0~1). w = 쓸 가로 점 수
        public static Bitmap Zoom(bool[,] d, double k, double ox, double oy, int w)
        {
            int h = d.GetLength(1), W = (int)(w * k), H = (int)(h * k);
            var b = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            var px = new int[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double on = 0, x0 = (x + ox) / k, x1 = (x + 1 + ox) / k, y0 = (y + oy) / k, y1 = (y + 1 + oy) / k;
                    for (int sy = (int)y0; sy < y1 && sy < h; sy++)
                        for (int sx = (int)x0; sx < x1 && sx < w; sx++)
                            if (d[sx, sy]) on += (Math.Min(x1, sx + 1) - Math.Max(x0, sx)) * (Math.Min(y1, sy + 1) - Math.Max(y0, sy));
                    int c = Math.Max(0, Math.Min(255, (int)Math.Round(16 + on * k * k * 239)));
                    px[y * W + x] = unchecked((int)0xFF000000) | c << 16 | c << 8 | c;
                }
            BitmapData bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, bd.Scan0, px.Length);
            b.UnlockBits(bd);
            return b;
        }
    }
}
