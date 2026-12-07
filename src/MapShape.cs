using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace BuildAlimi
{
    // 모양 비교로 읽은 맵 이름
    public class MapShapeResult
    {
        public int Stage = -1;
        public string Digits = "";   // 굴 번호 숫자
        public string Prefix = "";   // 숫자 앞 이름 (예: 흉노족)
        public float Score;          // 차이 (작을수록 확실)
    }

    // ── 맵 이름 모양 비교 ──
    // 게임은 맵 이름을 항상 같은 글꼴·크기로 그리므로, 한 번 확실하게 읽은 글자 모양을 기억해 두고
    // 다음부터는 모양만 맞춰 봄. 처음 보는 맵/숫자는 Windows OCR로 읽음.
    // 배우는 조건: OCR 여러 방식이 같은 굴 번호를 진짜 숫자로 읽었고, 그 굴이 빌드에 있을 때
    // 저장: exe 옆 "맵모양학습.txt" (지우면 처음부터 다시 배움)
    public static class MapShape
    {
        const int GW = 6, GH = 9, NF = GW * GH;
        const int MaxSamples = 4, MaxPrefixes = 40;
        public const float DigitMax = 7f;      // 같은 숫자로 볼 최대 차이
        public const float DigitMargin = 4f;   // 2등 숫자와 최소 차이
        public const float PrefixMax = 6f, PrefixAvg = 3f;

        class Col { public int X, Y, W, H; public float[] F; }
        class Sample { public float[] F; public int Count; }
        class Prefix { public string Text; public List<float[]> Cols = new List<float[]>(); public int Count; }

        static readonly object lk = new object();
        static readonly Dictionary<char, List<Sample>> digits = new Dictionary<char, List<Sample>>();
        static readonly List<Prefix> prefixes = new List<Prefix>();
        static bool loaded;
        public static string FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "맵모양학습.txt");

        // ── 글씨 뽑기: 밝고 무채색 = 흰 글씨 (OCR 전처리와 같은 기준) ──
        // 흰 정도 0~1 (가장자리 흐린 픽셀도 반영)
        static float[,] Mask(Bitmap src)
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

        // ── 글자 단위(세로로 겹치는 조각을 합친 칸)로 나누기 ──
        static List<Col> Columns(float[,] v)
        {
            int w = v.GetLength(0), h = v.GetLength(1);
            var m = new bool[w, h];
            // 조각 잇기는 흐린 픽셀(0.2 이상)까지 봄: 화면이 늘어나 번진 "0"·"9"의 모서리가 흐린 픽셀로만 이어져 두 칸으로 갈라지던 문제
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) m[x, y] = v[x, y] >= 0.2f;
            var lab = new int[w, h];
            var boxes = new List<Rectangle>();
            var counts = new List<int>();
            var stack = new Stack<Point>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!m[x, y] || lab[x, y] != 0) continue;
                    int id = boxes.Count + 1, n = 0;
                    int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                    lab[x, y] = id; stack.Push(new Point(x, y));
                    while (stack.Count > 0)
                    {
                        Point p = stack.Pop();
                        // 크기·개수는 진한 픽셀(0.5 이상)로만 (흐린 픽셀은 잇는 데만 씀 → 예전에 배운 모양과 값이 같게)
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
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !m[nx, ny] || lab[nx, ny] != 0) continue;
                                lab[nx, ny] = id; stack.Push(new Point(nx, ny));
                            }
                    }
                    if (n == 0) continue;   // 흐린 픽셀만 있는 조각은 버림 (id는 다음 조각과 겹치지 않게 그대로 둠)
                    boxes.Add(Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1));
                    counts.Add(n);
                }
            // 부스러기 제거
            var keep = new List<Rectangle>();
            for (int i = 0; i < boxes.Count; i++) if (counts[i] >= 3) keep.Add(boxes[i]);
            if (keep.Count == 0) return new List<Col>();
            int maxH = 0; foreach (Rectangle r in keep) maxH = Math.Max(maxH, r.Height);
            if (maxH < 5) return new List<Col>();
            // 글자 줄: 큰 조각들의 세로 중심 중간값 기준
            var cys = new List<int>();
            foreach (Rectangle r in keep) if (r.Height >= maxH * 0.6) cys.Add(r.Y + r.Height / 2);
            cys.Sort();
            int mid = cys[cys.Count / 2];
            keep.RemoveAll(delegate(Rectangle r) { return Math.Abs(r.Y + r.Height / 2 - mid) > maxH * 0.75; });
            keep.Sort(delegate(Rectangle a, Rectangle b) { return a.X.CompareTo(b.X); });
            // 가로로 겹치는 조각은 한 칸으로 (한글 자모 위아래 조합)
            var cols = new List<Rectangle>();
            foreach (Rectangle r in keep)
            {
                if (cols.Count > 0)
                {
                    Rectangle a = cols[cols.Count - 1];
                    int ov = Math.Min(a.Right, r.Right) - Math.Max(a.X, r.X);
                    if (ov > 0 && ov >= Math.Min(a.Width, r.Width) * 0.3) { cols[cols.Count - 1] = Rectangle.Union(a, r); continue; }
                }
                cols.Add(r);
            }
            int top = int.MaxValue, bot = 0;
            foreach (Rectangle r in cols) { top = Math.Min(top, r.Y); bot = Math.Max(bot, r.Bottom); }
            float rowH = Math.Max(1, bot - top);
            var list = new List<Col>();
            foreach (Rectangle r in cols)
            {
                var f = new float[NF + 3];
                // 칸 경계를 소수점까지 계산해 걸친 비율만큼 더함 (글자 폭이 1px 달라져도 비슷한 값)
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
                                all += wx * wy; if (v[x, y] > 0) on += wx * wy * v[x, y];
                            }
                        }
                        f[gy * GW + gx] = all > 0 ? on / all : 0f;
                    }
                f[NF] = r.Width / (float)r.Height;                 // 가로세로 비율
                f[NF + 1] = r.Height / rowH;                         // 줄 높이 대비 높이 (- 는 낮음)
                f[NF + 2] = (r.Y + r.Height / 2f - top) / rowH;      // 줄 안에서 세로 위치
                list.Add(new Col { X = r.X, Y = r.Y, W = r.Width, H = r.Height, F = f });
            }
            return list;
        }

        static float Dist(float[] a, float[] b)
        {
            float d = 0;
            for (int i = 0; i < NF; i++) d += Math.Abs(a[i] - b[i]);
            d += Math.Abs(a[NF] - b[NF]) * 8f;
            d += Math.Abs(a[NF + 1] - b[NF + 1]) * 10f;
            d += Math.Abs(a[NF + 2] - b[NF + 2]) * 6f;
            return d;
        }

        static bool DigitLike(Col c) { return c.F[NF + 1] >= 0.5f && c.F[NF] <= 1.05f; }

        // 숫자 한 칸 판정. 두 번 이상 확인된 모양만 사용
        static char ClassifyDigit(float[] f, out float dist, out float margin)
        {
            var per = new Dictionary<char, float>();
            float best = float.MaxValue; char bd = '?';
            foreach (var kv in digits)
            {
                float dmin = float.MaxValue; int cnt = 0;
                foreach (Sample s in kv.Value) { float d = Dist(f, s.F); if (d < dmin) dmin = d; cnt += s.Count; }
                per[kv.Key] = dmin;
                if (cnt >= 2 && dmin < best) { best = dmin; bd = kv.Key; }
            }
            float second = float.MaxValue;
            foreach (var kv in per) if (kv.Key != bd && kv.Value < second) second = kv.Value; // 덜 확인된 숫자도 2등 후보로
            dist = best; margin = second - best;
            return dist <= DigitMax && margin >= DigitMargin ? bd : '?';
        }

        // ── 읽기: 아는 이름 + 아는 숫자로만 이루어졌을 때만 결과를 냄 ──
        public static MapShapeResult Read(Bitmap src)
        {
            lock (lk)
            {
                Load();
                if (prefixes.Count == 0 || seen.Count == 0) return null;
                List<Col> cols = Columns(Mask(src));
                if (cols.Count < 2) return null;
                MapShapeResult best = null;
                foreach (Prefix p in prefixes)
                {
                    int n = p.Cols.Count;
                    if (p.Count < 2 || n >= cols.Count || cols.Count - n > 3) continue;
                    float sum = 0, mx = 0;
                    for (int i = 0; i < n; i++) { float d = Dist(cols[i].F, p.Cols[i]); sum += d; mx = Math.Max(mx, d); }
                    if (mx > PrefixMax || sum / n > PrefixAvg) continue;
                    if (!FloorOk(p, cols)) continue;
                    bool ok = true;
                    for (int i = n; i < cols.Count; i++) if (!DigitLike(cols[i])) { ok = false; break; }
                    if (!ok) continue;
                    // 숫자 부분은 OCR이 확인한 굴 번호의 숫자 모양(통째)과 거의 똑같아야 함.
                    // 숫자 한 글자씩 맞추면 이 글꼴의 5/6, 0/9 처럼 획 하나만 다른 숫자를 헷갈려서 (흉노족16 → 15)
                    float dsum; string key = MatchSeen(cols, n, out dsum);
                    if (key == null) continue;
                    float score = sum / n + dsum;
                    int stage;
                    if (!int.TryParse(key, out stage)) continue;
                    if (best == null || score < best.Score)
                        best = new MapShapeResult { Stage = stage, Digits = key, Prefix = p.Text, Score = score };
                }
                return best;
            }
        }

        // ── OCR이 확인한 굴 번호별 숫자 칸 모양 (예: "16" → [1 칸, 6 칸]) ──
        // 같은 화면의 같은 숫자는 차이가 0~1 정도, 획 하나 다른 숫자(5/6)는 4 이상
        public const float SeenMax = 2.5f;
        const int SeenVariants = 3, SeenKeys = 400;
        static readonly Dictionary<string, List<float[][]>> seen = new Dictionary<string, List<float[][]>>();

        static string MatchSeen(List<Col> cols, int n, out float dsum)
        {
            string bestKey = null; dsum = float.MaxValue;
            int L = cols.Count - n;
            foreach (var kv in seen)
                foreach (float[][] v in kv.Value)
                {
                    if (v.Length != L) continue;
                    float s = 0, mx = 0;
                    for (int i = 0; i < L; i++) { float d = Dist(cols[n + i].F, v[i]); s += d; mx = Math.Max(mx, d); }
                    if (mx <= SeenMax && s < dsum) { dsum = s; bestKey = kv.Key; }
                }
            return bestKey;
        }

        // 새 모양이면 true
        static bool AddSeen(string digitsText, List<Col> cols, int n)
        {
            int L = cols.Count - n;
            List<float[][]> list;
            if (!seen.TryGetValue(digitsText, out list))
            {
                if (seen.Count >= SeenKeys) return false;
                list = new List<float[][]>(); seen[digitsText] = list;
            }
            foreach (float[][] v in list)
            {
                if (v.Length != L) continue;
                float mx = 0;
                for (int i = 0; i < L; i++) mx = Math.Max(mx, Dist(cols[n + i].F, v[i]));
                if (mx <= 1f) return false;   // 이미 있는 모양
            }
            var nv = new float[L][];
            for (int i = 0; i < L; i++) nv[i] = cols[n + i].F;
            if (list.Count >= SeenVariants) list.RemoveAt(0);
            list.Add(nv);
            return true;
        }

        // 이름 끝의 앞번호(흉노족5- 의 5)가 배운 숫자 모양으로 봐서 다른 숫자면 다른 이름 (5-2 ↔ 6-2 구분)
        static bool FloorOk(Prefix p, List<Col> cols)
        {
            string fd = MapOcr.FloorDigits(p.Text);
            int n = p.Cols.Count, start = n - 1 - fd.Length;
            if (fd.Length == 0 || start < 0) return true;
            for (int i = 0; i < fd.Length; i++)
            {
                Col c = cols[start + i];
                if (!DigitLike(c)) return true;   // 칸이 예상과 다르게 나뉘었으면 판단하지 않음
                float d, mg;
                char ch = ClassifyDigit(c.F, out d, out mg);
                if (ch != '?' && ch != fd[i]) return false;
            }
            return true;
        }

        static float NearestDigit(float[] f)
        {
            float best = float.MaxValue;
            foreach (var kv in digits) foreach (Sample s in kv.Value) best = Math.Min(best, Dist(f, s.F));
            return best;
        }

        // 배운 이름(숫자 앞 칸들)과 맞으면, 그 뒤에 숫자처럼 생긴 칸이 몇 개인지 (모르면 -1)
        // OCR이 "20"을 "2"로 읽는 것처럼 자리 수를 빼먹었는지 확인용
        public static int DigitCount(Bitmap src)
        {
            lock (lk)
            {
                Load();
                if (prefixes.Count == 0) return -1;
                List<Col> cols = Columns(Mask(src));
                int best = -1; float bestS = float.MaxValue;
                foreach (Prefix p in prefixes)
                {
                    int n = p.Cols.Count;
                    if (p.Count < 2 || n >= cols.Count || cols.Count - n > 3) continue;
                    float sum = 0, mx = 0;
                    for (int i = 0; i < n; i++) { float d = Dist(cols[i].F, p.Cols[i]); sum += d; mx = Math.Max(mx, d); }
                    if (mx > PrefixMax || sum / n > PrefixAvg) continue;
                    if (!FloorOk(p, cols)) continue;
                    bool ok = true;
                    // 남은 칸이 모두 배운 숫자 중 하나와 꽤 닮아야 함 (숫자 하나가 두 조각으로 갈라진 경우는 세지 않음)
                    for (int i = n; i < cols.Count; i++) if (!DigitLike(cols[i]) || NearestDigit(cols[i].F) > DigitMax + DigitMargin) { ok = false; break; }
                    // 여러 이름이 맞으면 더 긴 이름 우선 (짧은 이름이면 숫자 칸을 더 많이 셈)
                    if (ok && (best < 0 || cols.Count - n < best || (cols.Count - n == best && sum / n < bestS))) { bestS = sum / n; best = cols.Count - n; }
                }
                return best;
            }
        }

        // ── 배우기 ── digitsText = 굴 번호 숫자 (예: "10"), prefixText = 표시용 이름
        public static bool Learn(Bitmap src, string digitsText, string prefixText)
        {
            if (string.IsNullOrEmpty(digitsText) || digitsText.Length > 3) return false;
            foreach (char ch in digitsText) if (ch < '0' || ch > '9') return false;
            lock (lk)
            {
                Load();
                List<Col> cols = Columns(Mask(src));
                int L = digitsText.Length, n = cols.Count - L;
                if (n < 1) return false;
                for (int i = 0; i < L; i++) if (!DigitLike(cols[n + i])) return false;
                if (DigitLike(cols[n - 1]) && cols[n - 1].F[NF + 1] > 0.8f && cols[n - 1].F[NF] < 0.75f) return false; // 숫자 바로 앞도 숫자 같으면 자리 수가 안 맞을 수 있음
                // 이미 다른 굴 번호로 확인한 모양과 똑같으면 OCR이 틀린 것 → 배우지 않음 (예: 10 화면을 "70"이라고)
                float sd; string other = MatchSeen(cols, n, out sd);
                if (other != null && other != digitsText) return false;
                // 이 굴 번호의 숫자 모양 통째로 기억 (모양 비교로 읽을 때 이것과 맞춰 봄)
                bool changed = AddSeen(digitsText, cols, n);
                // 다른 숫자 모양과 헷갈리면 숫자 한 글자 모양은 배우지 않음 (숫자 칸 수 세기에만 쓰는 값)
                bool learnDigits = true;
                for (int i = 0; i < L && learnDigits; i++)
                    foreach (var kv in digits)
                    {
                        if (kv.Key == digitsText[i]) continue;
                        foreach (Sample s in kv.Value) if (Dist(cols[n + i].F, s.F) <= DigitMax + DigitMargin) { learnDigits = false; break; }
                        if (!learnDigits) break;
                    }
                for (int i = 0; i < L && learnDigits; i++)
                {
                    char c = digitsText[i];
                    List<Sample> list;
                    if (!digits.TryGetValue(c, out list)) { list = new List<Sample>(); digits[c] = list; }
                    Sample near = null; float nd = float.MaxValue;
                    foreach (Sample s in list) { float d = Dist(cols[n + i].F, s.F); if (d < nd) { nd = d; near = s; } }
                    if (near != null && nd <= 1.5f) { if (near.Count < 9) { near.Count++; changed |= near.Count <= 2; } }
                    else if (list.Count < MaxSamples) { list.Add(new Sample { F = cols[n + i].F, Count = 1 }); changed = true; }
                }
                // 이름 부분
                Prefix found = null;
                string wantFloor = MapOcr.FloorDigits(prefixText);
                foreach (Prefix p in prefixes)
                {
                    if (p.Cols.Count != n) continue;
                    if (MapOcr.FloorDigits(p.Text) != wantFloor) continue;   // 흉노족5- 와 흉노족6- 는 따로 배움
                    float sum = 0, mx = 0;
                    for (int i = 0; i < n; i++) { float d = Dist(cols[i].F, p.Cols[i]); sum += d; mx = Math.Max(mx, d); }
                    if (mx <= PrefixMax && sum / n <= PrefixAvg) { found = p; break; }
                }
                if (found != null) { if (found.Count < 9) { found.Count++; changed |= found.Count <= 2; } }
                else
                {
                    if (prefixes.Count >= MaxPrefixes)
                    {
                        int lo = 0; for (int i = 1; i < prefixes.Count; i++) if (prefixes[i].Count < prefixes[lo].Count) lo = i;
                        prefixes.RemoveAt(lo);
                    }
                    var np = new Prefix { Text = (prefixText ?? "").Replace("|", "").Trim(), Count = 1 };
                    for (int i = 0; i < n; i++) np.Cols.Add(cols[i].F);
                    prefixes.Add(np);
                    changed = true;
                }
                if (changed) Save();
                return true;
            }
        }

        // 확인용 OCR과 다르게 읽은 숫자는 잊음 (다시 배움)
        public static void Forget(string digitsText)
        {
            lock (lk)
            {
                Load();
                foreach (char c in digitsText) digits.Remove(c);
                seen.Remove(digitsText);
                Save();
            }
        }

        public static string Summary()
        {
            lock (lk)
            {
                Load();
                var ds = new List<char>(digits.Keys); ds.Sort();
                int ready = 0; foreach (Prefix p in prefixes) if (p.Count >= 2) ready++;
                return "숫자 " + new string(ds.ToArray()) + " / 이름 " + ready + "개 / 굴 번호 " + seen.Count + "개";
            }
        }

        public static void Reset()
        {
            lock (lk) { digits.Clear(); prefixes.Clear(); seen.Clear(); loaded = true; }
        }

        // ── 저장 / 불러오기 ──
        static string Enc(float[] f)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < f.Length; i++) { if (i > 0) sb.Append(','); sb.Append((int)Math.Round(f[i] * 100)); }
            return sb.ToString();
        }

        static float[] Dec(string s)
        {
            string[] p = s.Split(',');
            if (p.Length != NF + 3) return null;
            var f = new float[NF + 3];
            for (int i = 0; i < p.Length; i++) f[i] = int.Parse(p[i], CultureInfo.InvariantCulture) / 100f;
            return f;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            digits.Clear(); prefixes.Clear(); seen.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    try
                    {
                        string[] p = line.Split('|');
                        if (p.Length == 4 && p[0] == "D" && p[1].Length == 1)
                        {
                            float[] f = Dec(p[3]);
                            if (f == null) continue;
                            List<Sample> list;
                            if (!digits.TryGetValue(p[1][0], out list)) { list = new List<Sample>(); digits[p[1][0]] = list; }
                            list.Add(new Sample { F = f, Count = int.Parse(p[2]) });
                        }
                        else if (p.Length == 4 && p[0] == "P")
                        {
                            var np = new Prefix { Text = p[1], Count = int.Parse(p[2]) };
                            foreach (string c in p[3].Split(';')) { float[] f = Dec(c); if (f != null) np.Cols.Add(f); }
                            if (np.Cols.Count > 0) prefixes.Add(np);
                        }
                        else if (p.Length == 3 && p[0] == "S")   // 굴 번호 숫자 모양 통째: S|16|칸1;칸2
                        {
                            var fs = new List<float[]>();
                            foreach (string c in p[2].Split(';')) { float[] f = Dec(c); if (f != null) fs.Add(f); }
                            if (fs.Count != p[1].Length) continue;
                            List<float[][]> list;
                            if (!seen.TryGetValue(p[1], out list)) { list = new List<float[][]>(); seen[p[1]] = list; }
                            if (list.Count < SeenVariants) list.Add(fs.ToArray());
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# 옛바 빌드 알리미 - 맵 이름 글자 모양 (자동으로 배운 것). 지우면 처음부터 다시 배웁니다.");
                var keys = new List<char>(digits.Keys); keys.Sort();
                foreach (char c in keys) foreach (Sample s in digits[c]) sb.AppendLine("D|" + c + "|" + s.Count + "|" + Enc(s.F));
                foreach (Prefix p in prefixes)
                {
                    var cs = new List<string>();
                    foreach (float[] f in p.Cols) cs.Add(Enc(f));
                    sb.AppendLine("P|" + p.Text + "|" + p.Count + "|" + string.Join(";", cs.ToArray()));
                }
                var sk = new List<string>(seen.Keys); sk.Sort();
                foreach (string k in sk)
                    foreach (float[][] v in seen[k])
                    {
                        var cs = new List<string>();
                        foreach (float[] f in v) cs.Add(Enc(f));
                        sb.AppendLine("S|" + k + "|" + string.Join(";", cs.ToArray()));
                    }
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        // 디버그: 칸 나누기 결과
        public static string DescribeColumns(Bitmap src)
        {
            List<Col> cols = Columns(Mask(src));
            var sb = new StringBuilder();
            foreach (Col c in cols)
                sb.Append("[" + c.X + "," + c.W + "x" + c.H + " a" + c.F[NF].ToString("0.00") + " h" + c.F[NF + 1].ToString("0.00") + "] ");
            return sb.ToString();
        }

        public static float DebugDist(Bitmap a, int ia, Bitmap b, int ib)
        {
            List<Col> ca = Columns(Mask(a)), cb = Columns(Mask(b));
            if (ia < 0) ia += ca.Count; if (ib < 0) ib += cb.Count;
            return Dist(ca[ia].F, cb[ib].F);
        }
    }
}
