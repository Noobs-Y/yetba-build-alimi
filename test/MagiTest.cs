using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using BuildAlimi;

// 마기지체 알림 테스트: 시간 규칙 + 글자 읽기
// 사용법: MagiTest.exe [test\samples 폴더] [게임 화면 전체 캡처(173초), 없으면 건너뜀]
class MagiTest
{
    static int fails;
    static void Check(string name, bool ok, string detail) { Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail); if (!ok) fails++; }

    static readonly DateTime T0 = new DateTime(2026, 12, 25, 12, 0, 0);
    static DateTime At(double s) { return T0.AddSeconds(s); }

    static void Rules()
    {
        Console.WriteLine("[시간 규칙]");
        var m = new MagiTimer();
        Check("처음엔 아무것도 없음", m.Now(T0) == -1 && m.Bar(T0) == 0 && m.Big(T0) == 0 && !m.EndMsg(T0), "");
        m.Feed(180, At(0)); Check("한 번으론 안 믿음", m.Now(At(0)) == -1, "");
        // 180초부터 끝까지 0.2초마다
        var says = new List<string>(); int ends = 0; var bars = new SortedSet<int>(); var bigs = new SortedSet<int>(); bool barAfter = false; string endAt = "";
        for (double t = 0.2; t < 184; t += 0.2)
        {
            int left = 180 - (int)t; m.Feed(left > 0 ? left : -1, At(t));
            if (m.Say != null) { says.Add(m.Say + "@" + left); m.Say = null; }
            if (m.SayEnd) { ends++; endAt = left.ToString(); m.SayEnd = false; }
            int b = m.Bar(At(t)), g = m.Big(At(t));
            if (b > 0) { bars.Add(b); if (left <= 90) barAfter = true; if (b != left - 90) barAfter = true; }
            if (g > 0) bigs.Add(g);
        }
        Check("막대 90→1, 게임 초 − 90", bars.Count == 90 && bars.Max == 90 && bars.Min == 1 && !barAfter, bars.Count + "개");
        Check("마기 지속 끝은 90초에 한 번", ends == 1 && endAt == "90", ends + "번 @" + endAt);
        Check("음성은 10초에 한 번", says.Count == 1 && says[0] == "마기지체 10초@10", string.Join(",", says.ToArray()));
        Check("큰 숫자 10→1", bigs.Count == 10 && bigs.Max == 10, bigs.Count + "개");
        Check("글자가 사라지면 다 사라짐", m.Now(At(184)) == -1 && m.Big(At(184)) == 0 && m.Bar(At(184)) == 0, "");
        // 다시 외움
        m.Feed(180, At(200)); m.Feed(180, At(200.2)); Check("다시 쓰면 막대 90부터", m.Bar(At(200.2)) == 90, m.Bar(At(200.2)).ToString());
        m.Feed(130, At(200.4)); Check("한 번 튀는 숫자는 무시", m.Bar(At(200.4)) == 90, m.Bar(At(200.4)).ToString());
        m.Feed(-1, At(201.4)); Check("잠깐 안 보이면 이어서 셈", m.Now(At(201.4)) == 179, m.Now(At(201.4)).ToString());
        m.Feed(-1, At(202.9)); Check("2초 넘게 안 보이면 숨김", m.Now(At(202.9)) == -1, "");
        m.Feed(170, At(210)); m.Feed(170, At(210.2)); Check("다시 보이면 이어짐", m.Bar(At(210.2)) == 80, "");
        // 10초 밑에서 알트탭했다 돌아와도 두 번 말하지 않음
        m = new MagiTimer(); m.Feed(11, At(0)); m.Feed(11, At(0.2)); m.Feed(10, At(1)); bool one = m.Say != null; m.Say = null;
        m.Feed(-1, At(4)); m.Feed(6, At(5)); m.Feed(6, At(5.2)); Check("가려졌다 돌아와도 한 번만 말함", one && m.Say == null && m.Big(At(5.2)) == 6, "");
        m.Feed(180, At(9)); m.Feed(180, At(9.2)); Check("다시 쓰면 큰 숫자 바로 사라짐", m.Big(At(9.2)) == 0, "");
        m = new MagiTimer(); m.Feed(60, At(0)); m.Feed(60, At(0.2)); Check("중간(60초)에 켜면 막대 없음, 끝 알림도 없음", m.Bar(At(0.2)) == 0 && !m.SayEnd && !m.EndMsg(At(0.2)), "");
    }

    static Bitmap To32(Bitmap b) { return b.Clone(new Rectangle(0, 0, b.Width, b.Height), PixelFormat.Format32bppArgb); }

    // 게임 글꼴 점 그림 (캡처에서 뽑은 이름·초는 실제 그림을 오려 붙임 → 여기선 숫자만 점으로 그림)
    static readonly string[] D = {
        ".###. #...# #...# #...# #...# #...# #...# #...# #...# .###.", "..#.. .##.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#.. ..#..",
        ".###. #...# #...# ....# ...#. ..#.. .#... #.... #.... #####", ".###. #...# #...# ....# ..##. ....# ....# #...# #...# .###.",
        "...#. ..##. ..##. .#.#. .#.#. #..#. #..#. ##### ...#. ...#.", "##### #.... #.... #.... ####. #...# ....# ....# #...# .###.",
        ".###. #...# #.... #.... ####. #...# #...# #...# #...# .###.", "##### #...# #...# ....# ...#. ...#. ..#.. ..#.. ..#.. ..#..",
        ".###. #...# #...# #...# .###. #...# #...# #...# #...# .###.", ".###. #...# #...# #...# #...# .#### ....# ....# #...# .###." };
    const double C0 = 2.54, X0 = 10.75, Y0 = 4;

    // 실제 이름·초 글자 + 숫자 n 을 바탕(bg) 위에
    static Bitmap Line(Bitmap real, Bitmap bg, Point at, int n)
    {
        var b = new Bitmap(250, 40, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.DrawImage(bg, new Rectangle(0, 0, 250, 40), new Rectangle(at.X, at.Y, 250, 40), GraphicsUnit.Pixel);
            using (var dim = new SolidBrush(Color.FromArgb(0, 0, 0, 0))) g.FillRectangle(dim, 0, 0, 1, 1);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            string s = n.ToString();
            for (int k = 0; k < s.Length; k++)
            {
                string[] r = D[s[s.Length - 1 - k] - '0'].Split(' ');
                using (var path = new GraphicsPath(FillMode.Winding))
                {
                    for (int j = 0; j < 10; j++) for (int i = 0; i < 5; i++) if (r[j][i] == '#') path.AddRectangle(new RectangleF((float)(X0 + (74 - 6 * k + i) * C0), (float)(Y0 + j * C0), (float)C0 + 0.05f, (float)C0 + 0.05f));
                    g.FillPath(Brushes.White, path);
                }
            }
        }
        for (int y = 0; y < 34; y++) for (int x = 0; x < real.Width; x++)
        {
            if (x > 128 && x < 212) continue; // 옛 숫자 자리
            Color c = real.GetPixel(x, y); int m = Math.Min(c.R, Math.Min(c.G, c.B));
            if (m > 100) { Color o = b.GetPixel(x, y); float a = Math.Min(1f, (m - 100) / 130f); b.SetPixel(x, y, Color.FromArgb((int)(o.R + (255 - o.R) * a), (int)(o.G + (255 - o.G) * a), (int)(o.B + (255 - o.B) * a))); }
        }
        return b;
    }

    static Bitmap Scale(Bitmap b0, double p, InterpolationMode m)
    {
        var b = new Bitmap((int)(b0.Width * p), (int)(b0.Height * p), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = m; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(b0, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b0.Width, b0.Height, GraphicsUnit.Pixel); }
        return b;
    }

    static void Reading(string dir, string full, double[] sizes)
    {
        Console.WriteLine("[글자 읽기]");
        using (var raw = new Bitmap(Path.Combine(dir, "마기지체_159.png"))) using (Bitmap s = To32(raw))
        {
            var log = new StringBuilder(); int v = MagiOcr.Read(s, C0, log); Check("실제 캡처 159초 (아래 노도성황 237·만파지독 52)", v == 159, v + "  " + log);
            using (Bitmap o = s.Clone(new Rectangle(0, 35, s.Width, s.Height - 35), PixelFormat.Format32bppArgb)) { log = new StringBuilder(); v = MagiOcr.Read(o, C0, log); Check("다른 마법만 있으면 안 읽음", v == -1, v + "  " + log); }
            using (Bitmap o = new Bitmap(s.Width, s.Height + 80, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(o)) { g.Clear(Color.Black); g.DrawImage(s, new Rectangle(0, 0, 246, 68), new Rectangle(0, 35, 246, 68), GraphicsUnit.Pixel); g.DrawImage(s, new Rectangle(0, 72, 246, 34), new Rectangle(0, 0, 246, 34), GraphicsUnit.Pixel); }
                v = MagiOcr.Read(o, C0, null); Check("마기지체가 셋째 줄이어도 159", v == 159, v.ToString());
            }
            using (Bitmap black = new Bitmap(250, 40, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(black)) g.Clear(Color.Black);
                foreach (double p in sizes)
                {
                    int ok = 0, none = 0; var wrong = new List<string>();
                    for (int n = 0; n <= 240; n++) using (Bitmap l = Line(s, black, Point.Empty, n)) using (Bitmap q = Scale(l, p, InterpolationMode.HighQualityBilinear))
                    { int r = MagiOcr.Read(q, C0 * p, null); if (r == n) ok++; else if (r < 0) { none++; if (none == 1) { var lg = new StringBuilder(); MagiOcr.Read(q, C0 * p, lg); Console.WriteLine("     첫 실패 " + n + ": " + lg); } } else wrong.Add(n + "→" + r); }
                    Check("0~240초, 크기 " + (int)(p * 100) + "%", wrong.Count == 0 && ok >= 230, "맞음 " + ok + "/241, 못 읽음 " + none + ", 틀림 " + string.Join(" ", wrong.ToArray()));
                }
            }
            if (full == null || !File.Exists(full)) { Console.WriteLine("  게임 화면 캡처가 없어 나머지는 건너뜀"); return; }
            using (var f0 = new Bitmap(full)) using (Bitmap f = To32(f0))
            {
                double cell; var client = new Rectangle(0, 18, 2000, 1070); Rectangle a = MagiOcr.Area(client, out cell);
                using (Bitmap c = f.Clone(a, PixelFormat.Format32bppArgb))
                {
                    log = new StringBuilder(); var sw = System.Diagnostics.Stopwatch.StartNew(); v = MagiOcr.Read(c, cell, log); for (int i = 0; i < 19; i++) MagiOcr.Read(c, cell, null);
                    Check("게임 화면 전체 캡처 173초", v == 173, v + ", 점 " + cell.ToString("0.00") + ", 한 번 " + sw.ElapsedMilliseconds / 20 + "ms, " + a + "  " + log);
                }
                // 밝은 바닥 무늬 위에서: 못 읽을 순 있어도 틀리면 안 됨
                var rnd = new Random(7); int good = 0, miss = 0, total = 400; var bad = new List<string>();
                for (int i = 0; i < total; i++)
                {
                    int n = rnd.Next(1, 181); var at = new Point(rnd.Next(400, 1130), rnd.Next(60, 780));
                    using (Bitmap l = Line(s, f, at, n)) { int r = MagiOcr.Read(l, C0, null); if (r == n) good++; else if (r < 0) miss++; else bad.Add(n + "→" + r); }
                }
                Check("무늬 바닥 위 400번: 틀림 없음", bad.Count == 0, "맞음 " + good + ", 못 읽음 " + miss + ", 틀림 " + string.Join(" ", bad.ToArray()));
                int ghosts = 0;
                using (Bitmap c = f.Clone(new Rectangle(420, 60, 960, 780), PixelFormat.Format32bppArgb)) for (double z = 1.2; z < 3; z += 0.1) if (MagiOcr.Read(c, z, null) >= 0) ghosts++;
                using (Bitmap c = f.Clone(new Rectangle(200, 860, 1200, 200), PixelFormat.Format32bppArgb)) for (double z = 1.2; z < 3; z += 0.1) if (MagiOcr.Read(c, z, null) >= 0) ghosts++;
                Check("글자 없는 화면·채팅창에서 헛것 안 봄", ghosts == 0, ghosts.ToString());
            }
        }
    }

    static int Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        // 셋째 인자 = 글자 크기들(%). 나눠서 동시에 돌릴 때 씀
        double[] sizes = a.Length > 2 ? Array.ConvertAll(a[2].Split(','), t => int.Parse(t) / 100.0) : new[] { 0.7, 0.8, 0.9, 1.0, 1.25 };
        Rules();
        if (a.Length > 0) Reading(a[0], a.Length > 1 ? a[1] : null, sizes);
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
