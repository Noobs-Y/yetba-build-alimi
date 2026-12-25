using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace BuildAlimi
{
    // 경험치 한 번 읽은 결과
    public class ExpReadInfo
    {
        public long Value = -1;          // 최종 값 (-1 = 못 읽음)
        public List<string> Lines = new List<string>(); // 방식별 결과 (기록용)
        public string Method = "";        // 모양 / OCR
    }

    // 프로필 창의 경험치 숫자 줄(예: 7347681815)을 읽음
    // 이 영역은 숫자만 있는 자리라서 O→0, l→1 같은 바꿔치기를 함
    public static class ExpOcr
    {
        class Variant
        {
            public string Name; public int Mode; public int Scale; public bool Smooth;
            public Variant(string n, int m, int s, bool sm) { Name = n; Mode = m; Scale = s; Smooth = sm; }
        }
        const int Binary = 0, Hue = 1, Raw = 2;
        static readonly Variant[] Variants = {
            new Variant("색구분·3배·계단", Hue, 3, false),
            new Variant("색구분·3배·부드럽게", Hue, 3, true),
            new Variant("색구분·2배·부드럽게", Hue, 2, true),
            new Variant("밝기·3배·계단", Binary, 3, false),
            new Variant("밝기·3배·부드럽게", Binary, 3, true),
            new Variant("원본·3배·부드럽게", Raw, 3, true),
        };

        // ── 경험치 아이콘(모래더미) 찾기 ──
        // 영역을 프로필 창 전체로 잡아도 경험치 줄만 읽도록, 아이콘을 찾아 그 줄 오른쪽 숫자만 사용
        // 아이콘 모양은 2.5배 화면 기준 92×33을 절반으로 줄인 회색조
        const int IconW = 46, IconH = 16;
        const string IconHex = "2f4042424242424242424242424242424242424242424242424242424242424242424242424242424242424242421f272c303a33363633343030353a3c332d2c30333936322f322d2725326e5532312b2f2c2d333833323232323130232f353c4f46484540443d3e464c4f443a393f4548433d4259564c495db785434138393538424945424040403e3d243435384e544a3e3e454148473f424544474b4e38445777c7d3c7bbc0da9b534e4b3933373f4452493d3c3a3b4a222e383f44574a3d42494d493b3341434d4c413e3e89d4d7dfe0aa7581d3b16b54464d3f353c445344343a343a4d253f403d403f3e3d4a8f5578714899a8ab72374a9ac4d7a6c5a99da971cfcfb5a05ca17b434b8e567693509479492540494b3f3c74734070a691594681c199503951bacbc9c1d39e6c7baddaaa736d5bcd944b557da88b6454765d3a253c474c3c3f7a8f6878d2a76c6c789c6b3b424eb8c9c8c4d59b616fb3d49e696d78b697757761a77438504a3e352b606c673d3f5ba8dbdce0ded7ca9b7c6e6c6e59a8b2a67dbe8f77916591abb4b2cd9ca6b8b07c4c4a4f513b3b3e38accbc35a4993dfe1e1e1e0d1b163a9b8b9b07a62514668caac6750433e7b7f58ccd9a7727bb95a5d6d5234384c2a586270b1bccee1e1e1e1d4c4b46b67768285aabe916dae8f6c52545136464c51c3a1afc5bd96b595673d303d50253c404e9ea4a6a6a3a4a399908b6b5b607994bfa8887ac3a08b695550423b3949907f97b5aa71aa88573b36434f25424647493f404545493f3f4a5c8a61577090984c4d6395a8a6764a4854493a38445d5d5a5643564a3b3f404546274a4d4a3e3c38414d4e3f3c5274b5535153454f464b51545951413d4b4f4d3d32454e473f40403c37343e403d3c2c514a3c41424a4d463f4043434873648f8a534c6291ad574a484647515748383947555458615f3e434d47463f3c47676a6768696b6b6967686968686f7079786c6a6f7a806d6a6a6a6a6c6c6967676a6c6c6d706f68696b6a6a6867";
        static float[] iconT; static float iconStd;
        public const double IconMinScore = 0.6;
        static Rectangle lastIcon = Rectangle.Empty; static Size lastIconSrc; static double lastScale = 1;
        static Size iconSeenSize = Size.Empty; // 이 크기의 영역에서 아이콘을 찾은 적 있음

        // 경험치 위치를 새로 잡으면 호출
        public static void ResetIcon() { lastIcon = Rectangle.Empty; iconSeenSize = Size.Empty; }

        static void LoadIcon()
        {
            if (iconT != null) return;
            var a = new float[IconW * IconH];
            for (int i = 0; i < a.Length; i++) a[i] = Convert.ToInt32(IconHex.Substring(i * 2, 2), 16);
            float mean = 0; foreach (float v in a) mean += v; mean /= a.Length;
            double ss = 0;
            for (int i = 0; i < a.Length; i++) { a[i] -= mean; ss += a[i] * a[i]; }
            iconStd = (float)Math.Sqrt(ss);
            iconT = a;
        }

        static float[,] GrayResized(Bitmap src, double f, out int w, out int h)
        {
            w = Math.Max(1, (int)Math.Round(src.Width * f)); h = Math.Max(1, (int)Math.Round(src.Height * f));
            var g = new float[w, h];
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics gr = Graphics.FromImage(b))
                {
                    gr.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    gr.PixelOffsetMode = PixelOffsetMode.Half;
                    gr.DrawImage(src, 0, 0, w, h);
                }
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px = new byte[bd.Stride * h];
                Marshal.Copy(bd.Scan0, px, 0, px.Length);
                b.UnlockBits(bd);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * bd.Stride + x * 4;
                        g[x, y] = 0.114f * px[i] + 0.587f * px[i + 1] + 0.299f * px[i + 2];
                    }
            }
            return g;
        }

        // (x0..x1, y0..y1) 범위에서 가장 비슷한 위치 (정규화 상관계수, 1 = 똑같음)
        static double Match(float[,] g, int w, int h, int x0, int x1, int y0, int y1, out int bx, out int by)
        {
            bx = by = -1; double best = -1;
            int n = IconW * IconH;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(w - IconW, x1); y1 = Math.Min(h - IconH, y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double sum = 0, sum2 = 0, cross = 0;
                    int k = 0;
                    for (int ty = 0; ty < IconH; ty++)
                        for (int tx = 0; tx < IconW; tx++, k++)
                        {
                            float v = g[x + tx, y + ty];
                            sum += v; sum2 += v * v; cross += v * iconT[k];
                        }
                    double var = sum2 - sum * sum / n;
                    if (var < 1) continue;
                    double s = cross / (Math.Sqrt(var) * iconStd);
                    if (s > best) { best = s; bx = x; by = y; }
                }
            return best;
        }

        // 아이콘 위치 (src 좌표). 못 찾으면 Empty
        public static Rectangle FindIcon(Bitmap src, out double score)
        {
            LoadIcon();
            score = -1;
            // 직전 위치 근처부터 확인 (매번 전체를 뒤지지 않게)
            if (!lastIcon.IsEmpty && lastIconSrc == src.Size)
            {
                double f = 0.5 / lastScale; int w, h, bx, by;
                float[,] g = GrayResized(src, f, out w, out h);
                int cx = (int)Math.Round(lastIcon.X * f), cy = (int)Math.Round(lastIcon.Y * f);
                score = Match(g, w, h, cx - 2, cx + 2, cy - 2, cy + 2, out bx, out by);
                if (score >= IconMinScore) { lastIcon = new Rectangle((int)(bx / f), (int)(by / f), (int)(IconW / f), (int)(IconH / f)); return lastIcon; }
            }
            double bestS = -1; Rectangle bestR = Rectangle.Empty; double bestScale = 1;
            foreach (double sc in new double[] { 1, 0.8, 1.25, 0.6, 1.5, 0.4, 2 }) // 게임 화면 배율이 달라도 찾도록
            {
                double f = 0.5 / sc; int w, h, bx, by;
                if (src.Width * f < IconW || src.Height * f < IconH) continue;
                float[,] g = GrayResized(src, f, out w, out h);
                double s = Match(g, w, h, 0, w, 0, h, out bx, out by);
                if (s > bestS) { bestS = s; bestScale = sc; bestR = new Rectangle((int)(bx / f), (int)(by / f), (int)(IconW / f), (int)(IconH / f)); }
                if (bestS >= 0.85) break;
            }
            score = bestS;
            if (bestS < IconMinScore) { lastIcon = Rectangle.Empty; return Rectangle.Empty; }
            lastIcon = bestR; lastIconSrc = src.Size; lastScale = bestScale;
            return bestR;
        }

        // 화면 전체처럼 큰 그림에서 아이콘 찾기 (영역 자동 찾기용). 직전 위치를 기억하지 않아 다른 스레드에서 써도 됨
        //   area = src 안에서 찾을 범위. 못 찾으면 Empty
        public static Rectangle FindIconAnywhere(Bitmap src, Rectangle area, out double score)
        {
            LoadIcon();
            score = -1;
            area.Intersect(new Rectangle(Point.Empty, src.Size));
            if (area.Width < IconW || area.Height < IconH) return Rectangle.Empty;
            Rectangle best = Rectangle.Empty;
            using (Bitmap crop = src.Clone(area, PixelFormat.Format32bppArgb))
                foreach (double sc in new double[] { 1, 0.9, 1.1, 0.8, 1.25, 0.7, 1.4, 0.6, 1.6, 0.5, 1.8, 0.45, 2, 0.4 })
                {
                    double f = 0.5 / sc; int w, h, bx, by;
                    if (crop.Width * f < IconW || crop.Height * f < IconH) continue;
                    float[,] g = GrayResized(crop, f, out w, out h);
                    double s = Match(g, w, h, 0, w, 0, h, out bx, out by);
                    if (s > score) { score = s; best = new Rectangle(area.X + (int)(bx / f), area.Y + (int)(by / f), (int)(IconW / f), (int)(IconH / f)); }
                    if (score >= 0.9) break;
                }
            return score >= IconMinScore ? best : Rectangle.Empty;
        }

        public static int IconOverlap = 30; // 아이콘 칸 오른쪽 몇 %를 숫자 줄에 포함할지

        public static ExpReadInfo Read(Bitmap src)
        {
            var info = new ExpReadInfo();
            if (src == null) return info;
            // 아이콘이 보이면 그 줄 오른쪽만 잘라서 읽음
            double isc;
            Rectangle ic = Rectangle.Empty;
            try { ic = FindIcon(src, out isc); } catch { isc = -1; }
            if (ic.IsEmpty && iconSeenSize == src.Size)
            {
                // 이 영역에서 아이콘을 본 적이 있는데 지금 안 보임 = 게임 창이 내려갔거나 다른 창에 가려짐
                // → 영역 전체를 읽으면 엉뚱한 숫자를 경험치로 받아들일 수 있어서 건너뜀
                info.Lines.Add("[아이콘] 안 보임 (일치 " + isc.ToString("0.00") + ") → 창이 내려갔거나 가려진 것으로 보고 건너뜀");
                return info;
            }
            if (!ic.IsEmpty)
            {
                iconSeenSize = src.Size;
                // 숫자는 오른쪽 정렬이라 200억대(맨 앞 2)부터 아이콘 바로 옆까지 옴.
                // 아이콘 칸을 실제보다 크게 잡으면 맨 앞자리가 잘려서, 아이콘 끝보다 조금 왼쪽부터 읽음
                int x0 = Math.Max(0, Math.Min(src.Width - 1, ic.Right - ic.Width * IconOverlap / 100));
                int y0 = Math.Max(0, ic.Y - ic.Height / 4), y1 = Math.Min(src.Height, ic.Bottom + ic.Height / 4);
                if (src.Width - x0 >= ic.Width && y1 - y0 >= 8)
                    using (Bitmap line = src.Clone(new Rectangle(x0, y0, src.Width - x0, y1 - y0), PixelFormat.Format32bppArgb))
                    {
                        ExpReadInfo r = ReadLine(line);
                        r.Lines.Insert(0, "[아이콘] 찾음 (" + ic.X + "," + ic.Y + ", 일치 " + isc.ToString("0.00") + ") → 그 줄만 읽음");
                        return r;
                    }
            }
            info = ReadLine(src);
            info.Lines.Insert(0, "[아이콘] 없음 (일치 " + isc.ToString("0.00") + ") → 영역 전체를 한 줄로 읽음");
            return info;
        }

        static ExpReadInfo ReadLine(Bitmap src)
        {
            var info = new ExpReadInfo();
            long val;
            // 1) 숫자 모양 비교 (기본)
            var log = new StringBuilder();
            string shape = null;
            try { shape = ReadByShape(src, log); } catch (Exception ex) { log.Append("오류 " + ex.Message); }
            info.Lines.Add("[모양 비교] " + log + " → " + (shape ?? "실패"));
            if (shape != null && shape.Length <= 15 && long.TryParse(shape, out val)) { info.Value = val; info.Method = "모양"; return info; }

            // 2) 모양 비교가 애매하면 OCR 여러 방식 투표 (2개 이상 같은 값 + 경쟁 값보다 많아야 인정)
            var votes = new Dictionary<string, int>();
            foreach (Variant v in Variants)
            {
                string text, digits;
                using (Bitmap b = Preprocess(src, v.Mode, v.Scale, v.Smooth)) text = MapOcr.RunShared(b);
                digits = ToNumber(text);
                info.Lines.Add("[" + v.Name + "] \"" + text + "\" → " + (digits.Length > 0 ? digits : "—"));
                if (digits.Length == 0) continue;
                int c;
                votes.TryGetValue(digits, out c);
                votes[digits] = c + 1;
                if (c + 1 >= 3 && IsClearWinner(votes)) break;
            }
            string best = null; int bestN = 0, secondN = 0;
            foreach (var kv in votes)
            {
                if (kv.Value > bestN) { secondN = bestN; best = kv.Key; bestN = kv.Value; }
                else if (kv.Value > secondN) secondN = kv.Value;
            }
            if (best != null && bestN >= 2 && bestN > secondN && best.Length <= 15 && long.TryParse(best, out val)) { info.Value = val; info.Method = "OCR"; }
            return info;
        }

        static bool IsClearWinner(Dictionary<string, int> votes)
        {
            int top = 0, second = 0;
            foreach (int n in votes.Values) { if (n > top) { second = top; top = n; } else if (n > second) second = n; }
            return top >= 2 && second == 0;
        }

        // OCR 글자 → 숫자 문자열. 숫자 자리에서 흔히 헷갈리는 글자는 숫자로 바꿈
        public static string ToNumber(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var runs = new List<string>();
            var sb = new StringBuilder();
            foreach (char ch0 in text)
            {
                char ch = ch0;
                switch (ch)
                {
                    case 'O': case 'o': case 'D': case 'Q': ch = '0'; break;
                    case 'l': case 'I': case '|': case 'i': case '!': case 'L': ch = '1'; break;
                    case 'Z': case 'z': ch = '2'; break;
                    case 'S': case 's': ch = '5'; break;
                    case 'B': ch = '8'; break;
                    case 'g': case 'q': ch = '9'; break;
                    case 'b': case 'G': ch = '6'; break;
                }
                if (ch >= '0' && ch <= '9') sb.Append(ch);
                else if (ch == ' ' || ch == ',' || ch == '.' || ch == '\'' || ch == '`') { } // 숫자 사이 공백·쉼표는 무시
                else { if (sb.Length > 0) runs.Add(sb.ToString()); sb.Length = 0; }
            }
            if (sb.Length > 0) runs.Add(sb.ToString());
            string best = "";
            foreach (string r in runs) if (r.Length > best.Length) best = r;
            // 앞자리 0 제거 (단, 0 하나는 남김)
            best = best.TrimStart('0');
            if (best.Length == 0 && runs.Count > 0 && runs.Exists(delegate(string r) { return r.Length > 0; })) best = "0";
            return best;
        }

        // 글씨만 검게, 나머지는 흰색으로
        public static Bitmap Preprocess(Bitmap src, int mode, int scale, bool smooth)
        {
            int pad = 12;
            Bitmap work = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(work)) g.DrawImage(src, 0, 0, src.Width, src.Height);
            if (mode != Raw)
            {
                BitmapData bd = work.LockBits(new Rectangle(0, 0, work.Width, work.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int len = bd.Stride * bd.Height;
                byte[] px = new byte[len];
                Marshal.Copy(bd.Scan0, px, 0, len);
                byte[] val = new byte[len / 4];
                int[] hist = new int[256];
                int cnt = 0;
                for (int i = 0, k = 0; i < len; i += 4, k++)
                {
                    int b = px[i], g = px[i + 1], r = px[i + 2];
                    int mx = Math.Max(r, Math.Max(g, b));
                    int m;
                    if (mode == Hue) // 갈색 배경(빨강>초록) vs 초록·노랑 글씨(초록≥빨강). 검은 테두리는 제외
                        m = mx < 40 ? 0 : Math.Max(1, Math.Min(255, g - r + 128));
                    else m = mx;     // 가장 밝은 채널
                    val[k] = (byte)m;
                    if (m > 0) { hist[m]++; cnt++; }
                }
                int th;
                if (mode == Hue) th = cnt > 0 ? Otsu(hist, cnt) : 128;
                else
                {
                    // 테두리(검정) / 배경(중간) / 글씨(밝음) → 기준을 두 번 나눔
                    int th1 = Otsu(hist, cnt);
                    int[] upper = new int[256]; int nUp = 0;
                    for (int t = th1 + 1; t < 256; t++) { upper[t] = hist[t]; nUp += hist[t]; }
                    th = nUp > 0 ? Otsu(upper, nUp) : th1;
                }
                for (int i = 0, k = 0; i < len; i += 4, k++)
                {
                    byte v = val[k] > th ? (byte)0 : (byte)255;
                    px[i] = v; px[i + 1] = v; px[i + 2] = v; px[i + 3] = 255;
                }
                Marshal.Copy(px, 0, bd.Scan0, len);
                work.UnlockBits(bd);
            }
            Bitmap outBmp = new Bitmap(src.Width * scale + pad * 2, src.Height * scale + pad * 2, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.Clear(mode == Raw ? Color.Black : Color.White);
                g.InterpolationMode = smooth ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(work, pad, pad, src.Width * scale, src.Height * scale);
            }
            work.Dispose();
            return outBmp;
        }

        // ── 글자 조각 나누기 (색 구분 흑백 → 이어진 덩어리 단위) ──
        public class Glyph { public int X, Y, W, H; public bool[,] M; }

        public static bool[,] Mask(Bitmap src)
        {
            using (Bitmap b = Preprocess(src, Hue, 1, false))
            {
                int pad = 12, w = src.Width, h = src.Height;
                var m = new bool[w, h];
                BitmapData bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px = new byte[bd.Stride * bd.Height];
                Marshal.Copy(bd.Scan0, px, 0, px.Length);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        m[x, y] = px[(y + pad) * bd.Stride + (x + pad) * 4] < 128;
                b.UnlockBits(bd);
                return m;
            }
        }

        public static List<Glyph> Segment(bool[,] m)
        {
            int w = m.GetLength(0), h = m.GetLength(1);
            int[,] lab = new int[w, h];
            var comps = new List<Glyph>();
            var pts = new List<List<Point>>();
            var stack = new Stack<Point>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!m[x, y] || lab[x, y] != 0) continue;
                    var list = new List<Point>();
                    int id = pts.Count + 1;
                    lab[x, y] = id; stack.Push(new Point(x, y));
                    while (stack.Count > 0)
                    {
                        Point p = stack.Pop(); list.Add(p);
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = p.X + dx, ny = p.Y + dy;
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !m[nx, ny] || lab[nx, ny] != 0) continue;
                                lab[nx, ny] = id; stack.Push(new Point(nx, ny));
                            }
                    }
                    pts.Add(list);
                }
            // 덩어리 → 상자
            var boxes = new List<Rectangle>();
            foreach (var list in pts)
            {
                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                foreach (Point p in list) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
                boxes.Add(Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1));
            }
            // 가장 큰 높이 기준으로 너무 작은 점·부스러기 제거
            int maxH = 0;
            foreach (Rectangle r in boxes) maxH = Math.Max(maxH, r.Height);
            var keep = new List<Rectangle>();
            foreach (Rectangle r in boxes) if (r.Height >= maxH * 0.6 && r.Height >= 5) keep.Add(r);
            // 같은 줄(세로 중심이 비슷)만 남김
            if (keep.Count > 0)
            {
                var cys = new List<int>(); foreach (Rectangle r in keep) cys.Add(r.Y + r.Height / 2);
                cys.Sort(); int mid = cys[cys.Count / 2];
                keep.RemoveAll(delegate(Rectangle r) { return Math.Abs(r.Y + r.Height / 2 - mid) > maxH / 2; });
            }
            keep.Sort(delegate(Rectangle a, Rectangle b) { return a.X.CompareTo(b.X); });
            // 가로로 크게 겹치는 조각은 한 글자로 합침
            for (int i = 0; i + 1 < keep.Count; )
            {
                Rectangle a = keep[i], b = keep[i + 1];
                int ov = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
                if (ov > Math.Min(a.Width, b.Width) * 0.6) { keep[i] = Rectangle.Union(a, b); keep.RemoveAt(i + 1); }
                else i++;
            }
            foreach (Rectangle r in keep)
            {
                var g = new Glyph { X = r.X, Y = r.Y, W = r.Width, H = r.Height, M = new bool[r.Width, r.Height] };
                for (int y = 0; y < r.Height; y++)
                    for (int x = 0; x < r.Width; x++)
                        g.M[x, y] = m[r.X + x, r.Y + y];
                comps.Add(g);
            }
            return comps;
        }

        public static string GlyphRows(Glyph g)
        {
            var sb = new StringBuilder();
            for (int y = 0; y < g.H; y++)
            {
                if (y > 0) sb.Append('/');
                for (int x = 0; x < g.W; x++) sb.Append(g.M[x, y] ? '#' : '.');
            }
            return sb.ToString();
        }

        // ── 숫자 모양 비교 (게임 글꼴 그대로 뽑아둔 모양) ──
        // 프로필 창 숫자 글꼴은 고정이라 모양 비교가 OCR보다 정확함. 크기가 달라도 6×9 칸으로 줄여서 비교
        static readonly string[] TemplateRows = {
            "7:..#############/..#############/..#############/###############/###############/..........#####/..........#####/..........#####/.......#####.../.......#####.../.....#####...../.....#####...../.....#####...../..#####......../..#####......../#######......../#######......../#######......../#####........../#####........../#####........../#####........../#####..........",
            "3:.....#############/.....#############/.....#############/..################/..################/..........#####.../..........#####.../..........#####.../.......#####....../.......#####....../.....#######....../.....#######....../.....#######....../.......########.../.......########.../..........#####.../..........#####.../..........#####.../..#############.../..#############.../..#############.../############....../############......",
            "4:..........#####/..........#####/..........#####/........#######/........#######/.....##########/.....##########/.....##########/...#####..#####/...#####..#####/#####.....#####/#####.....#####/#####.....#####/###############/###############/###############/###############/###############/..........#####/..........#####/..........#####/..........#####/..........#####",
            "6:.......########/.......########/.......########/.....#######.../.....#######.../..#####......../..#####......../..#####......../..##########.../..##########.../#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####..########/#####..########/#####..########/############.../############.../############.../..########...../..########.....",
            "8:.....##########.../.....##########.../.....##########.../...#####.....#####/...#####.....#####/...#####..########/...#####..########/...#####..########/.....##########.../.....##########.../...##########...../...##########...../...##########...../#####.....#####.../#####.....#####.../#####.....#####.../#####.....#####.../#####.....#####.../#####...#######.../#####...#######.../#####...#######.../...##########...../...##########.....",
            "8:.....##########../.....##########../.....##########../..#####.....#####/..#####.....#####/..#####...#######/..#####...#######/..#####...#######/.....##########../.....##########../..##########...../..##########...../..##########...../#####.....#####../#####.....#####../#####.....#####../#####.....#####../#####.....#####../#####..########../#####..########../#####..########../..##########...../..##########.....",
            "1:.....######...../.....######...../.....######...../...########...../...########...../###########...../###########...../###########...../.....######...../.....######...../.....######...../.....######...../.....######...../.....######...../.....######...../.....######...../.....######...../.....######...../...#############/...#############/...#############/#############.../#############...",
            "1:.....#####...../.....#####...../.....#####...../...#######...../...#######...../##########...../##########...../##########...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../.....#####...../...############/...############/...############/#############../#############..",
            "5:.....#############/.....#############/.....#############/.....###########../.....###########../...#####........../...#####........../...#####........../...##########...../...##########...../...#############../...#############../...#############../..........######../..........######../........########../........########../........########../...##########...../...##########...../...##########...../##########......../##########........",
            "9:.....#######.../.....#######.../.....#######.../..#####...#####/..#####...#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/###############/###############/###############/..##########.../..##########.../.......#####.../.......#####.../.......#####.../..########...../..########...../..########...../#######......../#######........",
            "9:.....########../.....########../.....########../...#####..#####/...#####..#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/###############/###############/###############/...##########../...##########../........#####../........#####../........#####../...#######...../...#######...../...#######...../########......./########.......",
            "0:.....#####...../.....#####...../.....#####...../...##########../...##########../#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/#####.....#####/...##########../...##########../...##########../.....#####...../.....#####.....",
            "7:...#############/...#############/...#############/################/################/...........#####/...........#####/...........#####/........#####.../........#####.../.....######...../.....######...../.....######...../...#####......../...#####......../########......../########......../########......../#####.........../#####.........../#####.........../#####.........../#####...........",
            "5:.....#############/.....#############/.....#############/.....##########.../.....##########.../..#####.........../..#####.........../..#####.........../..##########....../..##########....../..#############.../..#############.../..#############.../..........#####.../..........#####.../.......########.../.......########.../.......########.../..##########....../..##########....../..##########....../##########......../##########........",
            "2:.....#######...../.....#######...../.....#######...../..#############../..#############../#####.....#####../#####.....#####../#####.....#####../..........#####../..........#####../..........#####../..........#####../..........#####../.......#####...../.......#####...../.....#####......./.....#####......./.....#####......./..###############/..###############/..###############/..###############/..###############",
        };
        const int GW = 6, GH = 9;
        class Tpl { public char D; public float[] F; public float Aspect; }
        static List<Tpl> templates;

        static float[] Features(bool[,] m, int x0, int y0, int w, int h)
        {
            var f = new float[GW * GH];
            for (int gy = 0; gy < GH; gy++)
                for (int gx = 0; gx < GW; gx++)
                {
                    int ax = x0 + gx * w / GW, bx = x0 + Math.Max(gx * w / GW + 1, (gx + 1) * w / GW);
                    int ay = y0 + gy * h / GH, by = y0 + Math.Max(gy * h / GH + 1, (gy + 1) * h / GH);
                    int on = 0, all = 0;
                    for (int y = ay; y < by; y++) for (int x = ax; x < bx; x++) { all++; if (m[x, y]) on++; }
                    f[gy * GW + gx] = all > 0 ? on / (float)all : 0f;
                }
            return f;
        }

        static void LoadTemplates()
        {
            if (templates != null) return;
            var list = new List<Tpl>();
            foreach (string s in TemplateRows)
            {
                string[] rows = s.Substring(2).Split('/');
                int h = rows.Length, w = rows[0].Length;
                var m = new bool[w, h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) m[x, y] = rows[y][x] == '#';
                list.Add(new Tpl { D = s[0], F = Features(m, 0, 0, w, h), Aspect = w / (float)h });
            }
            templates = list;
        }

        // 한 글자 판정: 가장 비슷한 숫자와 차이(작을수록 비슷)
        public static char Classify(Glyph g, out float dist, out float margin)
        {
            LoadTemplates();
            float[] f = Features(g.M, 0, 0, g.W, g.H);
            float asp = g.W / (float)g.H;
            float best = float.MaxValue; char bd = '?';
            var bestPer = new Dictionary<char, float>();
            foreach (Tpl t in templates)
            {
                float d = 0;
                for (int i = 0; i < f.Length; i++) d += Math.Abs(f[i] - t.F[i]);
                d += Math.Abs(asp - t.Aspect) * 8f;
                float prev;
                if (!bestPer.TryGetValue(t.D, out prev) || d < prev) bestPer[t.D] = d;
                if (d < best) { best = d; bd = t.D; }
            }
            float second = float.MaxValue;
            foreach (var kv in bestPer) if (kv.Key != bd && kv.Value < second) second = kv.Value;
            dist = best; margin = second - best;
            return bd;
        }

        public const float MaxDist = 9f, MinMargin = 2.5f;

        // 모양 비교로 읽기. 확실하지 않으면 null
        public static string ReadByShape(Bitmap src, StringBuilder log)
        {
            // 작게 잡힌 영역(게임 배율이 낮을 때)은 계단식으로 키운 뒤 비교
            int k = (int)Math.Ceiling(48.0 / Math.Max(1, src.Height));
            List<Glyph> gs;
            if (k >= 2)
                using (Bitmap big = new Bitmap(src.Width * k, src.Height * k, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(src, 0, 0, big.Width, big.Height);
                    }
                    gs = Segment(Mask(big));
                }
            else gs = Segment(Mask(src));
            if (gs.Count == 0) { if (log != null) log.Append("글자 없음"); return null; }
            var chars = new char[gs.Count]; var good = new bool[gs.Count];
            for (int i = 0; i < gs.Count; i++)
            {
                float d, mg;
                chars[i] = Classify(gs[i], out d, out mg);
                good[i] = (d <= MaxDist && mg >= MinMargin) || (d <= 14f && mg >= 4f); // 흐릿해도 2등과 차이가 크면 인정
                if (log != null) log.Append(good[i] ? chars[i].ToString() : "(" + chars[i] + "?" + d.ToString("0.0") + "/" + mg.ToString("0.0") + ")");
            }
            // 가장 긴 '확실한 숫자' 연속 구간 (간격이 너무 벌어지면 끊음). 구간 양쪽 끝 바깥 조각(아이콘 등)은 무시
            int maxH = 0; foreach (Glyph g in gs) maxH = Math.Max(maxH, g.H);
            int bs = -1, bl = 0;
            for (int i = 0; i < gs.Count; )
            {
                if (!good[i]) { i++; continue; }
                int j = i + 1;
                while (j < gs.Count && good[j] && gs[j].X - (gs[j - 1].X + gs[j - 1].W) < maxH) j++;
                if (j - i > bl) { bs = i; bl = j - i; }
                i = j;
            }
            if (bl == 0) return null;
            // 구간 바로 옆에 붙어 있는 '애매한 조각'이 있으면 숫자 일부를 못 읽은 것 → 실패
            if (bs > 0 && gs[bs].X - (gs[bs - 1].X + gs[bs - 1].W) < maxH / 2) return null;
            int e = bs + bl;
            if (e < gs.Count && gs[e].X - (gs[e - 1].X + gs[e - 1].W) < maxH / 2) return null;
            return new string(chars, bs, bl).TrimStart('0').PadLeft(1, '0');
        }

        // ── 좌표 읽기 (프로필 창 맨 아래 십자 아이콘 줄, 예: 0028 0016) ──
        // Read()로 경험치 아이콘을 찾은 같은 그림에서 호출. 좌표 줄은 경험치 줄 두 칸 아래
        // 숫자 8개를 모두 확실하게 읽어야 인정. 못 읽으면 (-1,-1)
        public static Point ReadCoords(Bitmap src, StringBuilder log)
        {
            if (src == null) return new Point(-1, -1);
            Rectangle r = CoordLine(src.Size);
            if (r.IsEmpty) { if (log != null) log.Append("아이콘 없음 / 좌표 줄이 영역 밖"); return new Point(-1, -1); }
            using (Bitmap line = src.Clone(r, PixelFormat.Format32bppArgb)) return ReadCoordLine(line, log);
        }

        // 경험치 영역(크기 src) 안에서 좌표 줄 자리. 경험치 아이콘을 아직 못 찾았으면 Empty
        //   (스킬 범위 칸이 캐릭을 따라가도록 이 줄만 자주 찍어 읽음)
        public static Rectangle CoordLine(Size src)
        {
            Rectangle ic = lastIcon;
            if (ic.IsEmpty || lastIconSrc != src) return Rectangle.Empty;
            int x0 = Math.Min(src.Width - 1, ic.Right);
            int y0 = Math.Min(src.Height - 1, ic.Bottom + (int)(ic.Height * 0.8));
            int y1 = Math.Min(src.Height, ic.Bottom + (int)(ic.Height * 2.3));
            if (y1 - y0 < 6 || src.Width - x0 < ic.Width) return Rectangle.Empty;
            return new Rectangle(x0, y0, src.Width - x0, y1 - y0);
        }

        // 게임의 쿨타임 표시 창(반투명 검은 판)이 좌표 줄을 일부 덮으면 그쪽 숫자만 어두움 → 못 읽으면 밝기 기준을 낮춰 다시
        static readonly int[][] CoordBright = { new[] { 170, 140 }, new[] { 135, 112 }, new[] { 110, 90 } };

        public static Point ReadCoordLine(Bitmap line, StringBuilder log)
        {
            Point p = ReadCoordLine(line, log, CoordBright[0][0], CoordBright[0][1]);
            if (p.X >= 0) return p;
            Rectangle near = Rectangle.Empty; // 오른쪽 끝 창 테두리가 방해하면 조금씩 잘라 가며 찾음
            for (int i = 0; i < CoordBright.Length && near.IsEmpty; i++)
                for (int t = 0; t <= 12 && near.IsEmpty; t += 6)
                    using (Bitmap part = line.Clone(new Rectangle(0, 0, line.Width * (100 - t) / 100, line.Height), PixelFormat.Format32bppArgb)) near = DigitBand(part, CoordBright[i]);
            if (near.IsEmpty) return p;
            // 덮이지 않은 밝은 숫자가 그 오른쪽에 더 있으면 거기까지
            foreach (Glyph g in Segment(BrightMask(line)))
                if (Math.Abs(g.Y - near.Y) <= near.Height / 4 && Math.Abs(g.Y + g.H - near.Bottom) <= near.Height / 4 && g.X + g.W > near.Right)
                    near.Width = Math.Min(line.Width, g.X + g.W + 2) - near.X;
            using (Bitmap cut = line.Clone(near, PixelFormat.Format32bppArgb))
                for (int i = 1; i < CoordBright.Length && p.X < 0; i++)
                {
                    if (log != null) log.Append(" / 더 어둡게: ");
                    p = ReadCoordLine(cut, log, CoordBright[i][0], CoordBright[i][1]);
                }
            return p;
        }

        // 밝게 읽힌 숫자들이 놓인 띠 (왼쪽 끝부터 마지막 숫자까지). 창 테두리·윗줄은 빠짐. 숫자가 3개도 안 보이면 Empty
        static Rectangle DigitBand(Bitmap line, int[] bright)
        {
            List<Glyph> gs = Segment(BrightMask(line, bright[0], bright[1]));
            foreach (Glyph m in gs)
            {
                int n = 0, right = 0;
                foreach (Glyph g in gs)
                    if (Math.Abs(g.H - m.H) <= Math.Max(1, m.H / 8) && Math.Abs(g.Y - m.Y) <= Math.Max(1, m.H / 8) && g.W <= m.H) { n++; right = Math.Max(right, g.X + g.W); }
                if (n < 3 || n * 2 <= gs.Count) continue;
                int pad = Math.Max(1, m.H / 8);
                return Rectangle.FromLTRB(0, Math.Max(0, m.Y - pad), Math.Min(line.Width, right + pad), Math.Min(line.Height, m.Y + m.H + pad));
            }
            return Rectangle.Empty;
        }

        static Point ReadCoordLine(Bitmap line, StringBuilder log, int max, int green)
        {
            Point fail = new Point(-1, -1);
            List<Glyph> gs = Segment(BrightMask(line, max, green));
            // 창 테두리 같은 조각 제거: 숫자 높이·윗선과 다른 조각
            if (gs.Count > 8)
            {
                var hs = new List<int>(); foreach (Glyph g in gs) hs.Add(g.H);
                hs.Sort(); int mh = hs[hs.Count / 2];
                var ys = new List<int>(); foreach (Glyph g in gs) if (g.H == mh) ys.Add(g.Y);
                ys.Sort(); int my = ys[ys.Count / 2];
                gs.RemoveAll(delegate(Glyph g) { return Math.Abs(g.H - mh) > Math.Max(1, mh / 8) || Math.Abs(g.Y - my) > Math.Max(1, mh / 8); });
            }
            if (gs.Count != 8)
            {
                if (log != null) { log.Append("글자 " + gs.Count + "개:"); foreach (Glyph g in gs) log.Append(" " + g.X + "," + g.Y + "," + g.W + "x" + g.H); }
                return fail;
            }
            // 4자리 두 묶음: 가운데 틈이 가장 넓어야 함
            int mid = gs[4].X - (gs[3].X + gs[3].W);
            for (int i = 0; i + 1 < gs.Count; i++)
                if (i != 3 && gs[i + 1].X - (gs[i].X + gs[i].W) >= mid) { if (log != null) log.Append("묶음 구분 안 됨"); return fail; }
            var sb = new StringBuilder();
            foreach (Glyph g in gs)
            {
                float d, mg;
                char c = Classify(g, out d, out mg);
                // 좌표 줄은 숫자뿐이고 글씨가 깨끗해서 조금 더 너그럽게 (게임 속 0020의 2가 9.1로 아슬아슬하게 빠졌음)
                bool good = (d <= 11f && mg >= MinMargin) || (d <= 14f && mg >= 3.5f);
                if (!good) { if (log != null) log.Append(sb + "(" + c + "?" + d.ToString("0.0") + "/" + mg.ToString("0.0") + ")"); return fail; }
                sb.Append(c);
            }
            string s = sb.ToString();
            if (log != null) log.Append(s.Substring(0, 4) + " " + s.Substring(4));
            return new Point(int.Parse(s.Substring(0, 4)), int.Parse(s.Substring(4)));
        }

        // 밝은 글씨(흰·노랑)만 켬
        static bool[,] BrightMask(Bitmap src, int max = 170, int green = 140)
        {
            int w = src.Width, h = src.Height;
            var m = new bool[w, h];
            BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] px = new byte[bd.Stride * h];
            Marshal.Copy(bd.Scan0, px, 0, px.Length);
            src.UnlockBits(bd);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * bd.Stride + x * 4;
                    m[x, y] = Math.Max(px[i + 2], px[i + 1]) > max && px[i + 1] > green;
                }
            return m;
        }

        static int Otsu(int[] hist, int total)
        {
            double sum = 0;
            for (int i = 0; i < 256; i++) sum += i * (double)hist[i];
            double sumB = 0, best = -1; int wB = 0, th = 128;
            for (int t = 0; t < 256; t++)
            {
                wB += hist[t];
                if (wB == 0) continue;
                int wF = total - wB;
                if (wF == 0) break;
                sumB += t * (double)hist[t];
                double mB = sumB / wB, mF = (sum - sumB) / wF;
                double between = (double)wB * wF * (mB - mF) * (mB - mF);
                if (between > best) { best = between; th = t; }
            }
            return th;
        }

        // 1억 2345만 처럼 요약 (1만 미만은 그대로)
        public static string Korean(long v)
        {
            if (v < 0) return "-" + Korean(-v);
            long eok = v / 100000000L, man = (v % 100000000L) / 10000L;
            if (eok > 0) return man > 0 ? eok.ToString("#,0") + "억 " + man + "만" : eok.ToString("#,0") + "억";
            if (man > 0) return man + "만";
            return v.ToString("#,0");
        }
    }

    // 사냥 기록 계산 (화면 스레드에서만 사용)
    // 획득량 = 지금(또는 종료) 경험치 − 시작 경험치.
    // 잘못 읽은 값이 잠깐 인정돼도 다시 맞게 읽히면 바로 정상으로 돌아오도록 누적 계산은 하지 않음
    // 인정 기준 (같은 값이 연속으로 몇 번 읽혀야 하는지):
    //   늘어남 2번 / 10% 넘게 뜀·줄어듦 3번 / 자릿수 바뀜 10번 / 자릿수 2개 이상 차이 30번
    //   모양 비교가 아닌 OCR로 읽은 값은 +2번
    public class ExpTracker
    {
        public long Current = -1;        // 인정된 현재 경험치
        public long Start = -1;          // 시작 경험치
        public long EndValue = -1;       // 종료 순간 경험치 (종료 후 획득량 고정용)
        public bool Hunting;
        public bool Finished;
        public DateTime StartTime, EndTime;
        long cand = -2; int candCount; bool candSure = true;
        int heldNeed = int.MaxValue;               // 사냥 중 무시한 (자릿수 줄어든) 값을 다시 시작 때 받아들일 확인 횟수
        public const long MaxExp = 50000000000L;   // 게임 경험치 최대 500억

        public TimeSpan Elapsed
        {
            get
            {
                if (!Hunting && !Finished) return TimeSpan.Zero;
                return (Hunting ? DateTime.Now : EndTime) - StartTime;
            }
        }

        public long Gained
        {
            get
            {
                long cur = Finished ? EndValue : Current;
                return Start >= 0 && cur >= 0 ? Math.Max(0, cur - Start) : 0;
            }
        }

        // 시간당 획득량 (10초 미만은 계산 안 함)
        public long PerHour
        {
            get
            {
                if (Elapsed.TotalSeconds < 10 || Start < 0) return -1;
                return (long)(Gained / Elapsed.TotalHours);
            }
        }

        public bool Feed(long v) { return Feed(v, true); }

        // 읽은 값 넣기 (sure = 모양 비교로 읽음). 인정된 값이 바뀌면 true
        public bool Feed(long v, bool sure)
        {
            if (v < 0 || v > MaxExp) return false; // 경험치 최대 500억: 넘으면 잘못 읽은 값
            // 같은 값이 이어지거나, 사냥 중처럼 조금씩 늘어나는 값이 이어지면 한 줄기로 셈
            // (예전엔 똑같은 값만 셌더니, 경험치가 계속 오르는 동안엔 자릿수가 바뀐 값을 영영 인정 못 했음)
            // 오르는 값을 이어 세는 건 모양 비교로 확실히 읽은 값만 (OCR은 똑같은 값만)
            bool same = cand >= 0 && (v == cand || (sure && candSure && v > cand && v - cand <= Math.Max(cand / 50, 100000)));
            if (!same) candSure = true;
            candSure &= sure;
            if (same) candCount++; else candCount = 1;
            cand = v;
            if (v == Current) return false;
            int need = 2;
            if (Current >= 0)
            {
                int dl = Math.Abs(v.ToString().Length - Current.ToString().Length);
                if (dl >= 2) need = 30;
                else if (dl == 1) need = 10;
                else if (v < Current || v - Current > Current / 10) need = 3;
            }
            if (!sure) need += 2;
            // 사냥 중 자릿수가 줄어든 값은 맨 앞자리가 잘려 읽힌 것으로 보고 무시 (획득이 0으로 떨어지지 않게).
            // 진짜로 줄었으면(캐릭 바꿈 등) 사냥을 다시 시작할 때 받아들임
            if (Hunting && Current >= 0 && v.ToString().Length < Current.ToString().Length) { heldNeed = need; return false; }
            if (candCount < need) return false;
            Current = v;
            if (Hunting && Start < 0) Start = v;
            return true;
        }

        public void Begin()
        {
            Hunting = true; Finished = false;
            StartTime = DateTime.Now;
            EndValue = -1;
            // 지난 사냥 중 자릿수가 줄어 무시하던 값이 충분히 이어졌으면 이제 받아들임
            if (cand >= 0 && cand != Current && cand <= MaxExp && candCount >= Math.Min(heldNeed, 10)) Current = cand;
            heldNeed = int.MaxValue;
            Start = Current; // 아직 못 읽었으면 -1 → 처음 인정되는 값이 시작값
        }

        public void End()
        {
            if (!Hunting) return;
            Hunting = false; Finished = true;
            EndTime = DateTime.Now;
            EndValue = Current;
        }

        public void ResetReading() { Current = -1; cand = -2; candCount = 0; candSure = true; heldNeed = int.MaxValue; }
    }
}