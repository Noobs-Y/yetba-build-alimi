using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace BuildAlimi
{
    // ── 맵 이름 끝 숫자를 '숫자 그림'과 맞춰 읽기 (OCR 안 씀) ──
    // 게임 맵 이름 글꼴의 0~9, '-' 모양을 실제 게임 화면에서 뽑아 프로그램 안에 넣어 둠.
    // 맵 이름 오른쪽 끝부터 한 칸씩 숫자 그림과 맞춰 보고, 숫자가 아닌 칸(한글)이 나오면 멈춤.
    //   흉노족19 → "19",  흉노족5-19 → 앞번호 5, 굴 19,  제13폭염도제단1 → "1"
    // 글자를 12×18 칸으로 줄여 비교 (예전 6×9 는 5/6, 0/9 처럼 획 하나 다른 숫자를 못 가렸음)
    public class MapDigitsResult
    {
        public int Floor;        // 앞번호 (없으면 0)
        public int Stage = -1;   // 굴 번호
        public string Label = "";// 예: 5-19, 19
        public float Worst;      // 가장 덜 닮은 칸의 차이
        public string Log = "";
        public int NameChars = -1; // 숫자 앞 이름 글자 수 (폭으로 어림: 흉노족=3, 만리장성=4). 같은 숫자라도 다른 맵인지 가리는 데 씀
    }

    public static class MapDigits
    {
        public const int GW = 12, GH = 18, NF = GW * GH;

        public class Glyph { public Rectangle R; public float[] F; public float Aspect, HRatio, YMid; public string Holes = ""; }

        // 글자 안 구멍 (바탕 조각 중 글자 상자 테두리에 안 닿는 것) → "" / "U"(위) / "L"(아래) / "T"(위아래로 긴 것) / "UL"(두 개)...
        // 화면 배율·번짐이 달라도 잘 안 변해서 6/8, 5/6, 0/9 를 가르는 데 씀
        public static float HoleInk = 0.2f;   // 이 글꼴은 모서리가 대각선으로만 이어져서 흐린 픽셀까지 획으로 봐야 구멍이 막힘
        static string HoleSig(float[,] v, Rectangle r)
        {
            int w = r.Width + 2, h = r.Height + 2;
            var ink = new bool[w, h];
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    int sx = r.X + x, sy = r.Y + y;
                    if (sx < v.GetLength(0) && sy < v.GetLength(1)) ink[x + 1, y + 1] = v[sx, sy] >= HoleInk;
                }
            var lab = new int[w, h];
            var stack = new Stack<Point>();
            var holes = new List<float[]>();   // 세로 중심, 세로 길이 (글자 높이 대비)
            int id = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (ink[x, y] || lab[x, y] != 0) continue;
                    id++;
                    bool border = false; int n = 0, y0 = int.MaxValue, y1 = -1; long sy2 = 0;
                    lab[x, y] = id; stack.Push(new Point(x, y));
                    while (stack.Count > 0)
                    {
                        Point p = stack.Pop(); n++; sy2 += p.Y;
                        if (p.X == 0 || p.Y == 0 || p.X == w - 1 || p.Y == h - 1) border = true;
                        y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y);
                        // 4방향만 (대각선으로 새는 것은 막힌 것으로 봄)
                        if (p.X > 0 && !ink[p.X - 1, p.Y] && lab[p.X - 1, p.Y] == 0) { lab[p.X - 1, p.Y] = id; stack.Push(new Point(p.X - 1, p.Y)); }
                        if (p.X < w - 1 && !ink[p.X + 1, p.Y] && lab[p.X + 1, p.Y] == 0) { lab[p.X + 1, p.Y] = id; stack.Push(new Point(p.X + 1, p.Y)); }
                        if (p.Y > 0 && !ink[p.X, p.Y - 1] && lab[p.X, p.Y - 1] == 0) { lab[p.X, p.Y - 1] = id; stack.Push(new Point(p.X, p.Y - 1)); }
                        if (p.Y < h - 1 && !ink[p.X, p.Y + 1] && lab[p.X, p.Y + 1] == 0) { lab[p.X, p.Y + 1] = id; stack.Push(new Point(p.X, p.Y + 1)); }
                    }
                    if (border || n < 2) continue;
                    holes.Add(new[] { (sy2 / (float)n - 1) / r.Height, (y1 - y0 + 1) / (float)r.Height });
                }
            holes.Sort(delegate(float[] a, float[] b) { return a[0].CompareTo(b[0]); });
            var sb = new StringBuilder();
            foreach (float[] o in holes) sb.Append(o[1] >= 0.45f ? 'T' : o[0] < 0.5f ? 'U' : 'L');
            return sb.ToString();
        }

        // 숫자별 구멍 모양 (이 글꼴 기준). 4는 글꼴에 따라 막히거나 열려서 둘 다 허용
        public static bool HoleOk(char c, string holes)
        {
            switch (c)
            {
                case '0': return holes == "T";
                case '4': return holes == "" || holes == "U" || holes == "T" || holes == "L";
                case '6': return holes == "L" || holes == "T";      // 아주 작은 글자는 구멍이 길어 보임 → 0 과는 모양 차이로 가림
                case '8': return holes == "UL" || holes == "UT";
                case '9': return holes == "U";
                default: return holes == "";
            }
        }

        // 흰 글씨 정도 0~1 (밝고 무채색)
        public static float[,] Mask(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            var m = new float[w, h];
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b)) g.DrawImage(src, 0, 0, w, h);
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px = new byte[bd.Stride * h];
                Marshal.Copy(bd.Scan0, px, 0, px.Length);
                b.UnlockBits(bd);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * bd.Stride + x * 4;
                        int bb = px[i], gg = px[i + 1], rr = px[i + 2];
                        int mn = Math.Min(rr, Math.Min(gg, bb)), mx = Math.Max(rr, Math.Max(gg, bb));
                        m[x, y] = mx - mn < 70 ? Math.Max(0f, Math.Min(1f, (mn - 110) / 80f)) : 0f;
                    }
            }
            return m;
        }

        // 글자 칸 나누기: 이어진 조각 → 가로로 겹치는 조각은 한 칸 (한글 자모 위아래)
        public static List<Glyph> Glyphs(Bitmap src) { float[,] v; return Glyphs(src, out v); }

        // v = 흰 글씨 정도 (밝은 가로줄 지운 뒤) — 맵 이름 그림 만들 때 같이 씀 (MapNames)
        public static List<Glyph> Glyphs(Bitmap src, out float[,] v)
        {
            v = Mask(src);
            int w = v.GetLength(0), h = v.GetLength(1);
            // 영역 위·아래에 걸친 밝은 가로줄(다른 창 테두리 등)은 글자가 아님 → 지움 (안 지우면 모든 글자와 한 칸으로 합쳐짐)
            for (int y = 0; y < h; y++)
            {
                int on = 0;
                for (int x = 0; x < w; x++) if (v[x, y] >= 0.2f) on++;
                if (on > w * 0.8f) for (int x = 0; x < w; x++) v[x, y] = 0f;
            }
            var lab = new int[w, h];
            var boxes = new List<Rectangle>(); var counts = new List<int>();
            var stack = new Stack<Point>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (v[x, y] < 0.2f || lab[x, y] != 0) continue;
                    int n = 0;
                    int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                    lab[x, y] = -1; stack.Push(new Point(x, y));
                    while (stack.Count > 0)
                    {
                        Point p = stack.Pop();
                        if (v[p.X, p.Y] >= 0.5f)
                        {
                            n++;
                            if (p.X < x0) x0 = p.X; if (p.X > x1) x1 = p.X;
                            if (p.Y < y0) y0 = p.Y; if (p.Y > y1) y1 = p.Y;
                        }
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = p.X + dx, ny = p.Y + dy;
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h || v[nx, ny] < 0.2f || lab[nx, ny] != 0) continue;
                                lab[nx, ny] = -1; stack.Push(new Point(nx, ny));
                            }
                    }
                    if (n < 3) continue;
                    boxes.Add(Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1)); counts.Add(n);
                }
            var res = new List<Glyph>();
            if (boxes.Count == 0) return res;
            int maxH = 0; foreach (Rectangle r in boxes) maxH = Math.Max(maxH, r.Height);
            if (maxH < 5) return res;
            var cys = new List<int>();
            foreach (Rectangle r in boxes) if (r.Height >= maxH * 0.6) cys.Add(r.Y + r.Height / 2);
            cys.Sort();
            int mid = cys[cys.Count / 2];
            boxes.RemoveAll(delegate(Rectangle r) { return Math.Abs(r.Y + r.Height / 2 - mid) > maxH * 0.75; });
            // 글자 몇 개 폭보다 긴 납작한 줄도 빼기 (남으면 가로로 겹치는 모든 칸이 하나로 합쳐짐)
            boxes.RemoveAll(delegate(Rectangle r) { return r.Width > maxH * 3 && r.Height < maxH * 0.3; });
            boxes.Sort(delegate(Rectangle a, Rectangle b) { return a.X.CompareTo(b.X); });
            var cols = new List<Rectangle>();
            foreach (Rectangle r in boxes)
            {
                if (cols.Count > 0)
                {
                    Rectangle a = cols[cols.Count - 1];
                    int ov = Math.Min(a.Right, r.Right) - Math.Max(a.X, r.X);
                    if (ov > 0 && ov >= Math.Min(a.Width, r.Width) * 0.3) { cols[cols.Count - 1] = Rectangle.Union(a, r); continue; }
                }
                cols.Add(r);
            }
            // 줄 높이: 키 큰 칸들의 위·아래 (숫자 높이 기준)
            int top = int.MaxValue, bot = 0;
            foreach (Rectangle r in cols) if (r.Height >= maxH * 0.6) { top = Math.Min(top, r.Y); bot = Math.Max(bot, r.Bottom); }
            float rowH = Math.Max(1, bot - top);
            foreach (Rectangle r in cols)
                res.Add(new Glyph
                {
                    R = r,
                    F = Grid(v, r),
                    Aspect = r.Width / (float)r.Height,
                    HRatio = r.Height / rowH,
                    YMid = (r.Y + r.Height / 2f - top) / rowH,
                    Holes = HoleSig(v, r),
                });
            return res;
        }

        // 칸 안을 12×18 로 나눠 흰 정도 평균 (경계는 소수점까지)
        static float[] Grid(float[,] v, Rectangle r)
        {
            int w = v.GetLength(0), h = v.GetLength(1);
            var f = new float[NF];
            float cw = r.Width / (float)GW, ch = r.Height / (float)GH;
            for (int gy = 0; gy < GH; gy++)
                for (int gx = 0; gx < GW; gx++)
                {
                    float ax = r.X + gx * cw, bx = ax + cw, ay = r.Y + gy * ch, by = ay + ch;
                    float on = 0, all = 0;
                    for (int y = (int)ay; y < by && y < h; y++)
                    {
                        float wy = Math.Min(by, y + 1) - Math.Max(ay, y);
                        if (wy <= 0) continue;
                        for (int x = (int)ax; x < bx && x < w; x++)
                        {
                            float wx = Math.Min(bx, x + 1) - Math.Max(ax, x);
                            if (wx <= 0) continue;
                            all += wx * wy; on += wx * wy * v[x, y];
                        }
                    }
                    f[gy * GW + gx] = all > 0 ? on / all : 0f;
                }
            return f;
        }

        // ── 숫자 그림 (실제 게임 화면에서 뽑음) ──
        // "글자|가로세로비|높이비|12×18 칸 값(0~f 한 글자씩)"
        static readonly string[] TemplateRows = {
            "1|0.200|0.926|0000000cffff5578888effffaadeefffffff0046677dffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff0000000cffff",   // 195437.png
            "2|0.480|0.926|00bfffffff00885777777788ff00000000ffff00000000ffff00000000ff1100000000ff0000000000ee00000007cc2300000556aa0000000ff0000000233cc0000000bff0000000bb3440000000ff0000000000ff0000000000ff2222222222fffdddddddddffffffffffff",   // 195446.png
            "3|0.480|0.926|00bfffffff00885777777788ff00000000ffff00000000ffff00000000ff1100000000ff0000000000ee00000ccccc2300000aaaaa550000000000ff0000000000ff0000000000ffbb00000000ffff00000000ffff00000000ffdd12222222dd009ddddddd00009fffffff00",   // 195502.png
            "4|0.480|0.926|00000008ff000000088cff0000000fffff0000000fffff0000000fffff00008ee11bff0000bff009ff0000cff009ff00558aa008ff00ff000008ff00ff000008ff00ff000008ff00ffbbbbbdffbbffffffffffff6666666bff6600000009ff0000000009ff0000000006ff00",   // 195525.png
            "5|0.480|0.926|ffffffffffffff7777777777ff0000000000ff0000000000ff0000000000ff0000000000ff3000000000ffdccccccc00ffaaaaaaaa55ff10000000ffcc00000000ff0000000000ff0000000000ff0000000000ff9900000000ffdd12222222dd009ddddddd00009fffffff00",   // 195542.png
            "6|0.480|0.926|00bfffffff00885777777788ff00000000eeff0000000055ff0000000000ff0000000000ff3000000000ffdccccccc00ffaaaaaaaa55ff10000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffdd12222222dd009ddddddd00009fffffff00",   // 195557.png
            "7|0.480|0.926|ffffffffffffff77777777ffff00000000ffff00000000ffff00000000ff1100000000ff0000000000ee00000007cc2300000008ff0000000008ff0000000335cb0000000ff0000000000ff1000000000ff1000000000ff1000000000ff1000000000ff1000000000ff00000",   // 195615.png
            "8|0.480|0.926|00bfffffff00885777777788ff00000000ffff00000000ffff00000000ffff00000000ffee00000000ee22accccccc23558aaaaaaa55ff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffdd12222222dd009ddddddd00009fffffff00",   // 195628.png
            "9|0.480|0.926|00bfffffff00885777777788ff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffaa35555555ff00bfffffffff004cccccccff0000000000ff0000000000ff0000000000ff9900000000ffdd12222222dd009ddddddd00009fffffff00",   // 195645.png
            "2|0.476|0.913|009ffffff900448bbbbbb834ff60000005dfff60000006efff60000005ef2210000005ef0000000015cd00000005862100000019b70000002994320000002ac20000008db1100000228da0000000ff6000000000ff6000000000ff6000000000ffcbbbbbbbbbffffffffffff",   // 흉노족20_번짐_21로오인식.png
            "0|0.476|0.913|009fffffd700437bbbbbb844f930000006fff930000006fff930000006fff830000006fff830000006fff930000006fff930000006fff930000006fff930000006fff830000006fff830000006fff930000006fff930000006fff930000006ff448bbbbbb84402affffff900",   // 흉노족20_번짐_21로오인식.png
            "1|0.190|0.913|000000eeefff444444ffffffffffffffffff666666ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff",   // 흉노족16_번짐_15로오인식.png
            "6|0.476|0.913|009fffffd700437bbbbbb844f930000006fff93000000366f93000000000f83000000000f94111111000ffb999997400ffdbbccbb710fb63333336a9f930000006fff830000006fff830000006fff930000006fff930000006fff930000006ff448bbbbbb84402affffff900",   // 흉노족16_번짐_15로오인식.png
            "1|0.190|0.913|000000eeefff444444ffffffffffffffffff666666ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff",   // 흉노족19_번짐_11로오인식.png
            "9|0.476|0.913|009fffffd700437bbbbbb844f930000006fff930000006fff930000006fff830000006fff830000006fff930000006ffc731111128ff33799aaabdff007ccbbcdfff0012211227ff0000000006ff0000000006ff6410000006fff930000006ff448bbbbbb84402affffff900",   // 흉노족19_번짐_11로오인식.png
            "1|0.231|0.929|00007777ffff9999ccccffffddeeffffffff4444bbbbffff00008888ffff00007777ffff00007777ffff00007777ffff00007777ffff00007777ffff00007777ffff00007777ffff00008888ffff00008888ffff00008888ffff00008888ffff00008888ffff00006666ffff",   // 흉노족10_오인식_70.png.crop.png
            "0|0.462|0.929|00ffffffff00996666666599ff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ffff00000000ff33899999973300ffffffff0000fffffffd00",   // 흉노족10_오인식_70.png.crop.png
            "1|0.211|0.905|111111fff999bbbffffff888dddeeefff888000999fff888000000fff999000000fff999000000fff999000000fff999000000fff999000000fff888000000fff888000000fff888000000fff999000000fff999000000fff999000000fff999000000fff999000111fffaaa",   // 195437_0.8.png
            "1|0.188|0.914|000000ffffffbbddddffffffddddeeffffff112244ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000ffffff000000eeffee",   // 195437_1.3.png
            "2|0.526|0.905|13aeeeeed810d720000016a1f830000006ecf930000006ebb720000006eb0000000006ec0000000226a700000019a61000001637850000003e710000002348310000018b81000000655530000000d83000000000f83000000000f82000000000fea777777760ffffffffffec",   // 195446_0.8.png
            "2|0.531|0.914|006ffffff6005d62222224d79f60000004fc9f60000004fc6d40000005fc0100000005fd0000000135b70000000ae70000000456730000001ff10000001559700000004fd00000003955400000009f60000000009f60000000009f81000111109febbbbbbbb77ffffffffffb",   // 195446_1.3.png
            "3|0.526|0.905|13aeeeeed810d720000016a1f830000006ecf930000006ebb720000006eb0000000006ec0000133325a700003abb96100000288887400000000016c60000000006eb0000000006eb7100000006ebe720000006ebf830000006ebf830000006eb45677777653103afffffd800",   // 195502_0.8.png
            "3|0.531|0.914|006ffffff6005d62222224d79f60000004fc9f60000004fc6d40000005fc0100000005fd0000023335b700001deee6000000077775510000000004fb0000000004fc0000000004fc3910000004fc9f60000005fc9f60000005fc7d61100115d9125bbbbbb621004ffffff500",   // 195502_1.3.png
            "4|0.526|0.905|0000011ce80000002cffd70000003fffc60000003fffd70000224befd700018a607dd70002ad800cd70002ad800cd7005467500cd700d720000cd700f820000cd700f720000cd700fc8666aeeb50ffedddfffec9777766effc621111102cd7100000001cd7000000002ce800",   // 195525_0.8.png
            "4|0.500|0.914|0000003ef40000005ceff30000008ffff30000008ffff40000006cfff40001be714ef40001cf703ef40001cf703ef4005467303df400fa10003df400fa10003df400fa10003df400fea999bffc94fffffffffffb3333327ef9310000003df4000000003ef4000000002cf300",   // 195525_1.3.png
            "5|0.526|0.905|fffeeeeeeeecfe5000000000f82000000000f83000000000f83000000000f72000000000fa5222331000ffcaaabb8300ffb888888740fb40000016c68410000006eb1000000006eb0000000006eb0000000006eb4100000006ebd830000006eb45677777653103afffffd800",   // 195542_0.8.png
            "5|0.500|0.914|fffffffffffcfd4222222221fa1000000000fa2000000000fa1000000000fa1000000000fc5333333000fffeeeeee300ffa777777551fa10000006fba500000006fc0000000006fc0000000007fc0000000007fb8510000007fcda21000116d924abbbbbb52101cffffff300",   // 195542_1.3.png
            "6|0.526|0.905|13aeeeeed810d720000016b2f830000005caf83000000010f83000000000f72000000000fa5222331000ffcaaabb8300ffb888888740fa40000016c6f720000006ebf720000006ebf820000006ebf830000006ebf830000006ebf830000006eb45677777653103afffffd800",   // 195557_0.8.png
            "6|0.500|0.914|02cffffff400d932222226d7fa20000004d9fa2000000120fa1000000000fa1000000000fc5333333000fffeeeeee300ffa777777551fa10000006fbfa10000006fcfa10000006fcfa10000007fcfa20000007fbfa20000007fcda21000116d924abbbbbb52101cffffff300",   // 195557_1.3.png
            "7|0.526|0.905|fffeeeeeefecfe5000004aebf820000006ebf830000006ebb720000006eb0000000006ec0000000226a700000018a6100000001ce8000000000ce80000001437630000002c72000000003f92000000003f92000000003f92000000003f92000000003f92000000003fa20000",   // 195615_0.8.png
            "7|0.500|0.914|fffffffffffcfd42222229fcfa10000005fcfb20000006fcd810000007fc1000000007fc0000000236b70000002ce4000000003ef4000000003df40000002557900000007fb0000000008fb0000000008fb0000000008fb0000000008fb0000000008fb0000000007fa00000",   // 195615_1.3.png
            "8|0.526|0.905|13aeeeeed810d720000016a1f830000006ecf830000006ebf830000006ebf820000006eca632223325a7137aaabb9610546888888740d720000016c6f820000006ebf720000006ebf820000006ebf830000006ebf830000006ebf830000006eb45677777653103afffffd800",   // 195628_0.8.png
            "8|0.500|0.914|02cffffff400d932222226d7fa20000006fcfa20000006fcfa10000007fcfa10000007fcb833333336b702beeeeee400546777777551fa10000006fbfa10000006fcfa10000006fcfa10000007fcfa20000007fbfa20000007fcda21000116d924abbbbbb52101cffffff300",   // 195628_1.3.png
            "9|0.526|0.905|13aeeeeed810d720000016a1f830000006ecf830000006ebf830000006ebf820000006ecf720000006ecf830000006ec865555556aeb039dddddefea01588887beeb0001111138eb0000000006eb0000000006eb4100000006ebd830000006eb45677777653103afffffd800",   // 195645_0.8.png
            "9|0.500|0.914|02cffffff400d932222226d7fa20000006fcfa20000006fcfa10000007fcfa10000007fcfa10000007fcfa10000006fc765555555cfc01cffffffffb005999999dfc0000000006fc0000000007fc0000000007fb8510000007fcda21000116d924abbbbbb52101cffffff300",   // 195645_1.3.png
        };

        class Tpl { public char C; public float[] F; public float Aspect, HRatio; }
        static List<Tpl> templates;

        static void LoadTemplates()
        {
            if (templates != null) return;
            var list = new List<Tpl>();
            foreach (string s in TemplateRows)
            {
                string[] p = s.Split('|');
                if (p.Length != 4 || p[3].Length != NF) continue;
                var f = new float[NF];
                for (int i = 0; i < NF; i++) f[i] = Convert.ToInt32(p[3].Substring(i, 1), 16) / 15f;
                list.Add(new Tpl
                {
                    C = p[0][0], F = f,
                    Aspect = float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture),
                    HRatio = float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture)
                });
            }
            // 작은 화면용: 같은 글꼴로 만든 숫자. 뽑아 둔 그림과 닮고(글꼴이 없는 PC 대비) 구멍도 맞는 것만, 거의 같은 것은 한 번만
            try
            {
                int real = list.Count;
                foreach (KeyValuePair<char, Glyph> g in FontDigits.Make())
                {
                    float near = float.MaxValue, same = float.MaxValue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].C != g.Key) continue;
                        float d = Dist(g.Value, list[i].F, list[i].Aspect, list[i].HRatio);
                        if (i < real) near = Math.Min(near, d);
                        same = Math.Min(same, d);
                    }
                    if (near > 26f || same < 6f || !HoleOk(g.Key, g.Value.Holes)) continue;
                    list.Add(new Tpl { C = g.Key, F = g.Value.F, Aspect = g.Value.Aspect, HRatio = g.Value.HRatio });
                }
            }
            catch { }
            templates = list;
        }

        public static int TemplateCount { get { LoadTemplates(); return templates.Count; } }

        // 템플릿 한 줄 만들기 (숫자 그림 뽑을 때 씀)
        public static string Encode(char c, Glyph g)
        {
            var sb = new StringBuilder();
            sb.Append(c).Append('|').Append(g.Aspect.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))
              .Append('|').Append(g.HRatio.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('|');
            foreach (float x in g.F) sb.Append(Convert.ToString(Math.Max(0, Math.Min(15, (int)Math.Round(x * 15))), 16));
            return sb.ToString();
        }

        // 두 칸 차이 (칸 평균 차이 ×100 + 모양 비율 차이)
        public static float Dist(Glyph g, float[] f, float aspect, float hratio)
        {
            float d = 0;
            for (int i = 0; i < NF; i++) d += Math.Abs(g.F[i] - f[i]);
            d = d / NF * 100f;
            d += Math.Abs(g.Aspect - aspect) * 25f;
            d += Math.Abs(g.HRatio - hratio) * 25f;
            return d;
        }

        public const float MaxDist = 18f, MinMargin = 4f, MaxOne = 13f;

        // '-' : 가로로 길고 납작한 막대가 줄 가운데쯤
        static bool IsDash(Glyph g)
        {
            return g.Aspect >= 1.6f && g.HRatio <= 0.3f && g.YMid > 0.25f && g.YMid < 0.8f && Avg(g.F) > 0.5f;
        }

        static float Avg(float[] f) { float s = 0; foreach (float x in f) s += x; return s / f.Length; }

        // 한 칸 → 가장 닮은 글자. 확실하지 않으면 '?'
        public static char Classify(Glyph g, out float dist, out float margin)
        {
            LoadTemplates();
            if (IsDash(g)) { dist = 0; margin = 99; return '-'; }
            var per = new Dictionary<char, float>();
            foreach (Tpl t in templates)
            {
                if (!HoleOk(t.C, g.Holes)) continue;   // 구멍 모양이 다른 숫자는 후보에서 뺌
                float d = Dist(g, t.F, t.Aspect, t.HRatio), prev;
                if (!per.TryGetValue(t.C, out prev) || d < prev) per[t.C] = d;
            }
            char bc = '?'; float best = float.MaxValue, second = float.MaxValue;
            foreach (var kv in per)
            {
                if (kv.Value < best) { second = best; best = kv.Value; bc = kv.Key; }
                else if (kv.Value < second) second = kv.Value;
            }
            // 1 은 더 엄격하게: "사냥터"의 ㅓ 세로줄이 차이 14~18 로 1 이 됐음 (진짜 1 은 13 이하)
            if (bc == '1' && best > MaxOne) best += MaxDist;
            dist = best; margin = second - best;
            return best <= MaxDist && margin >= MinMargin ? bc : '?';
        }

        // 끝에 숫자가 없는 맵 이름(해골왕의방 등)의 글자 수를 폭으로 어림. 끝이 숫자 같으면 -1
        //   한 글자 간격 ≈ 글자 높이 × 1.09, 마지막 글자 폭 ≈ 높이 → (오른쪽 끝 - 왼쪽 끝) / 간격 + 0.08
        public static int NameOnlyChars(Bitmap src)
        {
            LoadTemplates();
            if (src == null) return -1;
            List<Glyph> gs = Glyphs(src);
            if (gs.Count < 2) return -1;
            float rowH = 0; foreach (Glyph g in gs) rowH = Math.Max(rowH, g.R.Height);
            if (rowH < 5) return -1;
            int i = gs.Count - 1;
            while (i >= 1 && gs[i].R.X - gs[i - 1].R.Right > rowH * 1.2f) i--;
            float d, mg;
            char c = Classify(gs[i], out d, out mg);
            if (c != '?') return -1;
            if (d <= MaxDist && gs[i].HRatio > 0.8f && gs[i].Aspect < 0.8f) return -1; // 숫자인지 애매함
            // 왼쪽 끝도 멀리 떨어진 조각은 뺌
            int j = 0;
            while (j < i && gs[j + 1].R.X - gs[j].R.Right > rowH * 1.2f) j++;
            return (int)Math.Round((gs[i].R.Right - gs[j].R.X) / (rowH * 1.09f) + 0.08f);
        }

        // 맵 이름 끝 숫자 읽기. 못 읽으면 null
        public static MapDigitsResult Read(Bitmap src)
        {
            LoadTemplates();
            if (templates.Count == 0 || src == null) return null;
            List<Glyph> gs = Glyphs(src);
            if (gs.Count < 2) return null;
            var log = new StringBuilder();
            var chars = new List<char>(); float worst = 0;
            int i = gs.Count - 1;
            // 맵 이름에서 멀리 떨어진 오른쪽 조각(장식 아이콘 등)은 건너뜀
            float rowH = 0; foreach (Glyph g in gs) rowH = Math.Max(rowH, g.R.Height);
            while (i >= 1 && gs[i].R.X - gs[i - 1].R.Right > rowH * 1.2f) i--;
            for (; i >= 0; i--)
            {
                float d, mg;
                char c = Classify(gs[i], out d, out mg);
                log.Insert(0, c == '?' ? "[?" + d.ToString("0") + "/" + mg.ToString("0") + "]" : c + "(" + d.ToString("0") + ")");
                if (c == '?') break;
                chars.Insert(0, c);
                worst = Math.Max(worst, d);
                if (chars.Count > 6) return null;
            }
            // 바로 앞 칸이 숫자처럼 생겼는데 확실하지 않으면(번짐 등) 자리 수를 빼먹었을 수 있음 → 실패
            if (i >= 0)
            {
                float d, mg;
                Classify(gs[i], out d, out mg);
                if (d <= MaxDist && gs[i].HRatio > 0.8f && gs[i].Aspect < 0.8f) return null;
            }
            string s = new string(chars.ToArray());
            // 형식: 숫자 1~3개, 또는 숫자 1~2개 - 숫자 1~3개
            var r = new MapDigitsResult { Worst = worst, Log = log.ToString() };
            // 이름 폭: 첫 조각 왼쪽 ~ 숫자 시작. 한글 한 글자 ≈ 글자 높이 × 1.09 (게임 화면에서 잼: 흉노족 75px, 만리장성 101px, 높이 23)
            //   왼쪽 끝은 글자 사이가 벌어진 곳까지만 (칸에 같이 잡힌 다른 글씨를 이름으로 세지 않게)
            if (i >= 0 && i + 1 < gs.Count && chars.Count > 0 && rowH > 0)
            {
                int j = i;
                while (j > 0 && gs[j].R.X - gs[j - 1].R.Right <= rowH * 0.9f) j--;
                r.NameChars = (int)Math.Round((gs[i + 1].R.X - gs[j].R.X) / (rowH * 1.09f));
            }
            int dash = s.IndexOf('-');
            if (dash < 0)
            {
                // 앞에 '-' 없이 끝난 숫자
                if (s.Length < 1 || s.Length > 3) return null;
                r.Stage = int.Parse(s); r.Label = s;
            }
            else
            {
                string a = s.Substring(0, dash), b = s.Substring(dash + 1);
                if (b.Length < 1 || b.Length > 3 || b.IndexOf('-') >= 0) return null;
                if (a.Length == 0) return null;   // "-19" (앞번호 못 읽음) → 5-19 와 19 를 구분 못 하므로 실패
                if (a.Length <= 2) { r.Floor = int.Parse(a); r.Stage = int.Parse(b); r.Label = a + "-" + b; }
                else return null;
            }
            return r;
        }
    }
}
