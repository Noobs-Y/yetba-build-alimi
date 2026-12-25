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

    // 내 것 / 그룹원 것 구분 (회색 선, 줄 고정의 노란 "준비")
    static void Party(string dir)
    {
        Console.WriteLine("[파티원 구분]");
        var files = new[] { new { F = "마기지체_파티177_174.png", C = 2.8, Me = 177, Mate = 174, Y = 65 }, new { F = "마기지체_파티준비_179.png", C = 2.8, Me = -1, Mate = 179, Y = 47 } };
        foreach (var t in files)
            using (var raw = new Bitmap(Path.Combine(dir, t.F))) using (Bitmap s = To32(raw))
            {
                foreach (double k in new[] { 1.25, 1.0, 0.9, 0.8, 0.7 }) foreach (double e in new[] { 0.9, 1.0, 1.1 }) using (Bitmap q = Scale(s, k, InterpolationMode.HighQualityBilinear))
                {
                    var log = new StringBuilder(); int mate, me = MagiOcr.Read(q, t.C * k * e, log, out mate);
                    Check(t.F + " 크기 " + k + " 어림 " + e, me == t.Me && mate == t.Mate, me + " / " + mate + (me == t.Me && mate == t.Mate ? "" : "  " + log));
                }
                // 선이 안 보여도(배경이 밝을 때) 노란 준비 줄이나 줄 순서로 구분
                using (Bitmap q = To32(s))
                {
                    using (Graphics g = Graphics.FromImage(q)) g.DrawImage(s, new Rectangle(0, t.Y - 2, s.Width, 5), new Rectangle(0, t.Y - 5, s.Width, 2), GraphicsUnit.Pixel);
                    int mate, me = MagiOcr.Read(q, t.C, null, out mate); Check(t.F + " 선 없이", me == t.Me && mate == t.Mate, me + " / " + mate);
                }
                // 선 아래만 = 노란 줄 없이 선만 있는 경우
                using (Bitmap q = s.Clone(new Rectangle(0, t.Y - 6, s.Width, s.Height - t.Y + 6), PixelFormat.Format32bppArgb))
                { int mate, me = MagiOcr.Read(q, t.C, null, out mate); Check(t.F + " 선과 파티원 줄만", me == -1 && mate == t.Mate, me + " / " + mate); }
            }
        using (var raw = new Bitmap(Path.Combine(dir, "마기지체_159.png"))) using (Bitmap s = To32(raw)) { int mate, me = MagiOcr.Read(s, C0, null, out mate); Check("나만 쓰면 파티원 없음", me == 159 && mate == -1, me + " / " + mate); }
    }

    // 표시 창을 넓게 쓰거나 다른 자리에 두는 사람
    static void Wide(string dir)
    {
        Console.WriteLine("[넓은 배치 · 다른 자리]");
        using (var raw = new Bitmap(Path.Combine(dir, "마기지체_넓은25.png"))) using (Bitmap s = To32(raw))
        {
            foreach (double k in new[] { 1.0, 1.1, 1.2 }) foreach (double e in new[] { 0.9, 1.0, 1.1 }) using (Bitmap q = Scale(s, k, InterpolationMode.HighQualityBicubic))
            { var log = new StringBuilder(); int mate, v = MagiOcr.Read(q, 1.47 * k * e, log, out mate); Check("넓은 25초 크기 " + k + " 어림 " + e, v == 25 && mate == -1, v + " / " + mate + "  " + log); }
            // 다른 자리에 둔 화면 전체를 흉내: 25 → 24 → 23 (숫자 칸을 옮겨 그림)
            var client = new Rectangle(100, 50, 1280, 720); int now = 25; bool frozen = true; int grabs = 0;
            using (var screen = new Bitmap(1400, 800, PixelFormat.Format32bppArgb))
            {
                Action draw = delegate
                {
                    using (Graphics g = Graphics.FromImage(screen))
                    {
                        g.Clear(Color.FromArgb(60, 38, 14)); g.DrawImage(s, new Rectangle(900, 300, s.Width, s.Height), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel);
                        if (now != 25)
                        {
                            g.FillRectangle(new SolidBrush(Color.FromArgb(60, 38, 14)), 900 + 286, 300 + 32, 11, 18);
                            string[] r = D[now % 10].Split(' ');
                            for (int j = 0; j < 10; j++) for (int i = 0; i < 5; i++) if (r[j][i] == '#') { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillRectangle(Brushes.White, 900 + 288.4f + i * 1.47f, 300 + 33.6f + j * 1.47f, 1.55f, 1.55f); }
                        }
                    }
                };
                draw();
                var f = new MagiFinder { Grab = r => { grabs++; return screen.Clone(r, PixelFormat.Format32bppArgb); } };
                int got = -1; double t = 0; long slow = 0;
                for (; t < 12; t += 0.2) { var sw = System.Diagnostics.Stopwatch.StartNew(); got = f.Read(client, At(t)).Magi; slow = Math.Max(slow, sw.ElapsedMilliseconds); if (got >= 0) break; }
                Check("멈춘 글자(채팅 등)는 안 믿음", got < 0 && f.Spot.IsEmpty, got + ", 가장 오래 " + slow + "ms");
                frozen = false; double start = t; got = -1;
                for (; t < start + 12; t += 0.2) { int want = 25 - (int)(t - start); if (want != now) { now = want; draw(); } got = f.Read(client, At(t)).Magi; if (got >= 0) break; }
                Check("줄어드는 글자는 자리를 외움", got == now && f.Learned && !f.Spot.IsEmpty, got + " (화면 " + now + "), " + (t - start).ToString("0.0") + "초 걸림, " + f.Spot + " 점 " + f.SpotCell.ToString("0.00"));
                bool same = true; for (int i = 0; i < 10; i++) { now = 22 - i; if (now < 20) break; draw(); t += 1; int g2 = f.Read(client, At(t)).Magi; if (g2 != now) { same = false; Console.WriteLine("     " + now + "→" + g2); } }
                Check("그 뒤로는 바로 읽음", same && !frozen, "");
            }
        }
    }

    static int ReadPar(Bitmap b, double cell, StringBuilder log, out int mate) { List<MagiOcr.Row> rows; return MagiOcr.Read(new MagiOcr.Shot(b), MagiOcr.Par, cell, log, out mate, out rows); }

    // 파력무참 179초 캡처의 이름·초 + 숫자 n 을 바탕 위에
    static Bitmap ParLine(Bitmap real, Bitmap bg, Point at, int n)
    {
        const double c = 2.53, x0 = 19, y0 = 7.4;
        var b = new Bitmap(264, 44, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.DrawImage(bg, new Rectangle(0, 0, 264, 44), new Rectangle(at.X, at.Y, 264, 44), GraphicsUnit.Pixel);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            string s = n.ToString();
            for (int k = 0; k < s.Length; k++)
            {
                string[] r = D[s[s.Length - 1 - k] - '0'].Split(' ');
                using (var path = new GraphicsPath(FillMode.Winding))
                {
                    for (int j = 0; j < 10; j++) for (int i = 0; i < 5; i++) if (r[j][i] == '#') path.AddRectangle(new RectangleF((float)(x0 + (74 - 6 * k + i) * c), (float)(y0 + j * c), (float)c + 0.05f, (float)c + 0.05f));
                    g.FillPath(Brushes.White, path);
                }
            }
        }
        for (int y = 0; y < 38; y++) for (int x = 0; x < 264; x++)
        {
            if (x > 140 && x < 220) continue;
            Color q = real.GetPixel(x, y); int m = Math.Min(q.R, Math.Min(q.G, q.B));
            if (m > 100) { Color o = b.GetPixel(x, y); float a = Math.Min(1f, (m - 100) / 130f); b.SetPixel(x, y, Color.FromArgb((int)(o.R + (255 - o.R) * a), (int)(o.G + (255 - o.G) * a), (int)(o.B + (255 - o.B) * a))); }
        }
        return b;
    }

    static Bitmap Stack(int gap, bool line, params Bitmap[] bs) // 줄을 아래로 쌓음. line = 마지막 줄 위에 회색 선
    {
        var o = new Bitmap(270, bs.Length * 46 + gap + 10, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(o))
        {
            g.Clear(Color.Black);
            for (int i = 0; i < bs.Length; i++)
            {
                bool last = i == bs.Length - 1;
                g.DrawImage(bs[i], new Rectangle(0, i * 46 + (last ? gap : 0), bs[i].Width, 34), 0, 0, bs[i].Width, 34, GraphicsUnit.Pixel);
                if (last && line) using (var b = new SolidBrush(Color.FromArgb(110, 110, 110))) g.FillRectangle(b, 0, i * 46 + gap - 9, 270, 3);
            }
        }
        return o;
    }

    static void ParSkill(string dir, string full, double[] sizes)
    {
        Console.WriteLine("[파력무참]");
        var m = new MagiTimer("파력무참", MagiTimer.ParBarSec); var says = new List<string>(); var bars = new SortedSet<int>(); int ends = 0; string endAt = ""; bool off = false; m.Feed(180, At(0));
        for (double t = 0.2; t < 184; t += 0.2)
        {
            int left = 180 - (int)t; m.Feed(left > 0 ? left : -1, At(t));
            if (m.Say != null) { says.Add(m.Say + "@" + left); m.Say = null; }
            if (m.SayEnd) { ends++; endAt = left.ToString(); m.SayEnd = false; }
            int b = m.Bar(At(t)); if (b > 0) { bars.Add(b); if (b != left - 135) off = true; }
        }
        Check("막대 45→1, 게임 초 − 135", bars.Count == 45 && bars.Max == 45 && bars.Min == 1 && !off, bars.Count + "개");
        Check("지속 끝은 135초에 한 번, 음성은 10초에 한 번", ends == 1 && endAt == "135" && says.Count == 1 && says[0] == "파력무참 10초@10", endAt + " " + string.Join(",", says.ToArray()));

        int mate;
        using (var raw = new Bitmap(Path.Combine(dir, "파력무참_179.png"))) using (Bitmap s = To32(raw))
        using (var raw2 = new Bitmap(Path.Combine(dir, "마기지체_159.png"))) using (Bitmap magi = To32(raw2))
        using (Bitmap black = new Bitmap(270, 50, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(black)) g.Clear(Color.Black);
            foreach (double k in new[] { 0.6, 0.7, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5 }) foreach (double e in new[] { 0.9, 1.0, 1.1 }) using (Bitmap q = Scale(s, k, InterpolationMode.HighQualityBilinear))
            { var log = new StringBuilder(); int v = ReadPar(q, C0 * k * e, log, out mate); Check("실제 캡처 179초 크기 " + k + " 어림 " + e, v == 179 && mate == -1, v + " / " + mate + (v == 179 ? "" : "  " + log)); }
            Check("파력무참을 마기지체로 안 읽음", MagiOcr.Read(s, C0, null) == -1, "");
            Check("마기지체를 파력무참으로 안 읽음", ReadPar(magi, C0, null, out mate) == -1 && mate == -1, "");
            foreach (double p in sizes)
            {
                int ok = 0, none = 0; var wrong = new List<string>();
                for (int n = 0; n <= 240; n++) using (Bitmap l = ParLine(s, black, Point.Empty, n)) using (Bitmap q = Scale(l, p, InterpolationMode.HighQualityBilinear))
                { int r = ReadPar(q, C0 * p, null, out mate); if (r == n) ok++; else if (r < 0) { none++; if (none == 1) { var lg = new StringBuilder(); ReadPar(q, C0 * p, lg, out mate); Console.WriteLine("     첫 실패 " + n + ": " + lg); } } else wrong.Add(n + "→" + r); }
                Check("0~240초, 크기 " + (int)(p * 100) + "%", wrong.Count == 0 && ok >= 230, "맞음 " + ok + "/241, 못 읽음 " + none + ", 틀림 " + string.Join(" ", wrong.ToArray()));
            }
            using (Bitmap l = ParLine(s, black, Point.Empty, 143)) using (Bitmap l2 = ParLine(s, black, Point.Empty, 120))
            {
                using (Bitmap q = Stack(0, false, magi, l)) { int a = MagiOcr.Read(q, C0, null), v = ReadPar(q, C0, null, out mate); Check("마기 159 · 파력 143 같이", a == 159 && v == 143 && mate == -1, a + " / " + v); }
                using (Bitmap q = Stack(0, false, l, magi)) { int a = MagiOcr.Read(q, C0, null), v = ReadPar(q, C0, null, out mate); Check("순서를 바꿔도", a == 159 && v == 143, a + " / " + v); }
                using (Bitmap q = Stack(14, true, magi, l)) { int a = MagiOcr.Read(q, C0, null), v = ReadPar(q, C0, null, out mate); Check("선 아래 파력 = 파티원 것이라 내 것 아님", a == 159 && v == -1 && mate == 143, a + " / " + v + " / " + mate); }
                using (Bitmap q = Stack(14, true, l, l2)) { int v = ReadPar(q, C0, null, out mate); Check("나 143 · 파티원 120", v == 143 && mate == 120, v + " / " + mate); }
                // 줄 고정: 내 것이 노란 "파력무참 준비"일 때
                using (Bitmap yel = To32(l))
                {
                    for (int y = 0; y < yel.Height; y++) for (int x = 0; x < yel.Width; x++) { Color c = yel.GetPixel(x, y); yel.SetPixel(x, y, x > 140 ? Color.Black : Color.FromArgb(c.R, c.G, c.B / 5)); }
                    using (Bitmap q = Stack(14, false, yel, l2)) { int v = ReadPar(q, C0, null, out mate); Check("내 것은 준비 · 파티원 120", v == -1 && mate == 120, v + " / " + mate); }
                }
                // 다른 자리에 둔 표시 창에 파력무참만 있을 때도 찾아서 외움
                var client = new Rectangle(0, 0, 1280, 720); int now = 143;
                var f = new MagiFinder { UseMagi = true, UsePar = true, Grab = r =>
                {
                    using (var screen = new Bitmap(1280, 720, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(screen)) { g.Clear(Color.FromArgb(40, 30, 14)); using (Bitmap z = ParLine(s, black, Point.Empty, now)) using (Bitmap y = Scale(z, 0.62, InterpolationMode.HighQualityBilinear)) g.DrawImage(y, new Rectangle(800, 400, y.Width, y.Height), 0, 0, y.Width, y.Height, GraphicsUnit.Pixel); }
                        return screen.Clone(r, PixelFormat.Format32bppArgb);
                    }
                } };
                MagiFinder.Got got = null; double t2 = 0; long slow = 0;
                for (; t2 < 14; t2 += 0.2) { now = 143 - (int)t2; var sw = System.Diagnostics.Stopwatch.StartNew(); got = f.Read(client, At(t2)); slow = Math.Max(slow, sw.ElapsedMilliseconds); if (got.Par >= 0) break; }
                Check("다른 자리의 파력무참도 찾음", got.Par == now && got.Magi == -1 && f.Learned, got.Par + " (화면 " + now + "), " + t2.ToString("0.0") + "초, 가장 오래 " + slow + "ms");
            }
            if (full == null || !File.Exists(full)) return;
            using (var f0 = new Bitmap(full)) using (Bitmap f = To32(f0))
            {
                var rnd = new Random(7); int good = 0, miss = 0, total = 400; var bad = new List<string>();
                for (int i = 0; i < total; i++)
                {
                    int n = rnd.Next(1, 181); var at = new Point(rnd.Next(400, 1130), rnd.Next(60, 780));
                    using (Bitmap l = ParLine(s, f, at, n)) { int r = ReadPar(l, C0, null, out mate); if (r == n) good++; else if (r < 0) miss++; else bad.Add(n + "→" + r); }
                }
                Check("무늬 바닥 위 400번: 틀림 없음", bad.Count == 0, "맞음 " + good + ", 못 읽음 " + miss + ", 틀림 " + string.Join(" ", bad.ToArray()));
                int ghosts = 0;
                foreach (Rectangle r in new[] { new Rectangle(0, 18, 960, 822), new Rectangle(960, 18, 900, 822), new Rectangle(200, 860, 1200, 200) })
                    using (Bitmap c = f.Clone(r, PixelFormat.Format32bppArgb)) for (double z = 1.2; z < 3; z += 0.1) if (ReadPar(c, z, null, out mate) >= 0 || mate >= 0) ghosts++;
                Check("글자 없는 화면·채팅창에서 헛것 안 봄", ghosts == 0, ghosts.ToString());
                double cell; Rectangle ar = MagiOcr.Area(new Rectangle(0, 18, 2000, 1070), out cell);
                using (Bitmap c = f.Clone(ar, PixelFormat.Format32bppArgb))
                {
                    var both = new MagiFinder { UsePar = true, Grab = r => c.Clone(new Rectangle(0, 0, c.Width, c.Height), PixelFormat.Format32bppArgb) };
                    var sw = System.Diagnostics.Stopwatch.StartNew(); MagiFinder.Got g = null; for (int i = 0; i < 20; i++) g = both.Read(new Rectangle(0, 18, 2000, 1070), At(i));
                    Check("둘 다 켜도 마기 173 그대로", g.Magi == 173 && g.Par == -1, g.Magi + ", 한 번 " + sw.ElapsedMilliseconds / 20 + "ms");
                }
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
        if (a.Length > 0) { Party(a[0]); Wide(a[0]); ParSkill(a[0], a.Length > 1 ? a[1] : null, sizes); }
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
