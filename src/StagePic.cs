using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 굴 그림: exe 옆 "굴그림\사냥터\9.png" (없으면 "굴그림\9.png")를 출력창 옆에 띄움
    static class StagePics
    {
        public static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr h, out RECT r);
        struct RECT { public int L, T, R, B; }

        // UpdateLayeredWindow로 크기가 바뀐 창은 Form.Bounds가 옛 크기라 실제 창 크기를 읽음
        public static Rectangle RealBounds(Form f)
        {
            RECT r;
            if (f.IsHandleCreated && GetWindowRect(f.Handle, out r)) return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            return f.Bounds;
        }

        public static string Root { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "굴그림"); } }

        static string Clean(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }

        public static string GroundDir(string ground)
        {
            return string.IsNullOrEmpty(ground) ? Root : Path.Combine(Root, Clean(ground));
        }

        // 사냥터 폴더 → 굴그림 폴더 순서로, "9.png" 또는 "9굴.png"
        // 흉노족5-2 (코드 5002) 는 "5-2.png"·"5-2굴.png", plainToo 면 그다음 "2.png"·"2굴.png" 도 찾음
        public static string Find(string ground, int stage, bool plainToo)
        {
            if (stage < 0) return null;
            try
            {
                var names = new List<string>();
                string lb = StageCode.Label(stage);
                names.Add(lb); names.Add(lb + "굴");
                if (stage >= 1000 && !StageCode.IsNamed(stage) && plainToo) { string x = StageCode.X(stage).ToString(); names.Add(x); names.Add(x + "굴"); }
                // 이름마다: 이 PC에서 받은 그림(지도저장\굴) → 사용자가 넣은 그림(10굴.png) → 같이 온 그림(10굴_50x50.jpg)
                //   우리가 예전에 나눠 준 10굴.jpg 는 켤 때 OldPics 가 지움
                string[] dirs = { GroundDir(ground), Root };
                string caves = string.IsNullOrEmpty(ground) ? null : Path.Combine(WildMaps.CaveRoot, Clean(ground));
                foreach (string d in dirs)
                {
                    if (d == dirs[0])
                        for (int i = 0; i + 1 < names.Count; i += 2)   // 같은 굴의 두 이름 ("10", "10굴")
                        {
                            string[] two = { names[i], names[i + 1] };
                            if (caves != null) foreach (string nm in two) { string s = WildMaps.SizedFile(caves, nm); if (s != null) return s; }
                            foreach (string nm in two) foreach (string ext in Exts) if (File.Exists(Path.Combine(d, nm + ext))) return Path.Combine(d, nm + ext);
                            foreach (string nm in two) { string s = WildMaps.SizedFile(d, nm); if (s != null) return s; }
                        }
                    if (!Directory.Exists(d)) continue;
                    foreach (string name in names)
                        foreach (string ext in Exts)
                        {
                            string p = Path.Combine(d, name + ext);
                            if (File.Exists(p)) return p;
                        }
                }
            }
            catch { }
            return null;
        }

        static string cachePath;
        static DateTime cacheTime;
        static Bitmap cacheBmp;

        // 파일을 잠그지 않게 복사해서 읽음 (사용자가 그림을 바꿔 저장해도 됨)
        public static Bitmap Load(string path)
        {
            if (path == null) return null;
            try
            {
                DateTime t = File.GetLastWriteTimeUtc(path);
                if (path == cachePath && t == cacheTime && cacheBmp != null) return cacheBmp;
                Bitmap bmp;
                using (var ms = new MemoryStream(File.ReadAllBytes(path)))
                using (var img = Image.FromStream(ms))
                    bmp = new Bitmap(img);
                if (cacheBmp != null) cacheBmp.Dispose();
                cachePath = path; cacheTime = t; cacheBmp = bmp;
                return bmp;
            }
            catch { return null; }
        }
    }

    // 굴 그림 속 맵의 칸 배치 (게임 좌표 → 그림 픽셀)
    // 그림은 맵 전체를 진한 초록 바탕 위에 찍은 것. 바탕이 아닌 범위 = 맵, 왼쪽 위 = 좌표 (0,0)
    // 한 칸 크기는 그림마다 다름(확대 배율이 제각각) → 바닥 무늬가 되풀이되는 간격으로 후보를 찾음
    // 그림만으로는 한 칸인지 두 칸 묶음인지 헷갈릴 수 있어서, 실제로 읽은 좌표가 맵 크기를 넘으면
    // 더 촘촘한 후보로 바꾸고 그 최대 좌표를 exe 옆 굴그림칸.txt 에 기억함
    class PicGrid
    {
        public class Cand { public int Nx, Ny; public float Tx, Ty, Score; }

        public Rectangle Map;                       // 그림에서 맵 범위
        public List<Cand> Cands = new List<Cand>(); // 점수 높은 순
        public Cand Cur;                            // 지금 쓰는 후보 (없으면 점 안 찍음)
        string key;
        int maxX = -1, maxY = -1;                   // 이 맵에서 읽은 가장 큰 좌표
        bool isFixed;                               // 맵크기 표로 정한 크기 → 읽은 좌표로 바꾸지 않음 (다른 맵 좌표가 섞여 들어가도 안전)
        Point pending = new Point(-1, -1);          // 맵 크기를 넘는 좌표는 두 번 연속 읽혀야 인정

        public string Status
        {
            get
            {
                if (Cands.Count == 0) return "칸 크기를 못 찾음";
                if (Cur == null) return "칸 크기 후보가 좌표와 안 맞음";
                return "맵 " + Cur.Nx + "×" + Cur.Ny + "칸";
            }
        }

        // 칸 가운데 (그림 픽셀). 모르면 null
        // learn = 걸어서 이어진 좌표(순간이동 직후가 아님)라 맵 크기 학습에 써도 됨
        public PointF? ToPixel(int x, int y, bool learn)
        {
            if (x < 0 || y < 0 || x > 999 || y > 999) return null;
            if (learn && !isFixed && (x > maxX || y > maxY))
            {
                bool outside = Cur == null || x >= Cur.Nx || y >= Cur.Ny;
                // 맵 크기를 넘는 좌표는 그 근처에서 실제로 걸어 움직인 게 보여야 인정
                //   (같은 좌표가 두 번 = 굴 바뀐 직후 이전 맵 좌표가 남아 있는 것일 수 있음 — 제단1 28×32가 x=31 때문에 56×64가 됐었음)
                if (outside && (pending.X < 0 || pending == new Point(x, y) || Math.Abs(x - pending.X) > 3 || Math.Abs(y - pending.Y) > 3))
                { pending = new Point(x, y); return null; }
                pending = new Point(-1, -1);
                maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                if (outside) { Choose(); SaveSeen(key, maxX, maxY); }
            }
            if (Cur == null || x >= Cur.Nx || y >= Cur.Ny) return null;
            return new PointF(Map.X + (x + 0.5f) * Cur.Tx, Map.Y + (y + 0.5f) * Cur.Ty);
        }

        void Choose()
        {
            Cur = null;
            foreach (Cand c in Cands) if (c.Nx > maxX && c.Ny > maxY) { Cur = c; break; }
            if (Cur != null) return;
            // 맞는 후보가 없으면: 무늬가 2·3칸마다 되풀이된 것 → 점수 높은 후보를 2·3배로 촘촘하게 (북방39: 95×60 → 190×120)
            for (int k = 2; k <= 3 && Cur == null; k++)
                foreach (Cand c in Cands)
                    if (c.Nx * k > maxX && c.Ny * k > maxY)
                    { Cur = new Cand { Nx = c.Nx * k, Ny = c.Ny * k, Tx = c.Tx / k, Ty = c.Ty / k, Score = c.Score }; break; }
        }

        static readonly Dictionary<string, PicGrid> cache = new Dictionary<string, PicGrid>();

        public static PicGrid For(string path, Bitmap pic)
        {
            if (path == null || pic == null) return null;
            string k = SeenKey(path);
            PicGrid g;
            if (cache.TryGetValue(k + "|" + pic.Width + "x" + pic.Height, out g)) return g;
            WildMaps.Item wild = WildMaps.Of(path); Size got = wild != null ? wild.Tiles : WildMaps.SizeInName(path);
            if (!got.IsEmpty)   // 받아 온 지도: 그림 전체 = 맵 전체, 칸 수도 같이 받음
            {
                g = new PicGrid { isFixed = true, key = k, Map = new Rectangle(0, 0, pic.Width, pic.Height) };
                g.Cur = new Cand { Nx = got.Width, Ny = got.Height, Tx = pic.Width / (float)got.Width, Ty = pic.Height / (float)got.Height, Score = 1 };
                g.Cands.Add(g.Cur);
                cache[k + "|" + pic.Width + "x" + pic.Height] = g;
                return g;
            }
            g = null;
            try { g = Rift(k, pic); } catch { }
            if (g != null) { g.key = k; cache[k + "|" + pic.Width + "x" + pic.Height] = g; return g; }
            try { g = Analyze(pic); } catch { g = new PicGrid(); }
            g.key = k;
            Size fix = FixedSize(k);
            if (!fix.IsEmpty && g.Map.Width > 0)
            {
                g.Cur = new Cand { Nx = fix.Width, Ny = fix.Height, Tx = g.Map.Width / (float)fix.Width, Ty = g.Map.Height / (float)fix.Height, Score = 1 };
                g.Cands.Insert(0, g.Cur);
                g.isFixed = true;
            }
            else if (Trusted(k) && g.Cands.Count > 0) { g.isFixed = true; g.Cur = g.Cands[0]; }   // 기억한 최대 좌표(굴그림칸.txt)도 안 봄
            else
            {
                Point s;
                if (Seen().TryGetValue(k, out s)) { g.maxX = s.X; g.maxY = s.Y; }
                g.Choose();
            }
            cache[k + "|" + pic.Width + "x" + pic.Height] = g;
            return g;
        }

        // ── 균열: 나무 테두리(20px)를 두른 600×600 그림, 안쪽 560px 에 맵 ──
        //   20×20칸(한 칸 28px)이 기본. 33층 20×30, 34층 30×20(남는 쪽은 검정), 35~38층 30×30 (한 칸 18.67px)
        //   파란 출구 띠가 모든 층에서 칸 경계에 맞고, 게임 좌표(2층 출구 15,3 등)와도 맞음
        //   출구 이름표가 테두리 밖으로 나온 층은 그쪽으로 흰 여백이 6~14px 붙음 → 흰 점이 가장 적은 600×600 이 테두리 자리
        static PicGrid Rift(string key, Bitmap pic)
        {
            const int Full = 600, Frame = 20;
            int w = pic.Width, h = pic.Height;
            if (Path.GetDirectoryName(key) != "균열" || w < Full || h < Full || w > Full + 40 || h > Full + 40) return null;
            var cols = new int[w]; var rows = new int[h];
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics gr = Graphics.FromImage(b)) gr.DrawImage(pic, 0, 0, w, h);
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px = new byte[bd.Stride * h]; int stride = bd.Stride;
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length);
                b.UnlockBits(bd);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        if (px[i] > 200 && px[i + 1] > 200 && px[i + 2] > 200) { cols[x]++; rows[y]++; }
                    }
            }
            int left = Quiet(cols, Full) + Frame, top = Quiet(rows, Full) + Frame, inner = Full - Frame * 2;
            Size n = FixedSize(key); // 맵크기.txt 가 있으면 그 크기
            if (n.IsEmpty)
            {
                string f = Path.GetFileNameWithoutExtension(key);
                n = f == "33굴" ? new Size(20, 30) : f == "34굴" ? new Size(30, 20)
                    : f == "35굴" || f == "36굴" || f == "37굴" || f == "38굴" ? new Size(30, 30) : new Size(20, 20);
            }
            float t = inner / (float)Math.Max(n.Width, n.Height);
            var g = new PicGrid { isFixed = true };
            g.Map = new Rectangle(left + (int)Math.Round((inner - t * n.Width) / 2), top + (int)Math.Round((inner - t * n.Height) / 2),
                (int)Math.Round(t * n.Width), (int)Math.Round(t * n.Height));
            g.Cur = new Cand { Nx = n.Width, Ny = n.Height, Tx = t, Ty = t, Score = 1 };
            g.Cands.Add(g.Cur);
            return g;
        }

        // 길이 len 구간 중 합이 가장 작은 곳의 시작
        static int Quiet(int[] v, int len)
        {
            int best = 0, sum = 0;
            for (int i = 0; i < len; i++) sum += v[i];
            int min = sum;
            for (int o = 1; o + len <= v.Length; o++)
            {
                sum += v[o + len - 1] - v[o - 1];
                if (sum < min) { min = sum; best = o; }
            }
            return best;
        }

        // ── 그림 무늬만으로 칸 수가 맞게 잡히는 사냥터 → 읽은 좌표로 크기를 바꾸지 않음 ──
        //   굴을 옮긴 뒤 그림이 늦게 바뀌면 다른 굴 좌표가 섞여 들어가 맵이 두 배로 커짐
        //   (제단2 26×42 → 좌표 29,13 때문에 52×84, 제단5·7도 같음). 틀린 굴은 아래 표나 맵크기.txt 로
        //   북방(무늬가 흐림)은 좌표로 배워야 해서 뺌. 균열은 위 Rift
        static readonly HashSet<string> trusted = new HashSet<string> { "제단", "흉노족", "난파선", "유적", "화산굴", "갯바위" };
        static bool Trusted(string key) { return trusted.Contains(Path.GetDirectoryName(key) ?? ""); }

        // ── 그림으로 칸 수를 잘못 잡는 굴의 실제 크기 ──
        //   기본값 + exe 옆 맵크기.txt ("흉노족\10굴=50x50", 확장자 빼고)
        //   흉노족10: 그림 무늬로는 110×107로 잡히지만 게임에서 좌표 45일 때 캐릭 화면 위치로 세로 50칸 (같은 모양인 5-10굴도 50×50)
        static readonly Dictionary<string, Size> fixedDefault = new Dictionary<string, Size>(StringComparer.OrdinalIgnoreCase)
        {
            { "흉노족\\10굴", new Size(50, 50) },
            // 천상계제이계11: 그림 타일 10×10, 타일 하나 = 2칸 (좌표 11,13 위치로 사용자 확인). 무늬로는 15×15로 잡힘
            { "레이드\\천상계제이계11", new Size(20, 20) },
            // 해골왕의방: 게임 화면 기둥 간격으로 잼 (그림 20px = 땅 1칸), 좌표 16,12 캐릭 위치와 맞음
            { "레이드\\해골왕의방", new Size(45, 22) },
            // 용왕용마의침소: 게임 화면의 웅덩이 세 곳(107,30 · 123,24 · 42,35)이 그림 자리와 150×150에서 맞음 (2026-12-26)
            //   그림의 용소녀 이름표는 실제 용소녀(44,34) 자리가 아님 — 그걸로 잰 120×55는 틀렸음 (120 넘으면 점이 사라짐)
            { "레이드\\용왕용마의침소", new Size(150, 150) },
            // 난파선5: 무늬로는 75×60(8px)과 25×20(24px)이 거의 같은 점수라 75×60이 뽑힘. 다른 난파선 굴처럼 24px = 1칸 (좌표 20,11 캐릭 위치로 확인)
            { "난파선\\5굴", new Size(25, 20) },
            // 유적: 바닥 벽돌 한 장(약 12px)을 한 칸으로 잡아 2배 촘촘하게 뽑힘 (1굴 80×80 → 좌표 틀림, 사용자 확인).
            //   다른 유적 굴(2·3·6굴 등)은 약 24px = 1칸이라 같은 크기로 맞춤
            { "유적\\1굴", new Size(40, 40) },
            { "유적\\8굴", new Size(30, 30) },
            { "유적\\9굴", new Size(20, 40) },
            { "유적\\10굴", new Size(20, 20) },
        };
        public static string FixedPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "맵크기.txt");

        static Size FixedSize(string key)
        {
            string k = Path.Combine(Path.GetDirectoryName(key) ?? "", Path.GetFileNameWithoutExtension(key));
            try
            {
                if (File.Exists(FixedPath))
                    foreach (string line in File.ReadAllLines(FixedPath, System.Text.Encoding.UTF8))
                    {
                        string[] p = line.Split('=');
                        if (p.Length != 2 || !string.Equals(p[0].Trim(), k, StringComparison.OrdinalIgnoreCase)) continue;
                        string[] wh = p[1].Trim().ToLowerInvariant().Split('x', '×');
                        int w, h;
                        if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h) && w > 0 && h > 0) return new Size(w, h);
                    }
            }
            catch { }
            Size s;
            return fixedDefault.TryGetValue(k, out s) ? s : Size.Empty;
        }
        // ── 기억한 최대 좌표 (굴그림칸.txt: "흉노족\16굴.jpg|31|37") ──
        public static string SeenPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "굴그림칸.txt");
        static Dictionary<string, Point> seen;

        static string SeenKey(string path)
        {
            string root = StagePics.Root.TrimEnd('\\') + "\\";
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length)
                : WildMaps.Of(path) != null ? path : Path.GetFileName(path);   // 받아 온 지도는 굴그림의 같은 굴과 섞이지 않게
        }

        static Dictionary<string, Point> Seen()
        {
            if (seen != null) return seen;
            seen = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(SeenPath))
                    foreach (string line in File.ReadAllLines(SeenPath, System.Text.Encoding.UTF8))
                    {
                        string[] p = line.Split('|');
                        int x, y;
                        if (p.Length == 3 && int.TryParse(p[1], out x) && int.TryParse(p[2], out y)) seen[p[0]] = new Point(x, y);
                    }
            }
            catch { }
            return seen;
        }

        static void SaveSeen(string k, int x, int y)
        {
            if (k == null) return;
            Seen()[k] = new Point(x, y);
            try
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in seen) sb.AppendLine(kv.Key + "|" + kv.Value.X + "|" + kv.Value.Y);
                File.WriteAllText(SeenPath, sb.ToString(), new System.Text.UTF8Encoding(true));
            }
            catch { }
        }

        public static void ResetForTest() { cache.Clear(); seen = null; }

        // 크게 줄인 그림(북방: 폭 900px에 150칸)은 바닥 무늬가 흐려 점수가 낮음 → 기준을 낮게
        public static float MinScore = 0.0075f;
        public static System.Text.StringBuilder Debug;

        public static PicGrid Analyze(Bitmap pic)
        {
            var res = new PicGrid();
            int w = pic.Width, h = pic.Height;
            byte[] px; int stride;
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics gr = Graphics.FromImage(b)) gr.DrawImage(pic, 0, 0, w, h);
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                stride = bd.Stride; px = new byte[stride * h];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length);
                b.UnlockBits(bd);
            }
            // 1) 바탕색 = 네 모서리 중 가장 흔한 색 (근처 색 포함)
            int[][] corners = { Px(px, stride, 1, 1), Px(px, stride, w - 2, 1), Px(px, stride, 1, h - 2), Px(px, stride, w - 2, h - 2) };
            int[] bg = corners[0]; int bestCnt = -1;
            foreach (int[] c in corners)
            {
                int n = 0; foreach (int[] o in corners) if (Near(c, o)) n++;
                if (n > bestCnt) { bestCnt = n; bg = c; }
            }
            if (bestCnt < 2) return res;
            // 2) 바탕이 아닌 픽셀이 절반 넘는 줄·칸 = 맵
            var colOn = new int[w]; var rowOn = new int[h];
            var gray = new float[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * stride + x * 4;
                    gray[x, y] = (px[i] + px[i + 1] + px[i + 2]) / 3f;
                    if (Math.Abs(px[i + 2] - bg[0]) + Math.Abs(px[i + 1] - bg[1]) + Math.Abs(px[i] - bg[2]) > 30) { colOn[x]++; rowOn[y]++; }
                }
            int L = -1, R = -1, T = -1, B = -1;
            for (int x = 0; x < w; x++) if (colOn[x] > h / 2) { if (L < 0) L = x; R = x + 1; }
            for (int y = 0; y < h; y++) if (rowOn[y] > w / 2) { if (T < 0) T = y; B = y + 1; }
            if (L < 0 || T < 0 || R - L < 40 || B - T < 40) return res;
            Fit(res, gray, L, T, R, B);
            // 못 찾았으면: 맵이 화면보다 작은 굴(균열33 등)은 틀 안 양옆·위아래가 검정 → 가운데서 바깥으로 가다 거의 다 검은 줄에서 자르고 다시
            if (res.Cands.Count == 0)
            {
                int cx = (L + R) / 2, cy = (T + B) / 2, L2 = L, R2 = R, T2 = T, B2 = B;
                for (int x = cx; x > L; x--) if (DarkCol(gray, x, T, B)) { L2 = x + 1; break; }
                for (int x = cx; x < R; x++) if (DarkCol(gray, x, T, B)) { R2 = x; break; }
                for (int y = cy; y > T; y--) if (DarkRow(gray, y, L2, R2)) { T2 = y + 1; break; }
                for (int y = cy; y < B; y++) if (DarkRow(gray, y, L2, R2)) { B2 = y; break; }
                if ((L2 > L || R2 < R || T2 > T || B2 < B) && R2 - L2 >= 40 && B2 - T2 >= 40) Fit(res, gray, L2, T2, R2, B2);
            }
            if (Debug != null) foreach (Cand c in res.Cands) Debug.Append(" " + c.Nx + "x" + c.Ny + "=" + c.Score.ToString("0.000"));
            return res;
        }

        static void Fit(PicGrid res, float[,] gray, int L, int T, int R, int B)
        {
            res.Cands.Clear();
            res.Map = Rectangle.FromLTRB(L, T, R, B);
            int W = R - L, H = B - T;
            // 3) 가로·세로로 d 만큼 밀었을 때 평균 차이 (맵 안쪽만)
            int maxD = Math.Min(130, Math.Min(W, H) / 2);
            var dx = new double[maxD + 2]; var dy = new double[maxD + 2];
            for (int d = 1; d <= maxD + 1; d++)
            {
                double s = 0; long n = 0;
                for (int y = T + 2; y < B - 2; y += 3) for (int x = L + 2; x + d < R - 2; x++) { s += Math.Abs(gray[x, y] - gray[x + d, y]); n++; }
                dx[d] = n > 0 ? s / n : 0;
                s = 0; n = 0;
                for (int y = T + 2; y + d < B - 2; y++) for (int x = L + 2; x < R - 2; x += 3) { s += Math.Abs(gray[x, y] - gray[x, y + d]); n++; }
                dy[d] = n > 0 ? s / n : 0;
            }
            // 4) 가로 칸 수 N 후보마다: 세로도 정수 칸으로 떨어지고(정사각형 칸), 칸 크기의 1·2·3배에서 차이가 움푹 꺼질수록 좋음
            for (int nx = 5; nx <= W / 4; nx++) // 한 칸 4px까지 (북방39: 폭 900px에 190칸)
            {
                float tx = W / (float)nx;
                if (tx * 3 + 4 > maxD) continue;
                int ny = (int)Math.Round(H / tx);
                // 맵 크기는 대개 5의 배수(150×120, 100×100 …) → 그런 후보는 조금 더 너그럽게 받고 가산점
                bool round = nx % 5 == 0 && ny % 5 == 0;
                if (ny < 3 || Math.Abs(H / tx - ny) > (round ? 0.35f : 0.2f)) continue;
                float ty = H / (float)ny;
                float sc = 0;
                for (int k = 1; k <= 3; k++) sc += DipAt(dx, k * tx) + DipAt(dy, k * ty);
                sc /= 6;
                if (round) sc *= 1.3f;
                if (sc >= (round ? MinScore * 0.65f : MinScore)) res.Cands.Add(new Cand { Nx = nx, Ny = ny, Tx = tx, Ty = ty, Score = sc });
            }
            res.Cands.Sort(delegate(Cand a, Cand b) { return b.Score.CompareTo(a.Score); });
            // 바닥 무늬가 두 칸마다 되풀이되면 '두 칸 묶음'이 1등이 됨. 진짜 칸이 그 절반이면
            // 절반 간격 후보도 거의 같은 점수(0.75~0.9배)가 나오고, 아니면 1/3쯤으로 뚝 떨어짐 → 0.6배 넘으면 촘촘한 쪽
            for (int guard = 0; guard < 3 && res.Cands.Count > 0; guard++)
            {
                Cand top = res.Cands[0], fine = null;
                foreach (Cand c in res.Cands)
                    if (c.Nx == top.Nx * 2 && Math.Abs(c.Ny - top.Ny * 2) <= 1 && c.Score >= top.Score * 0.6f) { fine = c; break; }
                if (fine == null) break;
                res.Cands.Remove(fine); res.Cands.Insert(0, fine);
            }
        }

        static bool DarkCol(float[,] g, int x, int t, int b)
        {
            int n = 0; for (int y = t; y < b; y++) if (g[x, y] < 16) n++;
            return n > (b - t) * 0.9;
        }
        static bool DarkRow(float[,] g, int y, int l, int r)
        {
            int n = 0; for (int x = l; x < r; x++) if (g[x, y] < 16) n++;
            return n > (r - l) * 0.9;
        }

        // 간격 v 에서 차이가 양옆(±3)보다 얼마나 작은지 (비율)
        static float DipAt(double[] a, float v)
        {
            double c = Interp(a, v), side = (Interp(a, v - 3) + Interp(a, v + 3)) / 2;
            return side > 0 ? (float)Math.Max(0, (side - c) / side) : 0;
        }

        static double Interp(double[] a, float v)
        {
            int i = (int)Math.Floor(v); float f = v - i;
            if (i < 1) return a[1];
            if (i + 1 >= a.Length) return a[a.Length - 1];
            return a[i] * (1 - f) + a[i + 1] * f;
        }

        static int[] Px(byte[] px, int stride, int x, int y) { int i = y * stride + x * 4; return new[] { (int)px[i + 2], (int)px[i + 1], (int)px[i] }; }
        static bool Near(int[] a, int[] b) { return Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]) <= 30; }
    }

    // 출력창 옆에 붙는 굴 그림 창 (항상 클릭 통과, 캡처 제외는 출력창 설정을 따름)
    class StagePicForm : Form
    {
        public const int SideRight = 0, SideLeft = 1, SideBelow = 2;
        public static readonly int[] Sizes = { 160, 240, 340, 460 };
        public static readonly string[] SizeNames = { "작게", "보통", "크게", "아주 크게" };
        public static readonly int[] Alphas = { 100, 85, 70, 50 };
        public static readonly string[] SideNames = { "출력창 오른쪽", "출력창 왼쪽", "출력창 아래" };

        public int Side = SideRight, SizeIndex = 1, Alpha = 100;
        public Color BgColor = Color.FromArgb(12, 13, 20);
        public string Label;
        public string DebugSavePath;
        Bitmap pic;

        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;

        public StagePicForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = MainForm.AppTitle + " 굴 그림";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        bool captureVisible;
        public bool CaptureVisible
        {
            get { return captureVisible; }
            set { captureVisible = value; if (IsHandleCreated) ApplyCapture(); }
        }

        void ApplyCapture()
        {
            try { Native.SetWindowDisplayAffinity(Handle, captureVisible ? 0u : 0x11u); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyCapture();
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        public bool HasPic { get { return pic != null; } }

        public void SetPic(Bitmap b) { if (b != pic) Dot = null; pic = b; }

        // 내 위치 점 (그림 픽셀 좌표, 없으면 null) · 한 칸 크기(그림 픽셀)
        public PointF? Dot;
        public float DotTile;
        // 출입구 (맵 전체 그림일 때만). NextStage = 빌드의 다음 굴 (금색)
        public List<Portal> Exits; public Size ExitTiles; public int NextStage = -1;
        Rectangle lastAnchor;

        // 점만 바뀌었을 때 같은 자리에서 다시 그림
        public void Redraw() { if (pic != null && Visible) Place(lastAnchor); }

        // 그림 크기 (긴 쪽이 Sizes 기준, 작은 그림은 키우지 않음)
        Size PicSize()
        {
            int max = Theme.S(Sizes[Math.Max(0, Math.Min(Sizes.Length - 1, SizeIndex))]);
            float k = Math.Min(1f, max / (float)Math.Max(pic.Width, pic.Height));
            if (Math.Max(pic.Width, pic.Height) < max / 2) k = max / 2f / Math.Max(pic.Width, pic.Height); // 너무 작은 그림은 절반 크기까지는 키움
            return new Size(Math.Max(8, (int)(pic.Width * k)), Math.Max(8, (int)(pic.Height * k)));
        }

        // 출력창 위치 기준으로 자리 잡고 다시 그림
        public void Place(Rectangle anchor)
        {
            if (pic == null) return;
            lastAnchor = anchor;
            Size ps = PicSize();
            int pad = Theme.S(9), gap = Theme.S(4);
            int labelH = string.IsNullOrEmpty(Label) ? 0 : Theme.S(20);
            int w = ps.Width + pad * 2, h = ps.Height + pad * 2 + labelH;
            Point p;
            if (Side == SideLeft) p = new Point(anchor.Left - gap - w, anchor.Top);
            else if (Side == SideBelow) p = new Point(anchor.Left, anchor.Bottom + gap);
            else p = new Point(anchor.Right + gap, anchor.Top);
            Bounds = new Rectangle(p, new Size(w, h));
            Render(w, h, ps, pad, labelH);
        }

        void Render(int w, int h, Size ps, int pad, int labelH)
        {
            if (!IsHandleCreated) return;
            try
            {
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.Clear(Color.Transparent);
                        int a = (int)(Alpha * 2.55f);
                        if (labelH > 0)
                        {
                            var st = g.Save(); g.ScaleTransform(Theme.Scale, Theme.Scale);
                            using (var ff = new FontFamily(Theme.FontName)) Deco.Text(g, ff, Label, 8, 20, 13, Deco.Cream, 0);
                            g.Restore(st);
                        }
                        // 구리 액자 + 네 귀퉁이 마름모
                        int fw = Theme.S(4);
                        var frame = new RectangleF(pad - fw, pad - fw + labelH, ps.Width + fw * 2, ps.Height + fw * 2);
                        Deco.Frame(g, frame, a);
                        var dst = new Rectangle(pad, pad + labelH, ps.Width, ps.Height);
                        using (var ia = new ImageAttributes())
                        {
                            var cm = new ColorMatrix { Matrix33 = Alpha / 100f };
                            ia.SetColorMatrix(cm);
                            ia.SetWrapMode(WrapMode.TileFlipXY); // 가장자리 번짐 방지
                            g.DrawImage(pic, dst, 0, 0, pic.Width, pic.Height, GraphicsUnit.Pixel, ia);
                        }
                        if (Exits != null && Exits.Count > 0 && !ExitTiles.IsEmpty)
                            using (var ff = new FontFamily(Theme.FontName)) Portals.Draw(g, dst, ExitTiles, Exits, NextStage, ff);
                        if (Dot.HasValue)
                        {
                            // 빨간 점 + 흰 테두리 (그림이 흐려도 점은 또렷하게)
                            float k = ps.Width / (float)pic.Width;
                            float cx = dst.X + Dot.Value.X * k, cy = dst.Y + Dot.Value.Y * k;
                            float r = Math.Max(Theme.S(4), Math.Min(Theme.S(9), DotTile * k * 0.6f));
                            using (var ring = new SolidBrush(Color.FromArgb(110, 255, 60, 60)))
                                g.FillEllipse(ring, cx - r * 1.9f, cy - r * 1.9f, r * 3.8f, r * 3.8f);
                            using (var fb = new SolidBrush(Color.FromArgb(255, 235, 40, 40)))
                                g.FillEllipse(fb, cx - r, cy - r, r * 2, r * 2);
                            using (var pn = new Pen(Color.White, Math.Max(1.5f, r * 0.35f)))
                                g.DrawEllipse(pn, cx - r, cy - r, r * 2, r * 2);
                        }
                        foreach (float gx in new[] { frame.X + 1, frame.Right - 1 })
                            foreach (float gy in new[] { frame.Y + 1, frame.Bottom - 1 }) Deco.Gem(g, gx, gy, Theme.S(5), a);
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
            }
            catch { }
        }

        void Push(Bitmap bmp)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new Native.POINT { x = 0, y = 0 };
                var dst = new Native.POINT { x = Left, y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { Native.SelectObject(memDc, old); Native.DeleteObject(hBmp); }
                Native.DeleteDC(memDc);
            }
        }
    }
}
