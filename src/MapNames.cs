using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace BuildAlimi
{
    // ── 맵 이름 그림 대조 (OCR 안 씀) ──
    // 맵 이름에서 끝 숫자를 뺀 이름 부분(흉노족 / 제13폭염도제단 / 해골왕의방)을 한 덩어리 그림으로 떼어
    // 높이 16칸으로 맞춘 흰 정도 칸값으로 기억해 두고, 화면 이름과 겹쳐 봐서 어느 사냥터인지 알아냄.
    // 게임 글꼴은 늘 같아서 같은 이름이면 거의 똑같고, 다른 이름이면 폭·모양이 크게 다름.
    // 칸 위치·크기가 바뀌어도 이름 글자만 떼어 높이를 맞추므로 그대로 맞음.
    public class NameSig
    {
        public string Ground = "";
        public int W, H;
        public float[] V;
        public float Ink;   // 흰 정도 합
        public Rectangle Src; // 읽은 화면에서 이름 글자 자리 (저장 안 함)
        // 끝 모양: 이름 끝 글자만 (예: "유적" — 제1~제16, 폭염도·가릉도 유적 모두 같은 맵). 파일에선 사냥터 앞에 "끝:"
        public bool Suffix;

        public string Encode()
        {
            var sb = new StringBuilder();
            foreach (float f in V) sb.Append("0123456789abcdef"[Math.Max(0, Math.Min(15, (int)Math.Round(f * 15)))]);
            return (Suffix ? "끝:" : "") + Ground + "|" + W + "|" + H + "|" + sb;
        }

        public static NameSig Decode(string line)
        {
            try
            {
                string[] p = line.Split('|');
                if (p.Length != 4) return null;
                var s = new NameSig { Ground = p[0].Trim(), W = int.Parse(p[1]), H = int.Parse(p[2]) };
                if (s.Ground.StartsWith("끝:")) { s.Suffix = true; s.Ground = s.Ground.Substring(2).Trim(); }
                if (s.W < 2 || s.H < 2 || p[3].Length != s.W * s.H || s.Ground.Length == 0) return null;
                s.V = new float[s.W * s.H];
                for (int i = 0; i < s.V.Length; i++) { s.V[i] = Convert.ToInt32(p[3][i].ToString(), 16) / 15f; s.Ink += s.V[i]; }
                return s;
            }
            catch { return null; }
        }
    }

    public static class MapNames
    {
        public const int SH = 16;              // 이름 그림 높이 칸 수
        public const float SameMax = 0.35f;    // 이 값 이하면 같은 이름 (0 = 똑같음, 1 = 하나도 안 겹침). 시험: 같은 이름 ≤0.20(0.8·1.3배 화면 포함), 다른 이름 ≥0.61
        public const float AspectTol = 0.14f;  // 가로세로비가 이만큼 넘게 다르면 다른 이름
        public static int TailPct = 30;        // 끝 몇 %를 따로 비교할지

        // 끝 숫자를 뺀 이름 부분 그림. 이름을 못 찾으면 null
        public static NameSig Extract(Bitmap src)
        {
            if (src == null) return null;
            float[,] v;
            List<MapDigits.Glyph> gs = MapDigits.Glyphs(src, out v);
            if (gs.Count < 1) return null;
            float rowH = 0; foreach (MapDigits.Glyph g in gs) rowH = Math.Max(rowH, g.R.Height);
            if (rowH < 6) return null;
            // 글자 사이가 벌어진 곳에서 덩어리로 나눔 (칸에 같이 잡힌 다른 글씨·아이콘과 떼기)
            var runs = new List<int[]>();   // {시작, 끝}
            int rs = 0;
            for (int k = 1; k <= gs.Count; k++)
                if (k == gs.Count || gs[k].R.X - gs[k - 1].R.Right > rowH * 0.9f) { runs.Add(new[] { rs, k - 1 }); rs = k; }
            // 끝이 숫자인 덩어리(오른쪽부터) = 맵 이름+굴 번호. 없으면(레이드·마을) 칸 가운데에 가장 가까운 덩어리
            int[] pick = null;
            for (int k = runs.Count - 1; k >= 0 && pick == null; k--)
            {
                float d, mg;
                if (MapDigits.Classify(gs[runs[k][1]], out d, out mg) != '?') pick = runs[k];
            }
            if (pick == null)
            {
                float cx = v.GetLength(0) / 2f, bestD = float.MaxValue;
                foreach (int[] run in runs)
                {
                    float mx = (gs[run[0]].R.X + gs[run[1]].R.Right) / 2f;
                    if (Math.Abs(mx - cx) < bestD) { bestD = Math.Abs(mx - cx); pick = run; }
                }
            }
            if (pick == null) return null;
            // 끝 숫자·'-' 건너뛰기
            int start = pick[0], end = pick[1];
            while (end >= start)
            {
                float d, mg;
                if (MapDigits.Classify(gs[end], out d, out mg) == '?') break;
                end--;
            }
            if (end < start) return null;
            Rectangle r = gs[start].R;
            for (int k = start + 1; k <= end; k++) r = Rectangle.Union(r, gs[k].R);
            if (r.Width < rowH * 0.8f) return null;   // 한 글자도 안 되면 이름으로 안 봄
            NameSig sig = FromMask(v, r); sig.Src = r;
            return sig;
        }

        static NameSig FromMask(float[,] v, Rectangle r)
        {
            int W = Math.Max(4, Math.Min(240, (int)Math.Round(SH * r.Width / (float)r.Height)));
            var s = new NameSig { W = W, H = SH, V = new float[W * SH] };
            int vw = v.GetLength(0), vh = v.GetLength(1);
            float cw = r.Width / (float)W, ch = r.Height / (float)SH;
            for (int gy = 0; gy < SH; gy++)
                for (int gx = 0; gx < W; gx++)
                {
                    float ax = r.X + gx * cw, bx = ax + cw, ay = r.Y + gy * ch, by = ay + ch;
                    float on = 0, all = 0;
                    for (int y = (int)ay; y < by && y < vh; y++)
                    {
                        float wy = Math.Min(by, y + 1) - Math.Max(ay, y);
                        if (wy <= 0) continue;
                        for (int x = (int)ax; x < bx && x < vw; x++)
                        {
                            float wx = Math.Min(bx, x + 1) - Math.Max(ax, x);
                            if (wx <= 0) continue;
                            all += wx * wy; on += wx * wy * v[x, y];
                        }
                    }
                    float f = all > 0 ? on / all : 0f;
                    s.V[gy * W + gx] = f; s.Ink += f;
                }
            return s;
        }

        // 두 이름 그림 차이 0~1 (가로세로비가 많이 다르면 1)
        public static float Diff(NameSig a, NameSig b)
        {
            if (a == null || b == null) return 1f;
            if (a.Suffix) return SuffixDiff(a, b);
            if (b.Suffix) return SuffixDiff(b, a);
            float ra = a.W / (float)a.H, rb = b.W / (float)b.H;
            if (Math.Abs(ra - rb) / Math.Max(ra, rb) > AspectTol) return 1f;
            // b 를 a 칸에 맞춰 다시 뽑아 비교 (조금 어긋나도 되게 가로 ±1칸 밀어 본 것 중 가장 잘 맞는 값)
            // 끝 글자들도 따로 비교해 둘 중 큰 값: "제7폭염도유적" ↔ "제13폭염도제단" 처럼 앞은 같고 끝만 다른 이름이
            //   전체 평균으론 비슷하게(0.33) 나와 같은 사냥터로 봤음
            int tail = a.W - a.W * TailPct / 100;
            float best = 1f;
            for (int sh = -1; sh <= 1; sh++)
            {
                float diff = 0, ink = 0, tdiff = 0, tink = 0;
                for (int y = 0; y < a.H; y++)
                {
                    int by = Math.Min(b.H - 1, (int)((y + 0.5f) * b.H / a.H));
                    for (int x = 0; x < a.W; x++)
                    {
                        int bx = (int)((x + 0.5f) * b.W / a.W) + sh;
                        float fb = bx >= 0 && bx < b.W ? b.V[by * b.W + bx] : 0f;
                        float fa = a.V[y * a.W + x];
                        float d = Math.Abs(fa - fb);
                        diff += d; ink += fa + fb;
                        if (x >= tail) { tdiff += d; tink += fa + fb; }
                    }
                }
                if (ink > 0)
                {
                    float s = diff / ink;
                    if (tink > 0) s = Math.Max(s, tdiff / tink);
                    best = Math.Min(best, s);
                }
            }
            return best;
        }

        // 끝 모양 t 와 이름 b 의 오른쪽 끝을 그대로(늘리지 않고) 겹쳐 봄. 높이를 16칸으로 맞춰 둬서 글자 폭도 같음
        //   앞부분(제7·제10, 폭염도·가릉도)이 달라 이름 폭이 바뀌어도 끝 글자만 맞으면 같은 사냥터
        static float SuffixDiff(NameSig t, NameSig b)
        {
            if (b.H != t.H || b.W < t.W + 4) return 1f;   // 끝 글자 앞에 뭔가 더 있어야 함
            float best = 1f;
            for (int sh = -2; sh <= 2; sh++)
            {
                int ox = b.W - t.W + sh;   // b 에서 t 가 시작하는 칸
                float diff = 0, ink = 0;
                // 글자마다 따로도 비교해 가장 안 맞는 글자 값을 씀: "배선실" ↔ "화산굴" 처럼 한 글자는 다른데
                //   전체 평균으론 비슷하게(0.30) 나오는 이름을 막음 (한글 한 글자 ≈ 17칸)
                int n = Math.Max(1, (int)Math.Round(t.W / 17f));
                var cd = new float[n]; var ci = new float[n];
                for (int y = 0; y < t.H; y++)
                    for (int x = 0; x < t.W; x++)
                    {
                        int bx = ox + x;
                        float fb = bx >= 0 && bx < b.W ? b.V[y * b.W + bx] : 0f;
                        float fa = t.V[y * t.W + x];
                        float d = Math.Abs(fa - fb);
                        diff += d; ink += fa + fb;
                        int k = x * n / t.W;
                        cd[k] += d; ci[k] += fa + fb;
                    }
                if (ink <= 0) continue;
                float s = diff / ink;
                for (int k = 0; k < n; k++) if (ci[k] > 0) s = Math.Max(s, cd[k] / ci[k]);
                best = Math.Min(best, s);
            }
            return best;
        }

        // ── 기억한 이름 그림 (기본 + exe 옆 맵이름모양.txt) ──
        static readonly object lk = new object();
        static List<NameSig> known;
        public static string FilePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "맵이름모양.txt"); } }

        static void Ensure()
        {
            if (known != null) return;
            known = new List<NameSig>();
            foreach (string l in MapNameDefaults.Rows) { NameSig s = NameSig.Decode(l); if (s != null) known.Add(s); }
            try
            {
                if (File.Exists(FilePath))
                    foreach (string l in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        if (l.StartsWith("#")) continue;
                        NameSig s = NameSig.Decode(l); if (s != null && !WronglyLearned(s)) known.Add(s);
                    }
            }
            catch { }
        }

        // 균열은 이름이 "차원의균열" 하나뿐: 기본 그림과 다르면 잘못 배운 것이라 버림
        //   (균열 빌드를 켠 채 고양이굴1~3을 지나가 "고양이굴"을 균열로 배워, 진짜 균열을 다른 맵으로 버렸음)
        static bool WronglyLearned(NameSig s)
        {
            if (s.Ground != "균열") return false;
            foreach (string l in MapNameDefaults.Rows) { NameSig k = NameSig.Decode(l); if (k != null && k.Ground == s.Ground && Diff(k, s) <= SameMax) return false; }
            return true;
        }

        // 테스트용: 파일에서 다시 읽기
        public static void ReloadForTest() { lock (lk) { known = null; Ensure(); } }

        // 테스트용: 기억 지우고 기본만 (또는 아무것도 없이)
        public static void ResetForTest(bool withDefaults)
        {
            lock (lk) { known = new List<NameSig>(); if (withDefaults) foreach (string l in MapNameDefaults.Rows) { NameSig s = NameSig.Decode(l); if (s != null) known.Add(s); } }
        }
        public static bool NoSave;

        public static bool HasAny(string ground)
        {
            lock (lk) { Ensure(); foreach (NameSig s in known) if (s.Ground == ground) return true; return false; }
        }

        // 이 사냥터 이름 그림과 같은지 (기억한 게 없으면 null = 모름)
        public static bool? IsGround(string ground, NameSig sig)
        {
            if (sig == null) return null;
            lock (lk)
            {
                Ensure();
                bool any = false;
                foreach (NameSig s in known)
                {
                    if (s.Ground != ground) continue;
                    any = true;
                    if (Diff(s, sig) <= SameMax) return true;
                }
                foreach (NameSig s in extra) if (s.Ground == ground && Diff(s, sig) <= SameMax) return true;
                return any ? (bool?)false : null;
            }
        }

        // 이름 맵(레이드)이 글자 수로는 맞을 때, 글자 모양도 그 이름인지. 모양을 모르는 이름이면 true (글자 수만으로)
        //   글자 수만 보면 용노인의방(5)·소호의방(4)이 해골왕의방(5)으로 잡혔음
        //   나머지 두 곳도 같은 점 글꼴로 이름을 그려 비교 (레이드 빌드로 주막연실언니네(7)에 가면 용왕용마의침소(7)로 잡혔음)
        public static bool NamedFits(string name, NameSig sig)
        {
            if (sig == null) return true;
            if (name == "해골왕의방") return IsGround("레이드", sig) != false;
            if (name != "용왕용마의침소" && name != "천상계제이계11") return true;   // 사용자가 적은 이름은 줄여 적었을 수 있어 글자 수만
            List<NameSig> l = Drawn(name);
            if (l.Count == 0) return true;
            foreach (NameSig s in l) if (Diff(s, sig) <= SameMax) return true;
            return false;
        }

        // ── 화면 크기별 이름 모양 (같은 점 글꼴로 그려서 만듦, 파일에 저장 안 함) ──
        //   기본 모양은 2560 화면에서 뽑아서, 글자가 작거나 반 점 어긋난 화면에서는 차이가 0.35~0.41 로 기준을 살짝 넘겼음 (2026-12-29)
        //   기본·배운 모양으로 못 알아봤을 때만 씀. 끝 글자만 보는 사냥터(유적·화산굴·갯바위)와 제단만 있으면 됨
        static List<NameSig> extra = new List<NameSig>();
        public static void Warm()   // 뒤에서 한 번 (0.5초쯤)
        {
            var l = new List<NameSig>();
            try
            {
                using (Bitmap b = FontDigits.Zoom(PixelName.Draw("해골왕의방", 220, 17, 6, 2), 2.45, 0.25, 0.75, 220))
                    if (IsGround("레이드", Extract(b)) != true) return;   // 글꼴이 없는 PC
                string[][] names = { new[] { "제단", "제4폭염도제단", "5" }, new[] { "유적", "폭염도유적", "2" }, new[] { "화산굴", "폭염도화산굴", "3" }, new[] { "갯바위", "가릉도갯바위", "3" } };
                foreach (string[] n in names)
                {
                    bool[,] d = PixelName.Draw(n[1] + "3", 220, 17, 6, 2);
                    foreach (double k in new[] { 1.6, 1.7, 1.81, 1.94, 2.15, 2.45 })
                        for (int o = 0; o < 8; o++)
                            using (Bitmap b = FontDigits.Zoom(d, k, o % 4 * 0.25, (o * 3 % 8 / 2) * 0.25, 120))
                            {
                                NameSig s = Extract(b);
                                if (s != null) s = Tail(s, int.Parse(n[2]) / (n[1][1] == (char)52 ? 6.5f : n[1].Length));   // 숫자는 반 글자
                                if (s == null) continue;
                                s.Ground = n[0]; bool same = false;
                                foreach (NameSig e in l) if (e.Ground == s.Ground && e.W == s.W && Near(e, s)) { same = true; break; }
                                if (!same) l.Add(s);
                            }
                }
            }
            catch { }
            lock (lk) extra = l;
        }

        static bool Near(NameSig a, NameSig b)
        {
            float d = 0; for (int i = 0; i < a.V.Length; i++) d += Math.Abs(a.V[i] - b.V[i]);
            return d <= 0.12f * (a.Ink + b.Ink);
        }

        // 이름 끝 글자만 (part = 전체 중 비율). 글자 사이 빈 칸에서 자름. 빈 칸이 없으면 null
        static NameSig Tail(NameSig q, float part)
        {
            int at = (int)Math.Round(q.W * (1 - part)), cut = -1; float least = 1f;
            for (int x = Math.Max(0, at - 3); x <= Math.Min(q.W - 2, at + 3); x++)
            {
                float ink = 0; for (int y = 0; y < q.H; y++) ink += q.V[y * q.W + x];
                if (ink < least) { least = ink; cut = x; }
            }
            if (cut < 0) return null;
            int w = q.W - cut - 1;
            var s = new NameSig { Suffix = true, W = w, H = q.H, V = new float[w * q.H] };
            for (int y = 0; y < q.H; y++) for (int x = 0; x < w; x++) { float f = q.V[y * q.W + cut + 1 + x]; s.V[y * w + x] = f; s.Ink += f; }
            return s;
        }

        static readonly Dictionary<string, List<NameSig>> drawn = new Dictionary<string, List<NameSig>>();
        static List<NameSig> Drawn(string name)
        {
            lock (lk)
            {
                List<NameSig> l;
                if (drawn.TryGetValue(name, out l)) return l;
                drawn[name] = l = new List<NameSig>();
                try
                {
                    // 글꼴이 없는 PC면 기본 그림(해골왕의방)과도 안 맞음 → 비교 안 함
                    foreach (string n in new[] { "해골왕의방", name })
                        foreach (double k in new[] { 1.81, 2.45 })
                            using (Bitmap b = FontDigits.Zoom(PixelName.Draw(n, 220, 17, 6, 2), k, 0.25, 0.75, 220))
                            {
                                NameSig s = Extract(b);
                                if (n != name) { if (IsGround("레이드", s) != true) return l; }
                                else if (s != null) l.Add(s);
                            }
                }
                catch { l.Clear(); }
                return l;
            }
        }
        // 기억한 이름 중 가장 닮은 사냥터 (없으면 null)
        public static string Identify(NameSig sig, out float diff)
        {
            diff = 1f;
            if (sig == null) return null;
            string best = null;
            lock (lk)
            {
                Ensure();
                foreach (NameSig s in known)
                {
                    float d = Diff(s, sig);
                    if (d < diff) { diff = d; best = s.Ground; }
                }
                if (diff > SameMax)
                    foreach (NameSig s in extra)
                    {
                        float d = Diff(s, sig);
                        if (d < diff) { diff = d; best = s.Ground; }
                    }
            }
            return diff <= SameMax ? best : null;
        }

        // 새 이름 그림 기억 (사냥터마다 최대 6개 — 화면 배율이 달라 모양이 조금 다른 경우)
        public static void Add(string ground, NameSig sig)
        {
            if (sig == null || string.IsNullOrEmpty(ground)) return;
            var copy = new NameSig { Ground = ground, W = sig.W, H = sig.H, V = sig.V, Ink = sig.Ink };
            lock (lk)
            {
                Ensure();
                int n = 0; NameSig oldest = null;
                foreach (NameSig s in known) if (s.Ground == ground) { n++; if (oldest == null) oldest = s; }
                if (n >= 6 && oldest != null) known.Remove(oldest);
                known.Add(copy);
                if (NoSave) return;
                try
                {
                    var lines = new List<string> { "# 맵 이름 그림 (알리미가 스스로 배움). 지우면 다시 배워요. 사냥터|가로|세로|칸값" };
                    var defaults = new HashSet<string>(MapNameDefaults.Rows);
                    foreach (NameSig s in known) { string e = s.Encode(); if (!defaults.Contains(e)) lines.Add(e); }
                    File.WriteAllLines(FilePath, lines.ToArray(), new UTF8Encoding(true));
                }
                catch { }
            }
        }
    }
}
