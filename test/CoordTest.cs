using System;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 내 위치 표시 테스트: 프로필 창 좌표 읽기 + 굴 그림 칸 계산
// 사용법: CoordTest.exe <test\samples 폴더> <굴그림 폴더>
class CoordTest
{
    static int fails = 0;

    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static int Main(string[] args)
    {
        string samples = args[0], pics = args[1];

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
            using (var b = new Bitmap(Path.Combine(pics, c[0])))
            {
                PicGrid g = PicGrid.For(Path.Combine(pics, c[0]), b);
                Check(c[0] + " 첫 후보 " + c[1] + "×" + c[2], g.Cur != null && g.Cur.Nx == int.Parse(c[1]) && g.Cur.Ny == int.Parse(c[2]), g.Status);
            }
        string p16 = Path.Combine(pics, "흉노족", "16굴.jpg");
        using (var b = new Bitmap(p16))
        {
            PicGrid g = PicGrid.For(p16, b);
            Check("16굴 맵 범위 찾음", g.Map.Width > 560 && g.Map.Height > 560, g.Map.ToString());
            PointF? a = g.ToPixel(20, 20, true);
            Check("좌표 20,20 → 그림 가운데쯤", a.HasValue && Math.Abs(a.Value.X - 308) < 15 && Math.Abs(a.Value.Y - 308) < 15, a.HasValue ? a.Value.ToString() : "null");
        }
        // 20굴: 처음엔 20×20, 20을 넘는 좌표가 두 번 연속 읽히면 더 촘촘한 후보로 바꿈
        string p20 = Path.Combine(pics, "흉노족", "20굴.jpg");
        using (var b = new Bitmap(p20))
        {
            PicGrid g = PicGrid.For(p20, b);
            Check("25,10 첫 번째 → 보류", g.ToPixel(25, 10, true) == null, g.Status);
            Check("25,10 같은 좌표 두 번째 → 아직 보류 (굴 바뀐 직후 남은 좌표일 수 있음)", g.ToPixel(25, 10, true) == null && g.Cur != null && g.Cur.Nx == 20, g.Status);
            PointF? c = g.ToPixel(26, 10, true);
            Check("26,10 걸어서 움직임 → 더 큰 맵", g.Cur != null && g.Cur.Nx > 26 && c.HasValue, g.Status);
            int nx = g.Cur != null ? g.Cur.Nx : -1;
            Check("순간이동 직후 99,99 → 안 배움", g.ToPixel(99, 99, false) == null && g.ToPixel(99, 99, false) == null && g.Cur != null && g.Cur.Nx == nx, g.Status);
            // 다시 켜도 기억
            PicGrid.ResetForTest();
            PicGrid g2 = PicGrid.For(p20, b);
            Check("다시 불러와도 기억", g2.Cur != null && g2.Cur.Nx == nx, g2.Status + " / " + File.ReadAllText(PicGrid.SeenPath).Trim());
        }
        // 모든 그림 분석 시간
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int n = 0, ok = 0;
        foreach (string f in Directory.GetFiles(pics, "*.*", SearchOption.AllDirectories))
            using (var b = new Bitmap(f)) { n++; if (PicGrid.Analyze(b).Cands.Count > 0) ok++; }
        Console.WriteLine("  그림 " + n + "장 중 칸 후보 찾음 " + ok + "장, 평균 " + (sw.ElapsedMilliseconds / Math.Max(1, n)) + "ms");
        Check("대부분 칸 후보 찾음", ok >= n - 3, ok + "/" + n);

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
