using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace BuildAlimi
{
    // OCR 한 번 읽은 결과
    public class OcrCandidate
    {
        public string Variant = "";  // 어떤 전처리로 읽었는지
        public string Text = "";     // OCR이 읽은 글자 그대로
        public int Stage = -1;       // 굴 번호 (-1 = 숫자 없음)
        public string Digits = "";   // 굴 번호 자리의 숫자 (바꿔치기 후)
        public bool Weak;            // 굴 번호 자리에 진짜 숫자가 하나도 없고 l·I·| 같은 글자로만 만들어진 값
    }

    // 최종 판정 결과
    public class OcrResultInfo
    {
        public string Text = "";
        public int Stage = -1;
        public string Digits = "";
        public bool Weak;
        public string Method = "OCR";   // 모양 / OCR
        public List<OcrCandidate> Candidates = new List<OcrCandidate>();
    }

    public static class MapOcr
    {
        static OcrEngine engine;
        static readonly object lockObj = new object();

        public static bool Init(out string error)
        {
            error = null;
            try
            {
                engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("ko"));
                if (engine == null) engine = OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null) { error = "Windows OCR 엔진을 만들 수 없습니다 (한국어 OCR 언어팩 필요)."; return false; }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        // ── 전처리 방식들 ──
        // 같은 이미지라도 확대 배율·부드럽게 처리 여부에 따라 OCR 결과가 크게 달라져서
        // 여러 방식으로 읽고 투표로 정함
        class Variant
        {
            public string Name; public bool WhiteOnly; public int Scale; public bool Smooth; public int Thr = 150;
            public Variant(string n, bool w, int s, bool sm) { Name = n; WhiteOnly = w; Scale = s; Smooth = sm; }
            public Variant(string n, int thr, int s, bool sm) : this(n, true, s, sm) { Thr = thr; }
        }
        static readonly Variant[] Variants = {
            // 전체창모드로 화면이 늘어나면 글자가 번져서 "0"·"9" 모서리가 흐린 픽셀로만 이어짐
            // → 흐린 픽셀까지 글씨로 보면 "0"이 "|〕" 두 조각으로 안 갈라짐 (흉노족20 → "21〕" 오인식)
            new Variant("흰글씨(흐린 픽셀 포함)·자동배율·부드럽게", 115, 0, true),
            new Variant("흰글씨·자동배율·계단", true, 0, false),   // 기존 1차
            new Variant("흰글씨·자동배율·부드럽게", true, 0, true),
            new Variant("흰글씨·2배·부드럽게", true, 2, true),
            new Variant("원본·자동배율·부드럽게", false, 0, true), // 기존 2차
            new Variant("원본·2배·부드럽게", false, 2, true),
            new Variant("원본·확대없음", false, 1, false),
        };

        // 모든 방식으로 읽은 후보 목록 (같은 숫자를 2개 방식이 진짜 숫자로 읽으면 일찍 멈춤)
        public static List<OcrCandidate> ReadAll(Bitmap src)
        {
            var list = new List<OcrCandidate>();
            if (engine == null || src == null) return list;
            lock (lockObj)
            {
                foreach (Variant v in Variants)
                {
                    using (Bitmap b = Preprocess(src, v.WhiteOnly, v.Scale, v.Smooth, v.Thr))
                    {
                        OcrCandidate c = MakeCandidate(Run(b));
                        c.Variant = v.Name;
                        list.Add(c);
                    }
                    if (CanStopEarly(list)) break;
                }
            }
            return list;
        }

        // 화면 캡처 → 최종 판정 (cur = 지금 굴, next = 다음 굴, isValid = 빌드에 있는 굴인지)
        // 1) 전에 배운 글자 모양으로 읽음 (빠르고 1/7, 8/B 헷갈림 없음)
        // 2) 모르는 맵·숫자면 Windows OCR. OCR이 확실하게 읽으면 그 모양을 배움
        // 3) 모양으로 읽을 때도 가끔(VerifyEvery번에 한 번) OCR로 확인해서, 확실히 다르면 그 숫자 모양을 잊음
        public static bool UseShape = true;
        public const int VerifyEvery = 10;
        static int shapeHits;

        public static OcrResultInfo Recognize(Bitmap src, int cur, int next, Func<int, bool> isValid)
        {
            MapShapeResult sh = null;
            if (UseShape)
            {
                try { sh = MapShape.Read(src); } catch { sh = null; }
                if (sh != null && isValid != null && !isValid(sh.Stage)) sh = null;
                if (sh != null && (++shapeHits % VerifyEvery) != 0) return FromShape(sh, null);
            }
            OcrResultInfo info = Decide(ReadAll(src), cur, next, isValid);
            // 배운 이름 뒤의 숫자 칸 수와 OCR 숫자 자리 수가 다르면 (예: 20인데 "2") 자리 수가 맞는 후보로 바꾸거나 버림
            if (UseShape && info.Stage >= 0)
            {
                int dc = -1;
                try { dc = MapShape.DigitCount(src); } catch { }
                if (dc > 0 && info.Digits.Length != dc) FixDigitCount(info, dc, isValid);
            }
            bool solid = IsSolid(info) && (isValid == null || isValid(info.Stage));
            if (sh != null)
            {
                // 확인용 OCR 결과
                if (solid && info.Stage != sh.Stage) { MapShape.Forget(sh.Digits); info.Method = "OCR (모양 다시 배움)"; return info; }
                // 굴 번호는 같은데 앞번호가 다르면 (5-2 ↔ 6-2) OCR 결과를 씀
                if (solid && FloorOf(info.Text) != FloorOf(sh.Prefix + sh.Digits)) { info.Method = "OCR (앞번호 다름)"; return info; }
                return FromShape(sh, info.Candidates);
            }
            // 배우기: 모든 방식이 같은 값(확실)이거나, 진짜 숫자 표가 가장 많고 빌드 순서(지금/다음 굴)와도 맞을 때
            bool agreed = !solid && info.Stage >= 0 && (isValid == null || isValid(info.Stage)) && (info.Stage == cur || info.Stage == next) && StrongLead(info);
            if ((solid || agreed) && UseShape) { try { MapShape.Learn(src, info.Digits, PrefixOf(info.Text)); } catch { } }
            return info;
        }

        public static void FixDigitCount(OcrResultInfo info, int dc, Func<int, bool> isValid)
        {
            OcrCandidate alt = null; int altScore = 0;
            foreach (OcrCandidate c in info.Candidates)
            {
                if (c.Stage < 0 || c.Weak || c.Digits.Length != dc) continue;
                if (isValid != null && !isValid(c.Stage)) continue;
                int sc = Score(info.Candidates, c.Stage);
                if (sc > altScore) { alt = c; altScore = sc; }
            }
            if (alt != null)
            {
                info.Stage = alt.Stage; info.Digits = alt.Digits; info.Text = alt.Text; info.Weak = false;
                info.Method = "OCR (자리 수 보정)";
            }
            else
            {
                info.Stage = -1; info.Digits = "";
                info.Method = "OCR (자리 수 안 맞음)";
            }
        }

        static OcrResultInfo FromShape(MapShapeResult sh, List<OcrCandidate> ocr)
        {
            var info = new OcrResultInfo { Text = sh.Prefix + sh.Digits, Stage = sh.Stage, Digits = sh.Digits, Method = "모양" };
            info.Candidates.Add(new OcrCandidate { Variant = "모양 비교 (차이 " + sh.Score.ToString("0.0") + ")", Text = info.Text, Stage = sh.Stage, Digits = sh.Digits });
            if (ocr != null) info.Candidates.AddRange(ocr);
            return info;
        }

        // 확실한 OCR 결과: 진짜 숫자로 2번 이상 같은 굴, 다른 굴 숫자 후보 없음
        public static bool IsSolid(OcrResultInfo info)
        {
            if (info.Stage < 0 || info.Weak) return false;
            int strong = 0;
            foreach (OcrCandidate c in info.Candidates)
            {
                if (c.Stage < 0) continue;
                if (c.Stage != info.Stage) return false;
                if (!c.Weak) strong++;
            }
            return strong >= 2;
        }

        // 진짜 숫자 표가 2개 이상이고 다른 어떤 굴보다 많음
        static bool StrongLead(OcrResultInfo info)
        {
            var votes = new Dictionary<int, int>();
            foreach (OcrCandidate c in info.Candidates)
                if (c.Stage >= 0 && !c.Weak) { int v; votes.TryGetValue(c.Stage, out v); votes[c.Stage] = v + 1; }
            int mine; votes.TryGetValue(info.Stage, out mine);
            if (mine < 2) return false;
            foreach (var kv in votes) if (kv.Key != info.Stage && kv.Value >= mine) return false;
            return true;
        }

        // 굴 번호 앞부분 (표시·학습용 이름). 예: "흉노족5-2" → "흉노족5-",  "흉노족10" → "흉노족"
        public static string PrefixOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = Regex.Replace(text, @"\s+", "");
            Match m = rx.Match(s);
            if (m.Success && HasRealDigit(m.Value)) return s.Substring(0, m.Groups[2].Index);
            m = rxTail.Match(s);
            if (m.Success) return s.Substring(0, m.Groups[1].Index);
            return s;
        }

        public static OcrCandidate MakeCandidate(string text)
        {
            var c = new OcrCandidate { Text = text ?? "" };
            c.Stage = Parse(c.Text, out c.Digits, out c.Weak);
            return c;
        }

        // 일찍 멈춰도 되는지: 한 숫자가 진짜 숫자로 2번 이상 나오고, 다른 숫자 후보가 하나도 없을 때만
        static bool CanStopEarly(List<OcrCandidate> list)
        {
            int top = -1;
            foreach (OcrCandidate c in list)
            {
                if (c.Stage < 0) continue;
                if (top < 0) top = c.Stage;
                else if (c.Stage != top) return false; // 다른 숫자가 나왔으면 끝까지 다 읽어봄
            }
            return top >= 0 && Score(list, top) >= 4;
        }

        // 진짜 숫자로 읽은 표는 2점, l·I·| 로만 만들어진 표는 1점
        static int Score(List<OcrCandidate> list, int stage)
        {
            int s = 0;
            foreach (OcrCandidate c in list) if (c.Stage == stage && stage >= 0) s += c.Weak ? 1 : 2;
            return s;
        }

        // ── 투표 ──
        public static OcrResultInfo Decide(List<OcrCandidate> cands, int cur, int next, Func<int, bool> isValid)
        {
            var info = new OcrResultInfo { Candidates = cands };
            OcrCandidate best = null;
            int bestScore = 0, bestRank = -1;
            foreach (OcrCandidate c in cands)
            {
                if (c.Stage < 0) continue;
                // 굴은 순서대로 바뀌므로 다음 굴과 같은 값에는 1점 더, 빌드에 있는 굴이면 1점 더
                int sc = Score(cands, c.Stage) + (c.Stage == next ? 1 : 0) + (isValid != null && isValid(c.Stage) ? 1 : 0);
                // 동점일 때: 다음 굴 > 지금 굴 > 빌드에 있는 굴 > 진짜 숫자
                int rank = (c.Stage == next ? 8 : 0) + (c.Stage == cur ? 4 : 0) + (isValid != null && isValid(c.Stage) ? 2 : 0) + (c.Weak ? 0 : 1);
                if (sc > bestScore || (sc == bestScore && rank > bestRank)) { best = c; bestScore = sc; bestRank = rank; }
            }
            if (best == null)
            {
                // 숫자를 하나도 못 읽음 → 글자가 있는 첫 결과를 보여줌
                foreach (OcrCandidate c in cands) if (c.Text.Trim().Length > 0) { info.Text = c.Text; break; }
                return info;
            }
            // 이 굴 번호를 진짜 숫자로 읽은 방식이 하나라도 있는지
            bool anyStrong = false;
            foreach (OcrCandidate c in cands) if (c.Stage == best.Stage && !c.Weak) { anyStrong = true; best = c; break; }
            info.Text = best.Text;
            info.Digits = best.Digits;
            info.Weak = !anyStrong;
            // l·I·| 로만 만들어진 숫자는 지금 굴이나 다음 굴과 맞을 때만 인정 (연실네 같은 맵 오인식 방지)
            if (info.Weak && best.Stage != cur && best.Stage != next) { info.Stage = -1; info.Digits = ""; return info; }
            info.Stage = best.Stage;
            return info;
        }

        // ── 굴 번호 읽기 ──
        // 숫자로 오인식되는 글자 (굴 번호 자리에서만 숫자로 봄)
        const string Look1 = "lI|";
        const string Look0 = "OoㅇDQ";  // 흉노족5-20 → "흉노족5-2ㅇ"/"5-2D" (0을 빼먹고 2굴로 읽던 문제)
        const string Look8 = "B";   // 흉노족18 → "흉노족IB"
        const string D = @"[0-9lI|OoㅇDQB]";
        // n-x 형식: 숫자 - 숫자  (예: 흉노족5-2)
        static readonly Regex rx = new Regex(@"(?<![0-9lI|OoㅇDQB])(" + D + @"{1,2})[-–—~ㅡ一_=.·,](" + D + @"{1,3})(?![0-9lI|OoㅇDQB])");
        // 끝 숫자 형식: 완성된 한글 글자 바로 뒤의 숫자로 끝남 (예: 동부여비밀세작의집2)
        //   "연실ㄴ-11" 처럼 앞이 자모(ㄴ)나 기호(-)면 인정하지 않음
        static readonly Regex rxTail = new Regex(@"[가-힣](" + D + @"{1,3})[^0-9가-힣ㄱ-ㅎㅏ-ㅣA-Za-z|]*$");

        static string ToDigits(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s) sb.Append(Look1.IndexOf(ch) >= 0 ? '1' : Look0.IndexOf(ch) >= 0 ? '0' : Look8.IndexOf(ch) >= 0 ? '8' : ch);
            return sb.ToString();
        }

        static bool HasRealDigit(string s)
        {
            foreach (char ch in s) if (ch >= '0' && ch <= '9') return true;
            return false;
        }

        // 앞번호 (층): "흉노족5-2" → 5,  "흉노족2" → 0 (Parse가 n-x 형식으로 읽을 때만)
        public static int FloorOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            string s = Regex.Replace(text, @"\s+", "");
            Match m = rx.Match(s);
            int f, x;
            if (m.Success && HasRealDigit(m.Value) && int.TryParse(ToDigits(m.Groups[2].Value), out x) && int.TryParse(ToDigits(m.Groups[1].Value), out f)) return f;
            return 0;
        }

        // 배운 이름 끝의 앞번호 숫자: "흉노족5-" → "5",  "흉노족" → ""
        static readonly Regex rxFloorEnd = new Regex("(" + D + @"{1,2})[-–—~ㅡ一_=.·,]$");
        public static string FloorDigits(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return "";
            Match m = rxFloorEnd.Match(Regex.Replace(prefix, @"\s+", ""));
            if (!m.Success) return "";
            string d = ToDigits(m.Groups[1].Value);
            foreach (char ch in d) if (ch < '0' || ch > '9') return "";
            return d;
        }

        public static int Parse(string text)
        {
            string d; bool w;
            return Parse(text, out d, out w);
        }

        public static int Parse(string text, out string digits)
        {
            bool w;
            return Parse(text, out digits, out w);
        }

        // 맵 이름 자체는 바꾸지 않고, 굴 번호 자리의 l·I·|·O·o·B 만 숫자로 봄
        public static int Parse(string text, out string digits, out bool weak)
        {
            digits = ""; weak = false;
            if (string.IsNullOrEmpty(text)) return -1;
            string s = Regex.Replace(text, @"\s+", "");
            int x;
            // 1순위: "흉노족5-2" 처럼 n-x 형식 → x  (n이나 x에 진짜 숫자가 하나는 있어야 함)
            Match m = rx.Match(s);
            if (m.Success && HasRealDigit(m.Value))
            {
                string d = ToDigits(m.Groups[2].Value);
                // 숫자 바로 뒤에 글자가 붙어 있으면 뒷자리를 못 읽었을 수 있음 (예: "5-2" + 알 수 없는 글자) → 약한 표
                int after = m.Index + m.Length;
                bool tail = after < s.Length && char.IsLetterOrDigit(s[after]);
                if (int.TryParse(d, out x)) { digits = d; weak = !HasRealDigit(m.Groups[2].Value) || tail; return x; }
            }
            // 2순위: "동부여비밀세작의집2" 처럼 한글 바로 뒤 끝 숫자 → 그 숫자
            m = rxTail.Match(s);
            if (m.Success)
            {
                string d = ToDigits(m.Groups[1].Value);
                if (int.TryParse(d, out x)) { digits = d; weak = !HasRealDigit(m.Groups[1].Value); return x; }
            }
            return -1;
        }

        // ── 다음 굴 보정 ──
        // cur = 지금 표시 중인(제대로 읽었던) 굴, next = 그 다음 굴, readValid = 읽은 값이 빌드에 있는 굴인지
        // 1) 읽은 숫자가 next와 한 글자 차이이고 cur와는 두 글자 이상 다르면 → next
        //    (예: 10 → 11 인데 "121"로 읽음 → 11)
        // 2) 읽은 값이 빌드에 없는 굴인데 cur와 한 글자 차이면 → cur 유지 (잠깐 "대기중"으로 깜빡이지 않게)
        public static int CorrectToNext(int read, string digits, int cur, int next, bool readValid)
        {
            if (cur < 0 || string.IsNullOrEmpty(digits)) return read;
            if (read == next || read == cur) return read;
            int dCur = Distance(digits, cur.ToString());
            if (next >= 0)
            {
                int dNext = Distance(digits, next.ToString());
                if (dNext <= 1 && dCur >= 2) return next;
            }
            if (!readValid && dCur <= 1) return cur;
            return read;
        }

        // read가 cur의 앞자리만 읽은 값인지 (예: cur 20, read 2 / cur 12, read 1)
        public static bool IsTruncated(int read, int cur)
        {
            if (read < 0 || cur < 0 || read == cur) return false;
            string a = read.ToString(), b = cur.ToString();
            return b.Length > a.Length && b.StartsWith(a);
        }

        // 편집 거리 (글자 추가/삭제/변경 횟수)
        public static int Distance(string a, string b)
        {
            int[,] d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        // scale 0 = 높이에 따라 자동 (40 미만 4배, 80 미만 3배, 그 외 2배)
        static Bitmap Preprocess(Bitmap src, bool whiteOnly, int scale, bool smooth, int thr)
        {
            if (scale <= 0) scale = src.Height < 40 ? 4 : (src.Height < 80 ? 3 : 2);
            int pad = 10;
            int w = src.Width * scale + pad * 2, h = src.Height * scale + pad * 2;
            Bitmap work = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(work)) g.DrawImage(src, 0, 0, src.Width, src.Height);

            if (whiteOnly)
            {
                BitmapData bd = work.LockBits(new Rectangle(0, 0, work.Width, work.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int len = bd.Stride * bd.Height;
                byte[] px = new byte[len];
                Marshal.Copy(bd.Scan0, px, 0, len);
                for (int i = 0; i < len; i += 4)
                {
                    int b = px[i], gg = px[i + 1], r = px[i + 2];
                    int mn = Math.Min(r, Math.Min(gg, b));
                    int mx = Math.Max(r, Math.Max(gg, b));
                    bool text = mn > thr && (mx - mn) < 70; // 밝고 무채색 = 흰 글씨
                    byte v = text ? (byte)0 : (byte)255;
                    px[i] = v; px[i + 1] = v; px[i + 2] = v; px[i + 3] = 255;
                }
                Marshal.Copy(px, 0, bd.Scan0, len);
                work.UnlockBits(bd);
            }

            Bitmap outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.Clear(whiteOnly ? Color.White : Color.Black);
                g.InterpolationMode = smooth ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(work, pad, pad, src.Width * scale, src.Height * scale);
            }
            work.Dispose();
            return outBmp;
        }

        // 다른 인식기(경험치)에서 같은 엔진을 쓸 때 (동시 실행 막음)
        public static string RunShared(Bitmap bmp)
        {
            if (engine == null) return "";
            lock (lockObj) return Run(bmp);
        }

        static string Run(Bitmap bmp)
        {
            try
            {
                SoftwareBitmap sb = ToSoftwareBitmap(bmp);
                OcrResult res = Wait(engine.RecognizeAsync(sb));
                var parts = new List<string>();
                foreach (var line in res.Lines) parts.Add(line.Text);
                sb.Dispose();
                return string.Join(" / ", parts.ToArray());
            }
            catch (Exception ex) { return "(오류: " + ex.Message + ")"; }
        }

        public static SoftwareBitmap ToSoftwareBitmap(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            byte[] px = new byte[w * h * 4];
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), px, y * w * 4, w * 4);
            bmp.UnlockBits(bd);
            var writer = new Windows.Storage.Streams.DataWriter();
            writer.WriteBytes(px);
            var buffer = writer.DetachBuffer();
            return SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
        }

        public static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var info = (Windows.Foundation.IAsyncInfo)op;
            int waited = 0;
            while (info.Status == Windows.Foundation.AsyncStatus.Started)
            {
                System.Threading.Thread.Sleep(5);
                waited += 5;
                if (waited > 10000) { info.Cancel(); throw new TimeoutException("OCR 시간 초과"); }
            }
            if (info.Status == Windows.Foundation.AsyncStatus.Error) throw new Exception("OCR 오류: " + info.ErrorCode.Message);
            return op.GetResults();
        }

        public static void Wait(Windows.Foundation.IAsyncInfo info)
        {
            while (info.Status == Windows.Foundation.AsyncStatus.Started) System.Threading.Thread.Sleep(5);
        }
    }
}
