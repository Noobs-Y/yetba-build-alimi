using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using BuildAlimi;

// 균열 처치 수 테스트: 세는 규칙 + 상태창 읽기
// 사용법: KillTest.exe [test\samples 폴더] [크기%,크기%...]  뒤 인자가 있으면 그 크기의 숫자 섞기 시험만
//   (상태창 그림에 다른 사람 이름이 있는 것은 저장소에 안 올림 → 없으면 건너뜀)
class KillTest
{
    static int fails;
    static void Check(string name, bool ok, string detail) { Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail); if (!ok) fails++; }
    static void See(KillTracker t, params int[] vs) { foreach (int v in vs) t.Feed(v); }

    static void Counting()
    {
        Console.WriteLine("[세는 규칙]");
        var t = new KillTracker();
        Check("처음엔 대기중", t.Text == "처치 대기중", t.Text);
        See(t, 51); Check("처음 값은 한 번으론 안 믿음", t.Value == -1, t.Text);
        See(t, 51); Check("두 번이면 51", t.Text == "51마리 처치", t.Text);
        See(t, 52); Check("+1 바로", t.Value == 52, t.Text);
        See(t, 62); Check("+10 바로", t.Value == 62, t.Text);
        See(t, 73); Check("+11은 한 번 더 확인", t.Value == 62, t.Text);
        See(t, 73); Check("두 번이면 73", t.Value == 73, t.Text);
        See(t, -1, -1); Check("줄이 사라져도 숫자 유지", t.Value == 73, t.Text);
        See(t, 63); Check("죽어서 -10: 한 번은 확인", t.Value == 73, t.Text);
        See(t, 63); Check("두 번이면 63", t.Value == 63, t.Text);
        See(t, 1, 1); Check("크게 줄면 두 번으로도 안 바뀜", t.Value == 63, t.Text);
        See(t, 1); Check("세 번이면 새 균열 1", t.Value == 1, t.Text);
        See(t, 249, 5, 249, 5); Check("5는 바로, 249는 띄엄띄엄이라 무시", t.Value == 5, t.Text);
        See(t, 30, -1, 30); Check("중간에 못 읽으면 연속 아님", t.Value == 5, t.Text);
        t.Reset(); Check("빌드 바꾸면 처음부터", t.Text == "처치 대기중", t.Text);
        Check("균열에서만", KillTracker.IsRift("균열") && !KillTracker.IsRift("제단") && !KillTracker.IsRift(null), "");
    }

    static int Read(Bitmap b, StringBuilder log)
    {
        using (Bitmap c = b.Clone(new Rectangle(0, 0, b.Width, b.Height), PixelFormat.Format32bppArgb)) return KillOcr.Read(c, log);
    }

    static Bitmap Scale(Bitmap b0, double p, InterpolationMode m)
    {
        int w = (int)(b0.Width * p), h = (int)(b0.Height * p);
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = m; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(b0, 0, 0, w, h); }
        return b;
    }

    // 4·6·7·8·9 는 상태창 캡처에 없어 게임 글꼴 점 그림으로 그림. 나머지는 캡처에서 오림
    static readonly Dictionary<char, string> Dots = new Dictionary<char, string> {
        { '4', "...#. ..##. ..##. .#.#. .#.#. #..#. #..#. ##### ...#. ...#." }, { '6', ".###. #...# #.... #.... ####. #...# #...# #...# #...# .###." },
        { '7', "##### #...# #...# ....# ...#. ...#. ..#.. ..#.. ..#.. ..#.." }, { '8', ".###. #...# #...# #...# .###. #...# #...# #...# #...# .###." },
        { '9', ".###. #...# #...# #...# #...# .#### ....# ....# #...# .###." }, { '5', "##### #.... #.... #.... ####. #...# ....# ....# #...# .###." },
        { '1', "..#.. .##.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.." } };
    static readonly Dictionary<char, int> SrcX = new Dictionary<char, int> { { '2', 264 }, { '0', 280 }, { '3', 296 } };

    static Bitmap WithNumber(Bitmap s, string num)
    {
        var b = new Bitmap(480, 176, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.DrawImage(s, new Rectangle(0, 0, 480, 176), new Rectangle(40, 188, 480, 176), GraphicsUnit.Pixel);
            g.DrawImage(s, new Rectangle(262 - 40, 269 - 188, 110, 33), new Rectangle(390, 269, 110, 33), GraphicsUnit.Pixel); // 옛 숫자 지움
        }
        int x = 264;
        foreach (char ch in num)
        {
            int sx;
            if (SrcX.TryGetValue(ch, out sx)) Paste(s, b, sx, 16, x);
            else
            {
                string[] r = Dots[ch].Split(' ');
                for (int j = 0; j < 10; j++) for (int i = 0; i < 5; i++) if (r[j][i] == '#')
                    using (Graphics g = Graphics.FromImage(b)) using (var br = new SolidBrush(Color.FromArgb(74, 71, 68))) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; g.FillRectangle(br, x - 40 + i * 2.667f, 271 - 188 + j * 2.667f, 2.667f, 2.667f); }
            }
            x += 16;
        }
        Paste(s, b, 312, 56, x);
        return b;
    }

    static void Paste(Bitmap s, Bitmap b, int sx, int w, int dx)
    {
        for (int y = 269; y < 302; y++) for (int i = 0; i < w; i++) { Color c = s.GetPixel(sx + i, y); if (c.R - c.B < 58 && (c.R + c.G + c.B) / 3 < 128 && dx - 40 + i < b.Width) b.SetPixel(dx - 40 + i, y - 188, c); }
    }

    static void Sizes(Bitmap s, string sizes)
    {
        Console.WriteLine("[여러 숫자 읽기]");
        var nums = new List<string>(); for (int i = 0; i < 100; i++) nums.Add(i.ToString());
        nums.AddRange(new[] { "100", "101", "118", "149", "168", "186", "203", "249", "250", "356", "689", "808", "999", "1234" });
        foreach (string ps in sizes.Split(','))
        {
            double p = int.Parse(ps) / 100.0; int ok = 0, none = 0, all = 0; var wrong = new List<string>(); var miss = new List<string>();
            foreach (string n in nums) using (Bitmap b0 = WithNumber(s, n)) using (Bitmap b1 = b0.Clone(new Rectangle(0, 76, 480, 44), PixelFormat.Format32bppArgb))
                foreach (InterpolationMode m in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear, InterpolationMode.HighQualityBicubic })
                    using (Bitmap b = Scale(b1, p, m))
                    { all++; int r = KillOcr.Read(b, null); if (r == int.Parse(n)) ok++; else if (r < 0) { none++; if (miss.Count < 12) miss.Add(n); } else wrong.Add(n + "→" + r); }
            Check("크기 " + ps + "%", wrong.Count == 0 && (p < 0.7 || ok >= all * 95 / 100), "맞음 " + ok + "/" + all + ", 못 읽음 " + none + " " + string.Join(",", miss.ToArray()) + ", 틀림 " + wrong.Count + " " + string.Join(" ", wrong.ToArray()));
        }
    }

    static void Reading(string dir)
    {
        Console.WriteLine("[상태창 읽기]");
        string f203 = Path.Combine(dir, "상태창_처치203.png"), f51 = Path.Combine(dir, "상태창_처치51줄.png"), f0 = Path.Combine(dir, "상태창_처치없음.png");
        if (!File.Exists(f203) || !File.Exists(f51) || !File.Exists(f0)) { Console.WriteLine("  그림이 없어 건너뜀"); return; }
        using (var s = new Bitmap(f203)) using (var k = new Bitmap(f51)) using (var n = new Bitmap(f0))
        {
            var log = new StringBuilder(); int v = Read(s, log); Check("실제 상태창 203마리", v == 203, v + "  " + log);
            log = new StringBuilder(); v = Read(n, log); Check("처치 줄 없는 상태창", v == -1, v + "  " + log);
            // 51 캡처는 글자만 딱 오린 것이라 상태창 빈 자리에 붙여서 봄
            using (Bitmap b = WithNumber(s, "2")) { using (Graphics g = Graphics.FromImage(b)) { g.DrawImage(s, new Rectangle(8, 80, 400, 34), new Rectangle(385, 269, 100, 34), GraphicsUnit.Pixel); g.DrawImage(k, new Rectangle(14, 82, k.Width, k.Height)); } log = new StringBuilder(); v = Read(b, log); Check("줄어들고 흐려진 51마리 그림: 틀리게 읽지 않음", v == 51 || v == -1, v + "  " + log); }
            using (Bitmap b = WithNumber(s, "204")) { using (Graphics g = Graphics.FromImage(b)) g.DrawImage(s, new Rectangle(8, 16, 420, 33), new Rectangle(48, 269, 420, 33), GraphicsUnit.Pixel); v = Read(b, null); Check("위 203, 아래 204 → 204", v == 204, v.ToString()); }
            foreach (int[] r in new[] { new[] { 262, 17 }, new[] { 278, 17 }, new[] { 294, 17 }, new[] { 310, 26 }, new[] { 120, 30 } })
                using (Bitmap b = WithNumber(s, "203")) { using (Graphics g = Graphics.FromImage(b)) g.DrawImage(s, new Rectangle(r[0] - 40, 81, r[1], 33), new Rectangle(400, 269, r[1], 33), GraphicsUnit.Pixel); v = Read(b, null); Check("글자 일부 가림 (x " + r[0] + ") → 못 읽음", v == -1, v.ToString()); }
            using (var big = new Bitmap(1152, 685, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big)) { g.Clear(Color.FromArgb(70, 45, 20)); g.DrawImage(s, 389, 90, s.Width, s.Height); }
                var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 20; i++) v = KillOcr.Read(big, null);
                Check("게임 화면 크기에서 203", v == 203, v + ", 한 번 " + sw.ElapsedMilliseconds / 20 + "ms");
            }
        }
    }

    static int Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (a.Length > 1) { using (var s = new Bitmap(Path.Combine(a[0], "상태창_처치203.png"))) Sizes(s, a[1]); }
        else { Counting(); if (a.Length > 0) Reading(a[0]); }
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
