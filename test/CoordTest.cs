using System;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 내 위치 표시 테스트: 프로필 창 좌표 읽기 + 굴 그림 칸 계산
// 사용법: CoordTest.exe <test\samples 폴더> <굴그림 폴더> <예전 그림 폴더: 백업_옛바도구그림>
class CoordTest
{
    static int fails = 0;

    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    // 파란 출구 띠 색인가
    static bool Blue(Bitmap b, PointF p) { Color c = b.GetPixel((int)p.X, (int)p.Y); return c.B > 220 && c.G > 115 && c.B - c.R > 40 && c.G >= c.R - 5; }

    static int Main(string[] args)
    {
        string samples = args[0], pics = args[1], olds = args[2]; Console.OutputEncoding = new System.Text.UTF8Encoding(false);

        Console.WriteLine("[좌표 읽기]");
        // 프로필 캡처 (개인 파일이라 저장소엔 없음 → 없으면 건너뜀)
        string[][] cases = {
            new[] { "프로필_좌표0028_0016.png", "28", "16" },
            new[] { "프로필_경험치9514447908.png", "18", "20" },
            new[] { "프로필_경험치60913880.png", "27", "16" },
            new[] { "프로필_경험치7347681815.png", "26", "14" },
        };
        foreach (string[] c in cases)
        {
            string f = Path.Combine(samples, c[0]);
            if (!File.Exists(f)) { Console.WriteLine("  (없음) " + c[0]); continue; }
            using (var b = new Bitmap(f))
            {
                ExpOcr.Read(b);
                var log = new System.Text.StringBuilder();
                Point p = ExpOcr.ReadCoords(b, log);
                Check(c[0], p.X == int.Parse(c[1]) && p.Y == int.Parse(c[2]), p.X + "," + p.Y + "  " + log);
            }
        }
        // 게임의 쿨타임 표시 창(반투명 검은 판)이 좌표 줄 왼쪽을 덮은 경우: 못 읽을 순 있어도 틀리면 안 됨
        foreach (string[] c in cases)
        {
            string f = Path.Combine(samples, c[0]);
            if (!File.Exists(f)) continue;
            using (var b = new Bitmap(f))
            {
                ExpOcr.ResetIcon(); ExpOcr.Read(b);
                Rectangle ln = ExpOcr.CoordLine(b.Size);
                foreach (int dark in new[] { 60, 77, 90 })
                {
                    int hit = 0, none = 0, wrong = 0;
                    for (int cut = 5; cut <= 100; cut += 5)
                        using (var d = b.Clone(ln, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(d)) using (var br = new SolidBrush(Color.FromArgb(dark, 0, 0, 0))) g.FillRectangle(br, 0, 0, d.Width * cut / 100, d.Height);
                            Point q = ExpOcr.ReadCoordLine(d, null);
                            if (q.X < 0) none++; else if (q.X == int.Parse(c[1]) && q.Y == int.Parse(c[2])) hit++; else wrong++;
                        }
                    Check(c[0] + " 왼쪽을 덮음(진하기 " + dark + ")", wrong == 0 && hit >= 17, "맞음 " + hit + "/20, 못 읽음 " + none + ", 틀림 " + wrong);
                }
            }
        }
        // 아이콘을 못 찾은 그림 → 못 읽음
        using (var blank = new Bitmap(400, 200))
        {
            ExpOcr.ResetIcon();
            ExpOcr.Read(blank);
            Check("빈 화면 → 못 읽음", ExpOcr.ReadCoords(blank, null).X < 0, "");
        }

        Console.WriteLine("[굴 그림 칸]");
        PicGrid.SeenPath = Path.Combine(Path.GetTempPath(), "굴그림칸_test.txt");
        if (File.Exists(PicGrid.SeenPath)) File.Delete(PicGrid.SeenPath);
        PicGrid.ResetForTest();
        // 두 칸 묶음 무늬 → 촘촘한 쪽을 고름 / 진짜 큰 칸(20굴·제단)은 그대로
        string[][] first = {
            new[] { "흉노족\\16굴.jpg", "40", "40" }, new[] { "흉노족\\2굴.jpg", "40", "40" }, new[] { "흉노족\\12굴.jpg", "40", "20" },
            new[] { "흉노족\\14굴.jpg", "20", "40" }, new[] { "흉노족\\5굴.jpg", "30", "30" }, new[] { "흉노족\\6굴.jpg", "30", "30" },
            new[] { "흉노족\\20굴.jpg", "20", "20" }, new[] { "제단\\1굴.png", "28", "32" }, new[] { "제단\\9굴.png", "42", "35" },
        };
        foreach (string[] c in first)
            using (var b = new Bitmap(Path.Combine(c[0].StartsWith("제단") ? pics : olds, c[0])))
            {
                PicGrid g = PicGrid.For(Path.Combine(pics, c[0]), b);
                Check(c[0] + " 첫 후보 " + c[1] + "×" + c[2], g.Cur != null && g.Cur.Nx == int.Parse(c[1]) && g.Cur.Ny == int.Parse(c[2]), g.Status);
            }
        string p16 = Path.Combine(olds, "흉노족", "16굴.jpg");
        using (var b = new Bitmap(p16))
        {
            PicGrid g = PicGrid.For(p16, b);
            Check("16굴 맵 범위 찾음", g.Map.Width > 560 && g.Map.Height > 560, g.Map.ToString());
            PointF? a = g.ToPixel(20, 20, true);
            Check("좌표 20,20 → 그림 가운데쯤", a.HasValue && Math.Abs(a.Value.X - 308) < 15 && Math.Abs(a.Value.Y - 308) < 15, a.HasValue ? a.Value.ToString() : "null");
        }
        // 균열2: 처음엔 21×21, 21을 넘는 좌표가 두 번 연속 읽히면 더 촘촘한 후보로 바꿈
        string p20 = Path.Combine(pics, "균열", "2굴.jpg");
        using (var b = new Bitmap(p20))
        {
            PicGrid g = PicGrid.For(p20, b);
            Check("25,10 첫 번째 → 보류", g.ToPixel(25, 10, true) == null, g.Status);
            Check("25,10 같은 좌표 두 번째 → 아직 보류 (굴 바뀐 직후 남은 좌표일 수 있음)", g.ToPixel(25, 10, true) == null && g.Cur != null && g.Cur.Nx == 21, g.Status);
            PointF? c = g.ToPixel(26, 10, true);
            Check("26,10 걸어서 움직임 → 더 큰 맵", g.Cur != null && g.Cur.Nx > 26 && c.HasValue, g.Status);
            int nx = g.Cur != null ? g.Cur.Nx : -1;
            Check("순간이동 직후 99,99 → 안 배움", g.ToPixel(99, 99, false) == null && g.ToPixel(99, 99, false) == null && g.Cur != null && g.Cur.Nx == nx, g.Status);
            // 다시 켜도 기억
            PicGrid.ResetForTest();
            PicGrid g2 = PicGrid.For(p20, b);
            Check("다시 불러와도 기억", g2.Cur != null && g2.Cur.Nx == nx, g2.Status + " / " + File.ReadAllText(PicGrid.SeenPath).Trim());
        }
        // 제단: 다른 굴 좌표가 이미 잘못 기억돼 있어도, 새로 섞여 들어와도 그림 크기 그대로
        File.WriteAllText(PicGrid.SeenPath, "제단\\2굴.png|29|13\r\n제단\\5굴.png|29|37\r\n제단\\7굴.png|14|37\r\n", new System.Text.UTF8Encoding(true));
        PicGrid.ResetForTest();
        string[][] altar = { new[] { "1", "28", "32" }, new[] { "2", "26", "42" }, new[] { "3", "40", "28" }, new[] { "4", "26", "38" }, new[] { "5", "25", "38" },
                             new[] { "6", "42", "25" }, new[] { "7", "28", "32" }, new[] { "8", "28", "42" }, new[] { "9", "42", "35" } };
        foreach (string[] c in altar)
        {
            // 굴그림 폴더 이름까지 있어야 어느 사냥터인지 앎 (StagePics.Root 기준)
            string p = Path.Combine(StagePics.Root, "제단", c[0] + "굴.png");
            using (var b = new Bitmap(Path.Combine(pics, "제단", c[0] + "굴.png")))
            {
                PicGrid g = PicGrid.For(p, b);
                g.ToPixel(44, 13, true); g.ToPixel(45, 13, true); g.ToPixel(46, 13, true);
                Check("제단" + c[0] + " 다른 굴 좌표가 섞여도 " + c[1] + "×" + c[2], g.Cur != null && g.Cur.Nx == int.Parse(c[1]) && g.Cur.Ny == int.Parse(c[2]), g.Status);
                if (c[0] == "2")
                {
                    PointF? q = g.ToPixel(0, 30, true); // 왼쪽 출구 (파란 띠: 그림 x 54~63, y 306~405)
                    Check("제단2 왼쪽 출구 0,30 → 파란 띠 위", q.HasValue && q.Value.X > 54 && q.Value.X < 64 && q.Value.Y > 306 && q.Value.Y < 406, q.HasValue ? q.Value.ToString() : "null");
                }
            }
        }

        // 균열: 층별 칸 수 + 출구 칸이 그림의 파란 띠 위 (이웃 칸 = 띠 밖). 층,칸수,띠 안 칸,띠 밖 칸
        int[][] rift = {
            new[] { 1, 20, 20, 15, 0, 14, 0 }, new[] { 1, 20, 20, 18, 0, 19, 0 }, new[] { 2, 20, 20, 15, 3, 16, 3 }, new[] { 2, 20, 20, 14, 3, 13, 3 },
            new[] { 3, 20, 20, 19, 15, 19, 14 }, new[] { 4, 20, 20, 0, 18, 0, 19 }, new[] { 4, 20, 20, 17, 3, 18, 3 }, new[] { 10, 20, 20, 0, 8, 1, 8 },
            new[] { 13, 20, 20, 0, 2, 1, 2 }, new[] { 20, 20, 20, 19, 9, 18, 9 }, new[] { 24, 20, 20, 0, 3, 0, 4 }, new[] { 27, 20, 20, 0, 16, 1, 16 },
            new[] { 27, 20, 20, 19, 5, 19, 6 }, new[] { 28, 20, 20, 0, 18, 0, 19 }, new[] { 33, 20, 30, 15, 0, 14, 0 }, new[] { 33, 20, 30, 4, 29, 5, 29 },
            new[] { 34, 30, 20, 29, 4, 29, 5 }, new[] { 34, 30, 20, 1, 19, 0, 19 }, new[] { 35, 30, 30, 0, 28, 0, 29 }, new[] { 36, 30, 30, 29, 28, 29, 29 },
            new[] { 37, 30, 30, 0, 12, 1, 12 }, new[] { 37, 30, 30, 12, 9, 13, 9 }, new[] { 38, 30, 30, 15, 29, 14, 29 }, new[] { 39, 20, 20, 6, 19, 5, 19 },
            new[] { 40, 20, 20, 19, 6, 19, 7 },
        };
        File.WriteAllText(PicGrid.SeenPath, "균열\\2굴.jpg|97|130\r\n", new System.Text.UTF8Encoding(true));
        PicGrid.ResetForTest();
        foreach (int[] c in rift)
            using (var b = new Bitmap(Path.Combine(pics, "균열", c[0] + "굴.jpg")))
            {
                PicGrid g = PicGrid.For(Path.Combine(StagePics.Root, "균열", c[0] + "굴.jpg"), b);
                g.ToPixel(96, 130, true); g.ToPixel(97, 130, true);
                PointF? q = g.ToPixel(c[3], c[4], true), o = g.ToPixel(c[5], c[6], true);
                bool on = q.HasValue && Blue(b, q.Value), off = o.HasValue && !Blue(b, o.Value);
                Check("균열" + c[0] + " " + c[1] + "×" + c[2] + " 출구 " + c[3] + "," + c[4] + " / 옆 칸 " + c[5] + "," + c[6], g.Cur.Nx == c[1] && g.Cur.Ny == c[2] && on && off, g.Status + " 띠=" + on + " 옆=" + off);
            }
        for (int f = 1; f <= 40; f++)
            using (var b = new Bitmap(Path.Combine(pics, "균열", f + "굴.jpg")))
            {
                PicGrid g = PicGrid.For(Path.Combine(StagePics.Root, "균열", f + "굴.jpg"), b);
                bool big = f >= 33 && f <= 38;
                if (Math.Max(g.Cur.Nx, g.Cur.Ny) != (big ? 30 : 20)) Check("균열" + f + " 칸 수", false, g.Status);
            }

        // 용왕용마의침소: 게임 화면에서 본 웅덩이 자리가 그림의 웅덩이 위, 120 넘는 좌표도 점이 나옴
        using (var b = new Bitmap(Path.Combine(olds, "레이드", "용왕용마의침소.png")))
        {
            PicGrid g = PicGrid.For(Path.Combine(StagePics.Root, "레이드", "용왕용마의침소.png"), b);
            foreach (int[] c in new[] { new[] { 107, 30 }, new[] { 123, 23 }, new[] { 42, 34 } })
            {
                PointF? q = g.ToPixel(c[0], c[1], true);
                Color k = q.HasValue ? b.GetPixel((int)q.Value.X, (int)q.Value.Y) : Color.White;
                Check("용왕용마 " + c[0] + "," + c[1] + " → 웅덩이 위", q.HasValue && k.R < 130, g.Status + " " + q + " " + k);
            }
            Check("용왕용마 125,34 (게임에서 읽힌 좌표) → 점 나옴", g.ToPixel(125, 34, true).HasValue, g.Status);
        }

        // 새 그림: 이름에 적힌 칸 수 그대로, 그림 전체 = 맵, 172굴 모두 하나씩
        int sized = 0, wrong2 = 0, none2 = 0;
        foreach (WildMaps.Cave c in WildMaps.AllCaves())
        {
            string dir = Path.Combine(pics, c.Ground), f = WildMaps.SizedFile(dir, c.File);
            bool plain = File.Exists(Path.Combine(dir, c.File + ".jpg")) || File.Exists(Path.Combine(dir, c.File + ".png"));
            if ((f != null) == plain) { none2++; Console.WriteLine("  " + c.Ground + " " + c.File); }
            if (f == null) continue;
            sized++;
            using (var b = new Bitmap(f))
            {
                Size z = WildMaps.SizeInName(f); PicGrid g = PicGrid.For(Path.Combine(StagePics.Root, c.Ground, Path.GetFileName(f)), b);
                PointF? q = g.ToPixel(z.Width - 1, z.Height - 1, true);
                if (g.Cur.Nx != z.Width || g.Cur.Ny != z.Height || Math.Abs(g.Cur.Tx / g.Cur.Ty - 1) > 0.03 || !q.HasValue || Math.Abs(q.Value.X + g.Cur.Tx / 2 - b.Width) > 0.5 || g.ToPixel(z.Width, 0, true) != null) { wrong2++; Console.WriteLine("  " + f); }
            }
        }
        Check("172굴 모두 그림이 하나씩", none2 == 0, "새 그림 " + sized + "장");
        Check("새 그림 칸 수", sized == 113 && wrong2 == 0, "틀림 " + wrong2);

        // 모든 그림 분석 시간
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int n = 0, ok = 0;
        foreach (string f in Directory.GetFiles(pics, "*.*", SearchOption.AllDirectories)) if (WildMaps.SizeInName(f).IsEmpty)   // 칸 수가 이름에 있는 그림은 분석 안 함
           
            using (var b = new Bitmap(f)) { n++; if (PicGrid.Analyze(b).Cands.Count > 0) ok++; }
        Console.WriteLine("  그림 " + n + "장 중 칸 후보 찾음 " + ok + "장, 평균 " + (sw.ElapsedMilliseconds / Math.Max(1, n)) + "ms");
        Check("대부분 칸 후보 찾음", ok >= n - 3, ok + "/" + n);

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
