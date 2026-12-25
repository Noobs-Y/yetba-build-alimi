using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace BuildAlimi
{
    // ── 게임 화면 왼쪽 위 "마기지체   159초" 줄 읽기 (OCR 안 씀, 게임 글꼴 점 그림과 비교) ──
    //   마기지체 = 마기 쿨타임(180초). 다른 마법(노도성황·만파지독…)도 같이 걸리면 줄이 여러 개라, 어느 줄이든 이름을 찾아 읽음
    //   숫자는 오른쪽에 맞춰 찍힘: 이름 첫 점에서 62·68·74칸째에 백·십·일의 자리, 80칸째에 "초" (2026-12-25 캡처로 잼)
    //   하나라도 애매하면 못 읽은 것(-1)으로 봄
    //   내 줄들 아래에 회색 가로선, 그 아래가 그룹원 줄. 게임 [줄 고정]을 켜면 내가 안 썼을 때도 노란 "마기지체 준비"가 남음
    public static class MagiOcr
    {
        static readonly string[] NameRows = {
            "######..#...######..#...#######.#....###..#.#",
            "#....#..#........#..#......#....#.........#.#",
            "#....#..#........#..#......#....#...#####.#.#",
            "#....#..#........#..#......#....#.....#...#.#",
            "#....#..#........#..#......#....#.....#...#.#",
            "#....#..###.....#...#.....#.#...#.....#.###.#",
            "#....#..#.......#...#.....#.#...#.....#...#.#",
            "#....#..#......#....#....#...#..#....#.#..#.#",
            "#....#..#.....#.....#....#...#..#....#.#..#.#",
            "######..#...##......#...#.....#.#...#...#.#.#",
            "........#...........#...........#.........#.#" };
        static readonly string[] UnitRows = {
            "....###...", "..........", "..#######.", ".....#....", "....#.#...", "...#...#..",
            ".##.....#.", ".....#....", ".....#....", "##########", ".........." }; // "초"
        const int UnitCol = 80, OneCol = 74, Pitch = 6;
        const float MaxName = 0.34f, MaxBlock = 0.42f, MaxDigit = 0.36f, MaxDoubt = 0.42f, MaxUnit = 0.40f, MaxBlank = 0.08f;

        static bool[,] Make(string[] rows)
        {
            var m = new bool[rows[0].Length, 11];
            for (int y = 0; y < 11 && y < rows.Length; y++) for (int x = 0; x < rows[y].Length; x++) m[x, y] = rows[y][x] == '#';
            return m;
        }
        static readonly bool[,] name = Make(NameRows), unit = Make(UnitRows);
        static readonly bool[][,] digits = Array.ConvertAll(ShardOcr.DigitRows, s => Make(s.Split(' ')));

        // 흰 글씨 진하기 0~1 을 미리 더해 둔 표 (네모 평균을 바로 구함)
        class Ink
        {
            public int W, H; public float[] V; double[] S;
            public Ink(Bitmap b, int lo, int hi, bool yellow = false) // yellow = 노란 글씨도 (파랑을 안 봄)
            {
                W = b.Width; H = b.Height; V = new float[W * H]; S = new double[(W + 1) * (H + 1)];
                BitmapData bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px; int st;
                try { st = bd.Stride; px = new byte[st * H]; Marshal.Copy(bd.Scan0, px, 0, px.Length); }
                finally { b.UnlockBits(bd); }
                for (int y = 0; y < H; y++)
                {
                    double row = 0;
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * st + x * 4, m = Math.Min(px[i + 1], px[i + 2]); if (!yellow) m = Math.Min(m, px[i]);
                        float v = m <= lo ? 0f : m >= hi ? 1f : (m - lo) / (float)(hi - lo);
                        V[y * W + x] = v; row += v;
                        S[(y + 1) * (W + 1) + x + 1] = S[y * (W + 1) + x + 1] + row;
                    }
                }
            }
            public float At(int x, int y) { return x < 0 || y < 0 || x >= W || y >= H ? 0f : V[y * W + x]; }
            double Sum(double x, double y) // (0,0)~(x,y) 합. 픽셀 중간이면 걸친 만큼
            {
                x = Math.Max(0, Math.Min(W, x)); y = Math.Max(0, Math.Min(H, y));
                int xi = Math.Min(W - 1, (int)x), yi = Math.Min(H - 1, (int)y); double fx = x - xi, fy = y - yi;
                int a = yi * (W + 1) + xi, b = a + W + 1;
                return (S[a] * (1 - fx) + S[a + 1] * fx) * (1 - fy) + (S[b] * (1 - fx) + S[b + 1] * fx) * fy;
            }
            public float Avg(double x, double y, double w, double h) { return (float)((Sum(x + w, y + h) - Sum(x, y + h) - Sum(x + w, y) + Sum(x, y)) / (w * h)); }
        }

        // 점 그림과의 차이 (0 = 똑같음). worst = 가로 토막 중 가장 큰 차이
        static float Diff(Ink im, double x, double y, double c, bool[,] t, int blocks, out float worst)
        {
            int w = t.GetLength(0); double dd = 0, ss = 0; worst = 0;
            for (int k = 0; k < blocks; k++)
            {
                double d = 0, s = 0;
                for (int i = k * w / blocks; i < (k + 1) * w / blocks; i++)
                    for (int j = 0; j < 11; j++)
                    {
                        float a = im.Avg(x + i * c, y + j * c, c, c), b = t[i, j] ? 1f : 0f;
                        d += Math.Abs(a - b); s += a + b;
                    }
                dd += d; ss += s; if (s > 0) worst = Math.Max(worst, (float)(d / s));
            }
            return ss > 0 ? (float)(dd / ss) : 1f;
        }

        // 게임 화면에서 이 줄들이 뜨는 곳. cell = 글자 점 하나 크기(px) 어림값
        public static Rectangle Area(Rectangle client, out double cell)
        {
            double k, ox, oy; CamModel.View(client, out k, out ox, out oy);
            cell = 2.22 * k; // 2560 최대화 창에서 2.54
            var r = Rectangle.FromLTRB((int)(ox + 55 * k), (int)(oy + 18 * k), (int)(ox + 300 * k), (int)(oy + 480 * k));
            r.Intersect(client);
            return r;
        }

        // 흰 글씨로 보는 밝기 기준: 바닥 무늬가 덜 섞이는 것부터, 해상도가 낮아 흐린 화면, 글자 점이 2픽셀도 안 되는 작은 창
        static readonly int[][] Inks = { new[] { 150, 230 }, new[] { 100, 210 }, new[] { 60, 150 } };
        const double SmallCell = 2.1;

        public class Row { public double X, Y, C, U = UnitCol; public int V; } // U = "초"가 있는 칸 (표시 창 너비에 따라 다름)

        // 내 마기지체 남은 초. 줄이 없거나 애매하면 -1
        public static int Read(Bitmap src, double cell, StringBuilder log) { int party; return Read(src, cell, log, out party); }

        // party = 그룹원 마기지체 (여러 명이면 가장 많이 남은 것), 없으면 -1
        public static int Read(Bitmap src, double cell, StringBuilder log, out int party) { List<Row> rows; return Read(src, cell, log, out party, out rows); }

        public static int Read(Bitmap src, double cell, StringBuilder log, out int party, out List<Row> rows)
        {
            party = -1; rows = new List<Row>();
            if (src == null || src.Width < 40 || src.Height < 12) return -1;
            for (int i = 0; i < Inks.Length; i++)
            {
                if (i == 2 && cell > SmallCell) break;
                // 다 읽었으면 끝. 못 읽은 줄이 있거나 내 줄이 안 보이면 다음 기준으로 한 번 더
                if (rows.Count > 0 && !rows.Exists(r => r.V < 0) && !LineAbove(src, rows[0])) break;
                foreach (Row q in Scan(new Ink(src, Inks[i][0], Inks[i][1]), cell, src.Height, log))
                {
                    Row same = rows.Find(r => Math.Abs(r.Y - q.Y) < 6 * r.C);
                    if (same == null) rows.Add(q); else if (same.V < 0) { same.V = q.V; same.U = q.U; }
                }
                rows.Sort((l, r) => l.Y.CompareTo(r.Y));
            }
            if (rows.Count == 0) return -1;
            // 내 마기지체는 하나뿐이라 둘째 줄부터는 그룹원 것. 첫 줄은 위에 선이나 노란 "마기지체 준비"가 있으면 그룹원 것
            Row top = rows[0];
            bool mine = !LineAbove(src, top) && (top.Y < 8 * top.C || Scan(cell > SmallCell ? new Ink(src, 150, 230, true) : new Ink(src, 60, 150, true), cell, (int)(top.Y - 6 * top.C), null).Count == 0);
            if (log != null) log.Append(mine ? " 첫 줄 = 나; " : " 첫 줄 = 그룹원; ");
            for (int i = mine ? 1 : 0; i < rows.Count; i++) party = Math.Max(party, rows[i].V);
            return mine ? top.V : -1;
        }

        // 화면 아무 데서나 "마기지체" 글자를 찾음 (숫자는 안 읽어도 됨)
        public static List<Row> Find(Bitmap src, double cell)
        {
            var r = new List<Row>();
            for (int i = 0; i < Inks.Length && r.Count == 0 && (i < 2 || cell <= SmallCell); i++) r = Scan(new Ink(src, Inks[i][0], Inks[i][1]), cell, src.Height, null);
            return r;
        }

        // 이 줄 위쪽에 내 것과 그룹원 것을 가르는 회색 가로선이 있는지
        static bool LineAbove(Bitmap b, Row r)
        {
            int x0 = Math.Max(0, (int)r.X), x1 = Math.Min(b.Width, (int)(r.X + 84 * r.C)), h = Math.Min(b.Height, (int)(r.Y - r.C)), d = Math.Max(2, (int)Math.Round(1.2 * r.C)), w = x1 - x0;
            if (w < 30 || h < 2 * d + 1) return false;
            byte[] px; int st;
            BitmapData bd = b.LockBits(new Rectangle(0, 0, b.Width, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { st = bd.Stride; px = new byte[st * h]; Marshal.Copy(bd.Scan0, px, 0, px.Length); }
            finally { b.UnlockBits(bd); }
            Func<int, int, int> lum = (x, y) => { int i = y * st + x * 4; return (px[i] + px[i + 1] + px[i + 2]) / 3; };
            for (int y = d; y < h - d; y++)
            {
                double sum = 0; for (int x = x0; x < x1; x++) sum += lum(x, y);
                double avg = sum / w; if (avg < 35 || avg > 200) continue;
                int ok = 0;
                for (int x = x0; x < x1; x++)
                {
                    int i = y * st + x * 4, v = lum(x, y);
                    int chroma = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                    if (Math.Abs(v - avg) <= 25 && chroma <= 30 && v - Math.Max(lum(x, y - d), lum(x, y + d)) >= 15) ok++;
                }
                if (ok >= w * 0.8) return true;
            }
            return false;
        }

        // yMax 위에서 시작하는 "마기지체" 줄을 모두 찾음 (V = 초, 못 읽었으면 -1)
        static List<Row> Scan(Ink im, double cell, int yMax, StringBuilder log)
        {
            var rows = new List<Row>();
            int lo = (int)Math.Floor(cell * 0.85 * 10) - 1, hi = (int)Math.Ceiling(cell * 1.18 * 10) + 1;
            for (int y = 0; y < im.H - lo && y < yMax; y++)
            {
                if (rows.Count > 0 && y < rows[rows.Count - 1].Y + 11 * rows[rows.Count - 1].C) continue; // 찾은 줄은 건너뜀
                for (int x = 0; x < im.W; x++)
                {
                    // "마"의 왼쪽 세로획: 위와 왼쪽이 비어 있고 10점 길이
                    if (im.At(x, y) < 0.5f || im.At(x, y - 1) >= 0.5f || im.At(x - 1, y) >= 0.5f) continue;
                    int n = 1; while (n <= hi && im.At(x, y + n) >= 0.5f) n++;
                    if (n < lo || n > hi) continue;
                    double c = n / 10.0;
                    if (im.Avg(x + 4.8 * c, y, 1.2 * c, 10 * c) < 0.35f || im.Avg(x + 7.8 * c, y, 1.2 * c, 11 * c) < 0.35f || im.Avg(x + 1.4 * c, y + 1.5 * c, 3.2 * c, 7 * c) > 0.25f) continue;
                    var row = new Row(); int v = ReadLine(im, x, y, c, log, row);
                    if (v == NotMagi) continue;
                    row.X = x; row.Y = y; row.C = c; row.V = v; rows.Add(row);
                    break;
                }
            }
            return rows;
        }
        const int NotMagi = -2;

        static int ReadLine(Ink im, double x0, double y0, double c0, StringBuilder log, Row row)
        {
            float best = 9, block = 9; double bx = x0, by = y0, bc = c0;
            for (int pass = 0; pass < 2; pass++)
            {
                double cx = bx, cy = by, cc = bc, step = pass == 0 ? 0.25 : 0.1, f = pass == 0 ? 0.03 : 0.007;
                for (int ic = -4; ic <= 3; ic++) for (int ix = -2; ix <= 2; ix++) for (int iy = -2; iy <= 2; iy++)
                {
                    float w; double c = cc * (1 + ic * f), px = cx + ix * step * cc, py = cy + iy * step * cc;
                    float d = Diff(im, px, py, c, name, 4, out w);
                    if (d < best) { best = d; block = w; bx = px; by = py; bc = c; }
                }
                if (best > 0.6f) break;
            }
            if (log != null) log.Append("이름 " + best.ToString("0.00") + "/" + block.ToString("0.00") + " 점 " + bc.ToString("0.00"));
            if (best > MaxName || block > MaxBlock) { if (log != null) log.Append(" 아님; "); return NotMagi; }

            double ax, ay;
            float u = Best(im, bx + UnitCol * bc, by, bc, unit, out ax, out ay);
            if (log != null) log.Append(" 초 " + u.ToString("0.00"));
            double one = OneCol; // 일의 자리 칸
            if (u > MaxUnit)
            {
                // 표시 창을 넓게 쓰는 사람: "초"가 더 오른쪽 끝에 있음
                u = 9; double at = 0;
                for (double q = 56; bx + (q + 10) * bc < im.W && q < 420; q += 0.5)
                {
                    float w, d = Diff(im, bx + q * bc, by, bc, unit, 1, out w);
                    if (d < u) { u = d; at = q; }
                }
                if (u < 0.75f) u = Best(im, bx + at * bc, by, bc, unit, out ax, out ay);
                if (log != null) log.Append(" 넓은 초 " + u.ToString("0.00") + "@" + at);
                if (u > MaxUnit) return -1;
                row.U = (ax - bx) / bc; one = row.U - Pitch;
            }
            int value = 0, mul = 1;
            for (int k = 0; k < 4; k++) // 일의 자리부터 왼쪽으로, 빈칸이 나올 때까지
            {
                double ex = bx + (one - k * Pitch) * bc;
                if (k > 0 && im.Avg(ex, by, 5 * bc, 10 * bc) <= MaxBlank) { if (log != null) log.Append(" → " + value + "; "); return value; }
                if (k == 3) break; // 네 자리는 없음
                int d = -1; float s = 9; double dx = 0, dy = 0;
                for (int n = 0; n < 10; n++) { float q = Best(im, ex, by, bc, digits[n], out ax, out ay); if (q < s) { s = q; d = n; dx = ax; dy = ay; } }
                float doubt = Doubt(im, dx, dy, bc, d);
                if (log != null) log.Append(" " + d + "(" + s.ToString("0.00") + "/" + doubt.ToString("0.00") + ")");
                if (s > MaxDigit || doubt > MaxDoubt) return -1;
                value += d * mul; mul *= 10;
            }
            return -1;
        }

        static float Best(Ink im, double x, double y, double c, bool[,] t, out double bx, out double by)
        {
            float best = 9, w; bx = x; by = y;
            for (int ix = -3; ix <= 3; ix++) for (int iy = -2; iy <= 2; iy++)
            {
                double px = x + ix * 0.15 * c, py = y + iy * 0.15 * c;
                float d = Diff(im, px, py, c, t, 1, out w);
                if (d < best) { best = d; bx = px; by = py; }
            }
            return best;
        }

        // 다른 숫자일 의심 (두 숫자가 서로 다른 점만 봄, 0.5 = 반반)
        static float Doubt(Ink im, double x, double y, double c, int d)
        {
            float worst = 0;
            for (int n = 0; n < 10; n++)
            {
                if (n == d) continue;
                float err = 0; int cnt = 0;
                for (int i = 0; i < 5; i++) for (int j = 0; j < 11; j++)
                    if (digits[d][i, j] != digits[n][i, j]) { err += Math.Abs(im.Avg(x + i * c, y + j * c, c, c) - (digits[d][i, j] ? 1f : 0f)); cnt++; }
                worst = Math.Max(worst, err / cnt);
            }
            return worst;
        }
    }

    // ── 마기지체 글자가 뜨는 자리 찾기 (읽는 스레드에서만 사용) ──
    //   보통은 정해진 자리. 거기 없으면 게임 화면을 여섯 조각으로 나눠 조금씩 훑고, 찾은 자리는 숫자가 실제로 줄어드는 걸 보고 외움
    //   (채팅에 적힌 "마기지체" 같은 멈춘 글자는 안 믿음)
    public class MagiFinder
    {
        public Func<Rectangle, Bitmap> Grab;
        public Rectangle Spot;      // 외운 자리 (게임 화면 왼쪽 위 기준), 없으면 Empty
        public Size SpotClient;     // 그때 게임 화면 크기. 달라지면 다시 찾음
        public double SpotCell;
        public bool Learned;        // 방금 새로 외움 (저장하라는 표시, 읽어 간 쪽에서 비움)
        Rectangle cand; double candCell; int candV; DateTime candAt = DateTime.MinValue;
        int tile; DateTime hit = DateTime.MinValue, tileAt = DateTime.MinValue;

        int ReadAt(Rectangle r, double cell, out int mate)
        {
            mate = -1; if (r.Width < 40 || r.Height < 12) return -1;
            using (Bitmap b = Grab(r)) return MagiOcr.Read(b, cell, null, out mate);
        }

        public int Read(Rectangle client, DateTime now, out int mate)
        {
            double cell; Rectangle area = MagiOcr.Area(client, out cell); int v = -1; mate = -1;
            bool spot = !Spot.IsEmpty && SpotClient == client.Size;
            if (spot) { Rectangle r = Spot; r.Offset(client.Location); v = ReadAt(r, SpotCell, out mate); }
            if (v < 0 && mate < 0 && (!spot || (now - hit).TotalSeconds > 2)) v = ReadAt(area, cell, out mate);
            if (v >= 0 || mate >= 0) { hit = now; cand = Rectangle.Empty; return v; }
            if ((now - hit).TotalSeconds < 3) return v; // 잠깐 가려진 것일 수 있음

            if (!cand.IsEmpty)
            {
                Rectangle r = cand; r.Offset(client.Location); int m, n = ReadAt(r, candCell, out m); n = Math.Max(n, m);
                double gap = (now - candAt).TotalSeconds;
                if (n >= 0 && n < candV && candV - n <= gap + 1.6)
                {
                    Spot = cand; SpotClient = client.Size; SpotCell = candCell; Learned = true; hit = now; cand = Rectangle.Empty;
                    return ReadAt(r, SpotCell, out mate);
                }
                if (gap < 2.5) return -1;
                cand = Rectangle.Empty;
            }
            if ((now - tileAt).TotalSeconds < (spot ? 1 : 0.35)) return -1;
            tileAt = now; int i = tile; tile = (tile + 1) % 6;
            int tw = client.Width / 3, th = client.Height / 2, ow = (int)(cell * 60), oh = (int)(cell * 16);
            var t = new Rectangle(client.X + i % 3 * tw, client.Y + i / 3 * th, tw + ow, th + oh); t.Intersect(client);
            List<MagiOcr.Row> rows; using (Bitmap b = Grab(t)) rows = MagiOcr.Find(b, cell);
            foreach (MagiOcr.Row q in rows)
            {
                double c = q.C;
                Rectangle r = Rectangle.FromLTRB((int)(t.X + q.X - 5 * c), (int)(t.Y + q.Y - 160 * c), (int)(t.X + q.X + 240 * c), (int)(t.Y + q.Y + 170 * c)); r.Intersect(client);
                int m, n = ReadAt(r, c, out m); n = Math.Max(n, m);
                if (n < 0) continue;
                r.Offset(-client.X, -client.Y); cand = r; candCell = c; candV = n; candAt = now; break;
            }
            return -1;
        }
    }

    // ── 마기지체 남은 시간 (화면 스레드에서만 사용) ──
    //   쿨타임 180초가 뜨는 순간부터 90초 = 마기 지속시간. 막대 숫자는 게임 초 − 90 이라 어긋나지 않음
    public class MagiTimer
    {
        public const int BarSec = 90, HotSec = 30, RedSec = 3;
        const double KeepSec = 2, EndMsgSec = 2.5; // 글자가 잠깐 안 보여도 2초는 이어 감
        public int AlertSec = 10;
        public string Say;      // 말할 것 (읽어 간 쪽에서 비움)
        public bool SayEnd;     // 마기 지속 끝을 방금 지남 (읽어 간 쪽에서 비움)
        int sec = -1, cand = -1; bool armed = true;
        DateTime seen, candAt, endAt = DateTime.MinValue;

        public void Reset() { sec = cand = -1; armed = true; Say = null; SayEnd = false; endAt = DateTime.MinValue; }

        // v = 읽은 초 (-1 = 안 보임)
        public void Feed(int v, DateTime now)
        {
            if (sec >= 0 && (now - seen).TotalSeconds > KeepSec) sec = -1;
            if (v < 0) { cand = -1; return; }
            if (sec >= 0 && Follows(v, sec, seen, now)) Accept(v, now);
            else if (cand >= 0 && Follows(v, cand, candAt, now)) Accept(v, now); // 처음·다시 외움: 두 번 이어져야 인정
            else { cand = v; candAt = now; }
        }

        static bool Follows(int v, int prev, DateTime at, DateTime now) { return v <= prev && v >= prev - (now - at).TotalSeconds - 1.6; }

        void Accept(int v, DateTime now)
        {
            int prev = sec; sec = v; seen = now; cand = -1;
            if (v > BarSec) endAt = DateTime.MinValue;
            else if (prev > BarSec) { endAt = now; SayEnd = true; }
            if (v > AlertSec) armed = true;
            else if (v > 0 && armed) { armed = false; Say = "마기지체 " + v + "초"; }
        }

        // 지금 남은 초 (안 보이면 -1)
        public int Now(DateTime now)
        {
            if (sec < 0) return -1;
            double gap = (now - seen).TotalSeconds;
            return gap > KeepSec ? -1 : Math.Max(0, sec - (int)gap);
        }
        // 마기 지속시간 막대에 남은 초 (0 = 막대 없음)
        public int Bar(DateTime now) { int s = Now(now); return s > BarSec ? Math.Min(BarSec, s - BarSec) : 0; }
        public bool EndMsg(DateTime now) { double t = (now - endAt).TotalSeconds; return t >= 0 && t < EndMsgSec; }
        // 큰 숫자 (0 = 없음)
        public int Big(DateTime now) { int s = Now(now); return s > 0 && s <= AlertSec ? s : 0; }
    }

    // 90초 막대 창 / 큰 숫자 창. 창 크기는 늘 같고(하이라이트돼도 자리가 안 흔들리게) 고정을 풀면 끌어서 옮김
    class MagiForm : OverlayForm
    {
        public bool IsBar, IsParty; // IsParty = 그룹원 것 (파란 막대)
        public int Value = -1;      // 막대: 남은 초(0 = "마기 지속 끝!"), 큰 숫자: 남은 초
        public bool Sample;         // 고정 해제 중 자리 잡기용 견본
        public bool Moved, Placing; // 사용자가 끌어서 옮겼는지
        public Point Manual;        // 끌어서 정한 자리 (따라다니는 동안에도 기억)

        public MagiForm(bool bar)
        {
            IsBar = bar;
            Text = MainForm.AppTitle + (bar ? " 마기 지속" : " 마기지체");
            ShowClock = false;
            MinimumSize = new Size(20, 20);
            locked = true;
        }

        float Em { get { return Math.Max(16f, Math.Min(44f, MainFont.SizeInPoints * Theme.Dpi / 72f)); } }
        public Size FullSize { get { float e = Em; return IsBar ? new Size((int)(e * 11.4f), (int)(e * 2.4f)) : new Size((int)(e * 5f), (int)(e * 5f)); } }
        // 창 안에서 막대 가운데 / 숫자 왼쪽 가운데
        public PointF Hold { get { float e = Em; return IsBar ? new PointF(e * (IsParty ? 5.6f : 4.3f), e * 1.2f) : new PointF(e * 0.4f, e * 1.9f); } }

        protected override void RenderCore()
        {
            Size full = FullSize; float em = Em;
            if (Size != full) Size = full;
            using (var bmp = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    if (!locked)
                    {
                        var r = new RectangleF(1, 1, full.Width - 2.5f, full.Height - 2.5f);
                        using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) Theme.FillRound(g, r, em * 0.4f, b);
                        using (var p = new Pen(Color.FromArgb(170, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash }) Theme.StrokeRound(g, r, em * 0.4f, p);
                    }
                    if (Sample) Txt(g, sf, IsParty ? "파티원 막대 자리" : IsBar ? "마기 막대 자리" : "큰 숫자 자리", em * (IsBar ? 0.95f : 0.68f), full.Width / 2f, full.Height / 2f, true, Color.FromArgb(200, 205, 215));
                    else if (IsBar) DrawBar(g, sf, em, Value); else if (Value > 0) DrawNumber(g, sf, em, Value);
                }
                if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                Push(bmp);
            }
        }

        // (x, y) = 글자 왼쪽(또는 가운데)·세로 가운데
        void Txt(Graphics g, StringFormat sf, string s, float px, float x, float y, bool center, Color c)
        {
            using (var f = new Font(MainFont.FontFamily, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var p = TextPath(s, f, px, new RectangleF(0, 0, 2000, px * 3), sf))
            {
                RectangleF b = p.GetBounds();
                using (var m = new Matrix()) { m.Translate((center ? x - b.Width / 2 : x) - b.X, y - b.Height / 2 - b.Y); p.Transform(m); }
                DrawFancyText(g, p, px, Theme.Mix(c, Color.White, 0.35f), c, Color.Empty, p.GetBounds());
            }
        }

        void DrawBar(Graphics g, StringFormat sf, float em, int v)
        {
            PointF a = Hold;
            if (v <= 0) { Txt(g, sf, "마기 지속 끝!", em * 1.15f, a.X, a.Y, true, Theme.Gold); return; }
            bool hot = !IsParty && v <= MagiTimer.HotSec;
            float w = em * (hot ? 7f : 5.5f), h = em * (hot ? 0.92f : IsParty ? 0.45f : 0.6f);
            var bar = new RectangleF(a.X - w / 2, a.Y - h / 2, w, h);
            if (hot)
                for (int i = 5; i >= 1; i--) // 금빛 번짐
                {
                    RectangleF r = RectangleF.Inflate(bar, em * 0.11f * i + em * 0.1f, em * 0.11f * i + em * 0.1f);
                    using (var b = new SolidBrush(Color.FromArgb(38, 255, 190, 40))) Theme.FillRound(g, r, r.Height / 2, b);
                }
            RectangleF back = RectangleF.Inflate(bar, em * 0.14f, em * 0.14f);
            using (var b = new SolidBrush(Color.FromArgb(225, 0, 0, 0))) Theme.FillRound(g, back, back.Height / 2, b);
            using (var p = new Pen(hot ? Color.FromArgb(255, 255, 235, 150) : Color.FromArgb(120, 255, 255, 255), hot ? Math.Max(2f, em * 0.1f) : 1f)) Theme.StrokeRound(g, back, back.Height / 2, p);
            var fill = new RectangleF(bar.X, bar.Y, Math.Max(h, w * v / MagiTimer.BarSec), h);
            Color c = hot ? Color.FromArgb(255, 196, 40) : IsParty ? PartyBlue : Color.FromArgb(80, 205, 130);
            using (var b = Theme.Grad(fill, Theme.Mix(c, Color.White, 0.35f), c, 90f)) Theme.FillRound(g, fill, h / 2, b);
            Txt(g, sf, v.ToString(), em * (hot ? 1.75f : 0.95f), back.Right + em * 0.45f, a.Y, false, hot ? Color.FromArgb(255, 214, 70) : Color.White);
            if (IsParty) Txt(g, sf, "파티", em * 0.85f, back.X - em * 1.2f, a.Y, true, PartyBlue);
        }
        static readonly Color PartyBlue = Color.FromArgb(90, 170, 255);

        void DrawNumber(Graphics g, StringFormat sf, float em, int v)
        {
            PointF a = Hold;
            Txt(g, sf, v.ToString(), em * 3.5f, a.X, a.Y, false, v <= MagiTimer.RedSec ? Color.FromArgb(255, 72, 60) : Color.FromArgb(255, 210, 60));
            Txt(g, sf, "마기지체", em * 0.9f, a.X, em * 4.2f, false, Color.White);
        }
    }

    partial class MainForm
    {
        // ── 마기지체 알림 (전부 처음엔 꺼짐) ──
        static readonly Rectangle MCard = new Rectangle(CX, 266, 432, 366);
        readonly ToggleSwitch tMagiVoice = new ToggleSwitch(), tMagiNum = new ToggleSwitch(), tMagiBar = new ToggleSwitch(), tMagiParty = new ToggleSwitch(), tMagiFollow = new ToggleSwitch();
        readonly FxButton magiSecBtn = new FxButton();
        readonly MagiTimer magi = new MagiTimer(), magiMate = new MagiTimer(); // 나 / 그룹원
        readonly MagiForm magiBar = new MagiForm(true), magiNum = new MagiForm(false), magiParty = new MagiForm(true) { IsParty = true };
        MagiForm[] MagiForms { get { return new[] { magiBar, magiNum, magiParty }; } }
        static readonly int[] MagiSecs = { 5, 10, 15, 20 };
        volatile bool magiOn;
        // 내 캐릭 따라다니기: 스킬 범위 칸과 같은 자리 계산(좌표 + 맵 크기)을 씀
        volatile bool magiFollowOn;
        readonly System.Windows.Forms.Timer magiMove = new System.Windows.Forms.Timer { Interval = 30 };
        DateTime magiPosAt = DateTime.MinValue; // 캐릭 자리를 마지막으로 안 때
        string magiSay; DateTime magiSayAt; string magiState = "";

        void BuildMagiUi()
        {
            tMagiVoice.Text = "음성으로 알리기";
            tMagiNum.Text = "내 캐릭 옆에 큰 숫자";
            tMagiBar.Text = "마기 지속시간 90초 막대";
            tMagiParty.Text = "파티원 마기 막대 (파란색)";
            tMagiFollow.Text = "내 캐릭 따라다니기 (숫자 · 막대)";
            magiMove.Tick += delegate { MoveMagi(true); };
            ToggleSwitch[] ts = { tMagiVoice, tMagiNum, tMagiBar, tMagiParty, tMagiFollow };
            for (int i = 0; i < ts.Length; i++)
            {
                ts[i].CheckedChanged += delegate { UpdateMagi(); SaveSettings(); };
                Put(ts[i], PVoice, MCard.X + 16, MCard.Y + 48 + i * 32, 270, 24);
            }
            magiSecBtn.Click += delegate
            {
                int i = Array.IndexOf(MagiSecs, magi.AlertSec);
                magi.AlertSec = MagiSecs[(i + 1) % MagiSecs.Length];
                magiSecBtn.Text = magi.AlertSec + "초 전부터"; magiSecBtn.Invalidate();
                SaveSettings();
            };
            Put(magiSecBtn, PVoice, MCard.Right - 126, MCard.Y + 46, 110, 32);
            foreach (MagiForm f in MagiForms)
            {
                MagiForm m = f;
                m.LocationChanged += delegate { if (!m.Placing && !m.Locked && m.Visible) { m.Moved = true; m.Manual = m.Location; DelaySave(); } };
            }
        }

        void PaintMagiCard(Graphics g)
        {
            PaintCard(g, MCard, "마기지체 알림", null);
            Theme.DrawText(g, "음성과 큰 숫자: 마기지체(쿨타임)가 끝나기 전에 알려요\n막대: 마기를 쓴 순간부터 90초, 30초 남으면 금색으로 커져요\n따라다니기를 끄고 [출력창 고정]을 풀면 끌어서 옮길 수 있어요\n파티원 막대: 게임의 쿨타임 표시 설정에서 [줄 고정]과\n[그룹원 쿨타임 표시]를 꼭 켜 주세요 (내 것과 구분하는 데 필요)",
                Theme.F(8.5f, FontStyle.Regular), Theme.Dim, Sc(MCard.X + 18, MCard.Y + 212, MCard.Width - 36, 100), StringAlignment.Near, StringAlignment.Near);
            Theme.DrawText(g, magiOn ? magiState : "꺼짐", Theme.F(9f, FontStyle.Bold), magiOn && magi.Now(DateTime.Now) >= 0 ? Theme.Good : Theme.Dim,
                Sc(MCard.X + 18, MCard.Y + 326, MCard.Width - 36, 22), StringAlignment.Near, StringAlignment.Center);
        }

        void LoadMagi()
        {
            tMagiVoice.Checked = cfg.Get("MagiVoice", "0") == "1";
            tMagiNum.Checked = cfg.Get("MagiNum", "0") == "1";
            tMagiBar.Checked = cfg.Get("MagiBar", "0") == "1";
            // 외운 글자 자리: x,y,너비,높이,점 크기(1/100),게임 화면 너비,높이
            string[] sp = cfg.Get("MagiSpot", "").Split(','); int[] sv = new int[7]; bool sok = sp.Length == 7;
            for (int i = 0; i < 7 && sok; i++) sok = int.TryParse(sp[i], out sv[i]);
            if (sok && sv[2] >= 40 && sv[3] >= 12 && sv[4] > 50) { magiFind.SpotCell = sv[4] / 100.0; magiFind.SpotClient = new Size(sv[5], sv[6]); magiFind.Spot = new Rectangle(sv[0], sv[1], sv[2], sv[3]); }
            tMagiParty.Checked = cfg.Get("MagiParty", "0") == "1";
            tMagiFollow.Checked = cfg.Get("MagiFollow", "1") == "1";
            int s = cfg.GetInt("MagiSec", 10);
            magi.AlertSec = Array.IndexOf(MagiSecs, s) >= 0 ? s : 10;
            magiSecBtn.Text = magi.AlertSec + "초 전부터";
            if (cfg.Get("MagiBarX", "") != "") { magiBar.Location = new Point(cfg.GetInt("MagiBarX", 0), cfg.GetInt("MagiBarY", 0)); magiBar.Moved = true; EnsureOnScreen(magiBar); magiBar.Manual = magiBar.Location; }
            if (cfg.Get("MagiNumX", "") != "") { magiNum.Location = new Point(cfg.GetInt("MagiNumX", 0), cfg.GetInt("MagiNumY", 0)); magiNum.Moved = true; EnsureOnScreen(magiNum); magiNum.Manual = magiNum.Location; }
            if (cfg.Get("MagiPartyX", "") != "") { magiParty.Location = new Point(cfg.GetInt("MagiPartyX", 0), cfg.GetInt("MagiPartyY", 0)); magiParty.Moved = true; EnsureOnScreen(magiParty); magiParty.Manual = magiParty.Location; }
        }

        void SaveMagi()
        {
            cfg.Set("MagiVoice", tMagiVoice.Checked ? "1" : "0");
            cfg.Set("MagiNum", tMagiNum.Checked ? "1" : "0");
            cfg.Set("MagiBar", tMagiBar.Checked ? "1" : "0");
            Rectangle q = magiFind.Spot;
            if (!q.IsEmpty) cfg.Set("MagiSpot", string.Join(",", new[] { q.X, q.Y, q.Width, q.Height, (int)(magiFind.SpotCell * 100), magiFind.SpotClient.Width, magiFind.SpotClient.Height }));
            cfg.Set("MagiParty", tMagiParty.Checked ? "1" : "0");
            cfg.Set("MagiFollow", tMagiFollow.Checked ? "1" : "0");
            cfg.Set("MagiSec", magi.AlertSec);
            if (magiBar.Moved) { cfg.Set("MagiBarX", magiBar.Manual.X); cfg.Set("MagiBarY", magiBar.Manual.Y); }
            if (magiNum.Moved) { cfg.Set("MagiNumX", magiNum.Manual.X); cfg.Set("MagiNumY", magiNum.Manual.Y); }
            if (magiParty.Moved) { cfg.Set("MagiPartyX", magiParty.Manual.X); cfg.Set("MagiPartyY", magiParty.Manual.Y); }
        }

        void SyncMagi()
        {
            foreach (MagiForm f in MagiForms)
            {
                f.MainFont = overlay.MainFont;
                f.CaptureVisible = overlay.CaptureVisible;
                f.Render();
            }
            UpdateMagi();
        }

        void UpdateMagi()
        {
            bool on = tMagiVoice.Checked || tMagiNum.Checked || tMagiBar.Checked || tMagiParty.Checked;
            if (on != magiOn) { magi.Reset(); magiMate.Reset(); magiSay = null; magiOn = on; if (page == PVoice) Invalidate(false); }
            magiFollowOn = tMagiFollow.Checked && (tMagiNum.Checked || tMagiBar.Checked || tMagiParty.Checked);
            if (!IsHandleCreated || !Visible) return;
            // 따라다니는 동안은 끌 수 없음 (끌어도 바로 캐릭 옆으로 돌아가므로)
            bool lk = overlay.Locked || MagiFollowing();
            foreach (MagiForm f in MagiForms) if (f.Locked != lk) f.Locked = lk;
            DateTime now = DateTime.Now;
            int bar = magi.Bar(now); bool end = bar == 0 && magi.EndMsg(now);
            ShowMagi(magiBar, tMagiBar.Checked, bar > 0 || end, bar);
            int big = magi.Big(now);
            ShowMagi(magiNum, tMagiNum.Checked, big > 0, big);
            int mate = magiMate.Bar(now);
            ShowMagi(magiParty, tMagiParty.Checked, mate > 0, mate);
            bool any = magiBar.Visible || magiNum.Visible || magiParty.Visible;
            if (magiMove.Enabled != any) magiMove.Enabled = any;
        }

        void ShowMagi(MagiForm f, bool enabled, bool live, int value)
        {
            bool sample = !live && !overlay.Locked && !magiFollowOn; // 끌어서 옮길 때만 자리 표시를 띄움 (따라다니기를 켜면 옮길 일이 없음)
            bool want = enabled && (live || sample);
            if (!want) { if (f.Visible) f.Hide(); return; }
            bool changed = f.Value != value || f.Sample != sample;
            f.Value = value; f.Sample = sample;
            if (!f.Visible) { PlaceMagi(f, false); f.Show(); PlaceMagi(f, false); f.Render(); }
            else if (changed) f.Render();
        }

        // 지금 캐릭을 따라가는 중인지. 굴을 옮기는 순간처럼 잠깐(1.5초) 모를 때는 있던 자리에 그대로 둠
        bool MagiFollowing()
        {
            if (!magiFollowOn) return false;
            if (skillPosOk) magiPosAt = DateTime.Now;
            return (DateTime.Now - magiPosAt).TotalSeconds < 1.5;
        }

        void MoveMagi(bool smooth) { foreach (MagiForm f in MagiForms) if (f.Visible) PlaceMagi(f, smooth); }

        // 자리: 따라다니기 = 계산한 내 캐릭 자리 / 아니면(끔, 맵 크기나 좌표를 모름) 끌어 둔 자리 → 없으면 화면에서 캐릭이 보통 서는 가운데
        //   막대는 발밑, 큰 숫자는 오른쪽 위
        void PlaceMagi(MagiForm f, bool smooth)
        {
            Point to; double st; float below = f.IsParty ? f.Hold.Y * 1.25f : 0; // 파란 막대는 내 막대 바로 밑
            bool follow = MagiFollowing();
            if (!follow && !f.Locked && f.Moved && f.Location == f.Manual) return;
            if (!follow && f.Moved) { to = f.Manual; st = CamModel.Step1920; }
            else if (!follow && f.IsParty && magiBar.Moved) { to = new Point((int)(magiBar.Manual.X + magiBar.Hold.X - f.Hold.X), (int)(magiBar.Manual.Y + below)); st = CamModel.Step1920; }
            else
            {
                double x, y;
                if (follow) { x = skillGrid.CenterX; y = skillGrid.CenterY; st = skillGrid.Step; }
                else
                {
                    double k, ox, oy; CamModel.View(CamModel.GameClient(), out k, out ox, out oy);
                    x = ox + CamModel.V1920X * k; y = oy + CamModel.V1920Y * k; st = CamModel.Step1920 * k;
                }
                to = MagiSpot(x, y, st, f.IsBar, f.Hold); to.Y += (int)below;
            }
            Point at = f.Location;
            if (smooth) at = MagiEase(at, to, st * 4); else at = to;
            if (at == f.Location) return;
            f.Placing = true;
            try { f.Location = at; }
            finally { f.Placing = false; }
        }

        // (x, y) = 내 캐릭 발밑 칸 가운데, st = 땅 한 칸 → 창 왼쪽 위
        internal static Point MagiSpot(double x, double y, double st, bool bar, PointF hold)
        {
            if (bar) y += st * 0.95; else { x += st * 0.75; y -= st * 1.1; }
            return new Point((int)Math.Round(x - hold.X), (int)Math.Round(y - hold.Y));
        }

        // 한 번에 남은 거리의 1/3씩 (한 칸 움직임이 약 0.2초). far 보다 멀면(굴 이동 등) 바로
        internal static Point MagiEase(Point a, Point b, double far)
        {
            int dx = b.X - a.X, dy = b.Y - a.Y;
            if (Math.Abs(dx) > far || Math.Abs(dy) > far) return b;
            return new Point(a.X + Math.Sign(dx) * (int)Math.Ceiling(Math.Abs(dx) / 3.0), a.Y + Math.Sign(dy) * (int)Math.Ceiling(Math.Abs(dy) / 3.0));
        }
        readonly MagiFinder magiFind = new MagiFinder
        {
            Grab = r =>
            {
                var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                try { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); return b; }
                catch { b.Dispose(); throw; }
            }
        };

        void MagiLoop()
        {
            while (running)
            {
                if (magiOn)
                {
                    try
                    {
                        int mate, v = magiFind.Read(CamModel.GameClient(), DateTime.Now, out mate);
                        if (magiFind.Learned && running) { magiFind.Learned = false; BeginInvoke(new Action(DelaySave)); }
                        if (!running) break;
                        BeginInvoke(new Action(delegate { OnMagi(v, mate); }));
                    }
                    catch { }
                }
                Thread.Sleep(magiOn ? 200 : 500);
            }
        }

        void OnMagi(int v, int mate)
        {
            if (!magiOn) return;
            DateTime now = DateTime.Now;
            magi.Feed(v, now); magiMate.Feed(mate, now);
            magiMate.Say = null; magiMate.SayEnd = false; // 소리는 내 것만
            string say = magi.Say; magi.Say = null;
            if (magi.SayEnd) { magi.SayEnd = false; if (tMagiBar.Checked && say == null) say = "마기 지속 끝"; }
            if (say != null && tMagiVoice.Checked) { magiSay = say; magiSayAt = now; }
            // 굴 안내를 말하는 중이면 끝날 때까지 (길어도 3초) 기다렸다 말함
            if (magiSay != null && (!Voice.Busy || (now - magiSayAt).TotalSeconds > 3)) { Voice.Speak(magiSay); magiSay = null; }
            UpdateMagi();
            int s = magi.Now(now);
            string st = s < 0 ? "내 쿨타임 없음 (마기를 쓰면 시작)" : "지금 마기지체 " + s + "초";
            if (tMagiParty.Checked && magiMate.Now(now) >= 0) st += "  ·  파티원 " + magiMate.Now(now) + "초";
            if (magiFollowOn) st += MagiFollowing() ? "  ·  캐릭 따라가는 중" : expRegion.IsEmpty ? "  ·  프로필 창 위치설정 필요" : skillCoordFails >= 20 ? "  ·  좌표를 못 읽음" : "  ·  굴 그림 없는 맵";
            if (st != magiState) { magiState = st; if (page == PVoice) Invalidate(Sc(MCard)); }
        }
    }
}
