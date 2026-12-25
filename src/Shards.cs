using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace BuildAlimi
{
    // ── 채팅창의 "차원의조각: 57개" 줄 읽기 (OCR 안 씀, 게임 글꼴 그림과 비교) ──
    // 게임 화면에서 살구색 바탕의 파란 글자 줄을 찾아, 줄 맨 앞이 "차원의조각:" 그림과 같을 때만 뒤 숫자를 읽음.
    //   외치기(###[이름]>>)는 남색 바탕의 흰 글자라 줄을 찾는 단계에서 빠짐.
    //   숫자 뒤에 "개"까지 맞아야 인정. 하나라도 애매하면 못 읽은 것으로 봄 (틀린 숫자보다 안 읽는 게 나음)
    // 길이 단위 '칸' = 글자 높이의 1/11 (게임 글꼴의 점 하나)
    public static class ShardOcr
    {
        public const float MaxPrefix = 0.35f, MaxBlock = 0.45f, MaxDigit = 0.36f, MaxDoubt = 0.42f, MaxUnit = 0.40f;
        const int MaxDigits = 6;

        // 읽을 줄 종류: 앞글자 그림 + 숫자 + 뒷글자 그림 (숫자 모양은 게임 글꼴이라 같이 씀)
        internal class LineSpec
        {
            public Tpl Prefix, Unit;
            public double FirstDigit, Advance; // 줄 왼쪽 끝 → 첫 숫자, 숫자 한 글자 폭 (칸)
            public bool Status;                // 상태창(무늬 있는 갈색 바탕, 짙은 회색 글씨). 아니면 채팅창(살구색, 파란 글씨)
        }

        // "차원의조각:" 128×22, "개" 18×22 (반 칸 단위). 2026-12-24 채팅 화면에서 뽑음
        const string PrefixHex = "0fc06007e0601fe0601ffff03ffc300007c06007e0601fe0600fffe03ffc3000000060181860601860001c00000c3000000060181860601860000800000c3000fffc60181860601860000800000c3003fffc601810606018600008000008300303006007e06060186000220000303f0301006007e06060186000220000303f030100600000601fe060018080008030000100600000601fe0600080800080300001007c7ffe600000600e00203f00300001007c7ffe600000601e00303f0030000cc060018060000060000800000000000c4060018060000060000800000000000c10600187e00000600008000ffff0010c10600187e00000600008000ffff0031004601800607fffe0000800000030031004601800607fffe0001c00000030034000601800000000603ffff800003000c000601800000000607ffff8000030000000601fffe0000060000000000030000000401fffe000006000000000003000";
        const string UnitHex = "ff105fc41031040441011040441011040441011040463011fc047f0c10430410c1043041101044041401070041001040041";
        internal static readonly string[] DigitRows = {
            ".###. #...# #...# #...# #...# #...# #...# #...# #...# .###. .....",
            "..#.. .##.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. .....",
            ".###. #...# #...# ....# ...#. ..#.. .#... #.... #.... ##### .....",
            ".###. #...# #...# ....# ..##. ....# ....# #...# #...# .###. .....",
            "...#. ..##. ..##. .#.#. .#.#. #..#. #..#. ##### ...#. ...#. .....",
            "##### #.... #.... #.... ####. #...# ....# ....# #...# .###. .....",
            ".###. #...# #.... #.... ####. #...# #...# #...# #...# .###. .....",
            "##### #...# #...# ....# ...#. ...#. ..#.. ..#.. ..#.. ..#.. .....",
            ".###. #...# #...# #...# .###. #...# #...# #...# #...# .###. .....",
            ".###. #...# #...# #...# #...# .#### ....# ....# #...# .###. .....",
        };

        internal class Tpl { public int W, H; public bool[,] M; }
        static LineSpec shard; static Tpl[] digits;

        internal static Tpl FromHex(string hex, int w, int h)
        {
            var t = new Tpl { W = w, H = h, M = new bool[w, h] };
            for (int i = 0; i < w * h; i++) t.M[i % w, i / w] = (Convert.ToInt32(hex.Substring(i / 4, 1), 16) >> (3 - i % 4) & 1) == 1;
            return t;
        }

        static readonly object loadLock = new object();
        static void Load()
        {
            lock (loadLock)
            {
                if (digits != null) return;
                shard = new LineSpec { Prefix = FromHex(PrefixHex, 128, 22), Unit = FromHex(UnitHex, 18, 22), FirstDigit = 73.2, Advance = 6.1 };
                var d = new Tpl[10];
                for (int n = 0; n < 10; n++)
                {
                    string[] rows = DigitRows[n].Split(' ');
                    d[n] = new Tpl { W = 5, H = 11, M = new bool[5, 11] };
                    for (int y = 0; y < 11; y++) for (int x = 0; x < 5; x++) d[n].M[x, y] = rows[y][x] == '#';
                }
                digits = d;
            }
        }

        // 살구색 채팅 바탕
        static bool Paper(int r, int g, int b) { return r >= 200 && g >= 165 && g <= 228 && b >= 115 && b <= 200 && r - g >= 12 && g - b >= 12; }
        // 파란 글씨 진하기 0~1 (갈색 귓속말은 0)
        static float Ink(int r, int g, int b) { return b > 100 && b > r - 20 ? Math.Max(0f, (200 - r) / 200f) : 0f; }

        // 상태창 바탕·글씨 (상태창은 바탕 무늬 점이 밝기가 제각각이라 넓게 봄)
        static bool StatusPaper(int r, int g, int b) { return r >= 150 && r <= 235 && g >= 105 && g <= 195 && b >= 62 && b <= 155 && r - g >= 15 && g - b >= 12; }
        static float StatusInk(int r, int g, int b) { return r - b > 60 || b - r > 20 ? 0f : Math.Max(0f, Math.Min(1f, (150 - (r + g + b) / 3f) / 75f)); }

        class Img
        {
            public int W, H, Stride; public byte[] Px; public bool Status;
            public float At(int x, int y)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return 0;
                int i = y * Stride + x * 4; return Status ? StatusInk(Px[i + 2], Px[i + 1], Px[i]) : Ink(Px[i + 2], Px[i + 1], Px[i]);
            }
            public bool PaperAt(int x, int y) { int i = y * Stride + x * 4; return Status ? StatusPaper(Px[i + 2], Px[i + 1], Px[i]) : Paper(Px[i + 2], Px[i + 1], Px[i]); }
            // 네모 안 평균 진하기 (칸이 픽셀에 걸치면 걸친 만큼만)
            public float Avg(double x0, double y0, double x1, double y1)
            {
                double sum = 0, area = 0;
                for (int y = (int)Math.Floor(y0); y < y1; y++)
                {
                    double hy = Math.Min(y1, y + 1) - Math.Max(y0, y); if (hy <= 0) continue;
                    for (int x = (int)Math.Floor(x0); x < x1; x++)
                    {
                        double hx = Math.Min(x1, x + 1) - Math.Max(x0, x); if (hx <= 0) continue;
                        sum += At(x, y) * hx * hy; area += hx * hy;
                    }
                }
                return area > 0 ? (float)(sum / area) : 0;
            }
        }

        // 그림과의 차이 (0 = 똑같음). worst = 가로로 나눈 토막 중 가장 큰 차이
        //   (전체만 보면 "차원의열쇠:"처럼 앞이 같은 이름을 못 가림)
        static float Diff(Img im, double x, double y, double cell, Tpl t, int blocks, out float worst)
        {
            var d = new double[blocks]; var s = new double[blocks];
            for (int c = 0; c < t.W; c++)
            {
                int k = c * blocks / t.W;
                for (int r = 0; r < t.H; r++)
                {
                    float a = im.Avg(x + c * cell, y + r * cell, x + (c + 1) * cell, y + (r + 1) * cell), b = t.M[c, r] ? 1f : 0f;
                    d[k] += Math.Abs(a - b); s[k] += a + b;
                }
            }
            double dd = 0, ss = 0; worst = 0;
            for (int k = 0; k < blocks; k++) { dd += d[k]; ss += s[k]; if (s[k] > 0) worst = Math.Max(worst, (float)(d[k] / s[k])); }
            return ss > 0 ? (float)(dd / ss) : 1f;
        }

        // 맨 아래(가장 새) "차원의조각: N개" 줄의 숫자. 없거나 애매하면 -1
        public static int Read(Bitmap src, StringBuilder log) { Load(); return Read(src, shard, log); }

        internal static int Read(Bitmap src, LineSpec spec, StringBuilder log)
        {
            if (src == null) return -1;
            Load();
            var im = new Img { W = src.Width, H = src.Height, Status = spec.Status };
            BitmapData bd = src.LockBits(new Rectangle(0, 0, im.W, im.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { im.Stride = bd.Stride; im.Px = new byte[bd.Stride * im.H]; Marshal.Copy(bd.Scan0, im.Px, 0, im.Px.Length); }
            finally { src.UnlockBits(bd); }

            // 줄마다: 살구색이 길게 이어진 곳(글자 오른쪽 빈 자리)을 찾고, 거기서 글자를 지나 왼쪽 끝까지
            var left = new int[im.H]; var right = new int[im.H];
            int minRun = spec.Status ? 40 : Math.Max(60, im.W / 20);
            for (int y = 0; y < im.H; y++)
            {
                left[y] = -1;
                int bs = -1, bl = 0, st = -1, last = -1;
                for (int x = 0; x <= im.W; x++)
                {
                    if (x < im.W && im.PaperAt(x, y)) { if (st < 0) st = x; last = x; }
                    else if (st >= 0 && (x == im.W || x - last > 2)) { if (last + 1 - st > bl) { bl = last + 1 - st; bs = st; } st = -1; }
                }
                if (bl < minRun) continue;
                int l = bs;
                for (int x = bs - 1; x >= 0 && l - x <= 4; x--)
                    if (im.PaperAt(x, y) || im.At(x, y) >= 0.3f) l = x;
                // 상태창 테두리가 글씨처럼 어두움 → 바탕이 시작되는 곳까지 건너뜀 (글자 앞엔 늘 빈 자리가 있음)
                if (spec.Status) while (l < bs && !im.PaperAt(l, y)) l++;
                left[y] = l; right[y] = bs + bl;
            }

            // 아래에서부터 글자 줄을 하나씩 확인
            for (int y = im.H - 1; y >= 0; y--)
            {
                if (!InkRow(im, left, right, y)) continue;
                int y1 = y + 1; while (y >= 0 && InkRow(im, left, right, y)) y--;
                int y0 = y + 1;
                if (y1 - y0 < 9 || y1 - y0 > 90) continue;
                int v = ReadLine(im, spec, left, y0, y1, log);
                if (v != NotShard) return v; // 가장 새 조각 줄이 애매하면 위의 옛 줄로 넘어가지 않음
            }
            return -1;
        }

        static bool InkRow(Img im, int[] left, int[] right, int y)
        {
            if (left[y] < 0) return false;
            for (int x = left[y]; x < right[y]; x++) if (im.At(x, y) >= 0.45f) return true;
            return false;
        }

        const int NotShard = -2;

        static int ReadLine(Img im, LineSpec spec, int[] left, int y0, int y1, StringBuilder log)
        {
            int x0 = int.MaxValue;
            for (int y = y0; y < y1; y++)
            {
                int stop = Math.Min(im.W, left[y] + (y1 - y0) * 4);
                for (int x = left[y]; x < stop; x++) if (im.At(x, y) >= 0.45f) { x0 = Math.Min(x0, x); break; }
            }
            if (x0 == int.MaxValue) return NotShard;

            // 글자 크기·자리를 조금씩 바꿔 가며 "차원의조각:"과 가장 잘 맞는 자리
            float best = 9, bestBlock = 9; double bx = x0, by = y0, bc = (y1 - y0) / 11.0;
            if (spec.Status) // 처치 줄은 자주 읽으므로 전혀 다른 줄은 대충 보고 넘김
            {
                float rough = 9, w;
                for (int ix = -1; ix <= 1; ix++) for (int iy = -1; iy <= 1; iy++) rough = Math.Min(rough, Diff(im, bx + ix * 0.5, by + iy * 0.5, bc / 2, spec.Prefix, 6, out w));
                if (rough > 0.62f) { if (log != null) log.Append("줄 " + y0 + "~" + y1 + " 대충 " + rough.ToString("0.00") + " 아님; "); return NotShard; }
            }
            for (int pass = 0; pass < 2; pass++)
            {
                double cx = bx, cy = by, cc = bc, step = pass == 0 ? 0.5 : 0.25;
                double[] sizes = pass == 0 ? new double[] { 0.94, 0.97, 1, 1.03 } : new double[] { 0.985, 1, 1.015 };
                foreach (double f in sizes)
                    for (int ix = -2; ix <= 2; ix++)
                        for (int iy = -2; iy <= 2; iy++)
                        {
                            float w; double c = cc * f, px = cx + ix * step, py = cy + iy * step;
                            float d = Diff(im, px, py, c / 2, spec.Prefix, 6, out w);
                            if (d < best) { best = d; bestBlock = w; bx = px; by = py; bc = c; }
                        }
                if (best > MaxPrefix + 0.15f) break;
            }
            if (log != null) log.Append("줄 " + y0 + "~" + y1 + " 앞글자 " + best.ToString("0.00") + "/" + bestBlock.ToString("0.00"));
            if (best > MaxPrefix || bestBlock > MaxBlock) { if (log != null) log.Append(" 아님; "); return NotShard; }

            int value = 0;
            for (int k = 0; k <= MaxDigits; k++)
            {
                double ex = bx + (spec.FirstDigit + k * spec.Advance) * bc;
                double ax, ay;
                float unitD = k == 0 ? 9 : Best(im, ex, by, bc / 2, spec.Unit, bc, out ax, out ay);
                int d1 = -1; float s1 = 9; double x1 = 0, yy1 = 0;
                for (int n = 0; n < 10; n++)
                {
                    float s = Best(im, ex, by, bc, digits[n], bc, out ax, out ay);
                    if (s < s1) { s1 = s; d1 = n; x1 = ax; yy1 = ay; }
                }
                if (unitD <= MaxUnit && unitD < s1)
                {
                    if (log != null) log.Append(" 개" + unitD.ToString("0.00") + " → " + value + "; ");
                    return value;
                }
                float doubt = Doubt(im, x1, yy1, bc, d1);
                if (log != null) log.Append(" " + d1 + "(" + s1.ToString("0.00") + "/" + doubt.ToString("0.00") + ")");
                if (k == MaxDigits || s1 > MaxDigit || doubt > MaxDoubt || (k == 1 && value == 0)) break;
                value = value * 10 + d1;
            }
            if (log != null) log.Append(" 애매함; ");
            return -1;
        }

        static float Best(Img im, double x, double y, double cell, Tpl t, double dot, out double bx, out double by)
        {
            float best = 9, w; bx = x; by = y;
            for (int ix = -4; ix <= 4; ix++)
                for (int iy = -2; iy <= 2; iy++)
                {
                    double px = x + ix * 0.2 * dot, py = y + iy * 0.2 * dot;
                    float d = Diff(im, px, py, cell, t, 1, out w);
                    if (d < best) { best = d; bx = px; by = py; }
                }
            return best;
        }

        // 고른 숫자가 다른 숫자일 의심 (0 = 확실, 0.5 = 반반). 6↔8, 5↔6 은 점 두세 개만 달라서
        // 전체 차이로는 못 가림 → 두 숫자가 서로 다른 점만 골라 어느 쪽인지 봄
        static float Doubt(Img im, double x, double y, double cell, int d)
        {
            var a = new float[5, 11];
            for (int c = 0; c < 5; c++) for (int r = 0; r < 11; r++) a[c, r] = im.Avg(x + c * cell, y + r * cell, x + (c + 1) * cell, y + (r + 1) * cell);
            float worst = 0;
            for (int n = 0; n < 10; n++)
            {
                if (n == d) continue;
                float err = 0; int cnt = 0;
                for (int c = 0; c < 5; c++)
                    for (int r = 0; r < 11; r++)
                        if (digits[d].M[c, r] != digits[n].M[c, r]) { err += Math.Abs(a[c, r] - (digits[d].M[c, r] ? 1f : 0f)); cnt++; }
                worst = Math.Max(worst, err / cnt);
            }
            return worst;
        }
    }
    // ── 사냥 중 모은 차원의조각 개수 (화면 스레드에서만 사용) ──
    //   채팅 숫자는 지금 가진 총 개수. 같은 숫자가 두 번 연속 읽혀야 인정
    //   사냥 시작 때 이미 떠 있던 줄은 시작값으로만 쓰고, 시작 후 처음 새로 뜬 줄은 +1, 그 다음부터는 차이만큼
    //   줄어들면 쓴 것으로 보고 모은 개수는 그대로 둠. 줄은 얻을 때만 뜨므로 그 줄은 +1 (사용자 결정 2026-12-24)
    //   채팅을 위로 올려 옛 숫자를 보면 그만큼 더 세질 수 있음 (사용자가 막지 말고 그대로 두기로 함)
    public class ShardTracker
    {
        public int Gained;          // 이번 사냥에서 모은 개수
        public int Have = -1;       // 이번 사냥에서 마지막으로 본 총 개수 (-1 = 아직 안 뜸)
        public bool Hunting, Finished;
        DateTime startAt;
        int cand = -1, candCount;   // 연속으로 읽힌 숫자
        int lastSeen = -1;          // 사냥 밖에서 마지막으로 본 숫자 (시작 전부터 떠 있던 줄인지 가리는 데만 씀)

        // v = 읽은 숫자 (-1 = 안 보임), shotAt = 화면을 찍은 시각. 표시가 바뀌면 true
        public bool Feed(int v, DateTime shotAt)
        {
            if (v < 0) { cand = -1; candCount = 0; return false; }
            if (v == cand) candCount++; else { cand = v; candCount = 1; }
            if (!Hunting || shotAt < startAt) lastSeen = v; // 시작 직전에 찍힌 화면도 시작 전으로 봄
            if (!Hunting || candCount < 2 || v == Have) return false;
            if (Have < 0) { if (v != lastSeen) Gained = 1; }
            else Gained += v > Have ? v - Have : 1;
            Have = v;
            return true;
        }

        public void Begin(DateTime now)
        {
            Hunting = true; Finished = false; startAt = now;
            Gained = 0;
            Have = candCount >= 2 ? cand : -1; // 지금 떠 있는 줄 = 시작값
        }

        public void End()
        {
            if (!Hunting) return;
            Hunting = false; Finished = true;
            if (Have >= 0) lastSeen = Have;
        }

        public string Text
        {
            get { return Have < 0 ? "차원의조각 -" : "차원의조각 +" + Gained.ToString("#,0") + "개 (현재 " + Have.ToString("#,0") + "개)"; }
        }

        // 사냥기록.txt 본 줄 끝에 붙이는 칸 (한 번도 안 떴으면 없음)
        public string RecordText { get { return Have < 0 ? "" : " | 차원의조각 +" + Gained + "개"; } }
    }
}
