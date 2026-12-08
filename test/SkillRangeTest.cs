using System;
using System.Collections.Generic;
using System.Drawing;
using BuildAlimi;

// 스킬 범위 칸 계산 테스트
class SkillRangeTest
{
    static int fail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fail++; }

    static void Main()
    {
        SkillDef gb = SkillRange.Find("극백각"), sc = SkillRange.Find("쇄초각"), pc = SkillRange.Find("파천각");
        Check(gb != null && sc != null && pc != null, "스킬 3개 있음");

        List<Point> g = SkillRange.Offsets(gb);
        Check(g.Count == 36, "극백각 네 방향 36칸 (" + g.Count + ")");
        Check(g.Contains(new Point(1, 0)) && g.Contains(new Point(3, -2)) && g.Contains(new Point(-3, 2)) && g.Contains(new Point(2, -3)), "극백각 부채꼴 끝칸들");
        Check(!g.Contains(new Point(2, 2)) && !g.Contains(new Point(1, 1)), "극백각 빈 대각선");

        List<Point> s = SkillRange.Offsets(sc);
        Check(s.Count == 4 && s.Contains(new Point(4, 0)) && s.Contains(new Point(0, -4)), "쇄초각 상하좌우 4칸째");

        List<Point> p = SkillRange.Offsets(pc);
        Check(p.Count == 44, "파천각 십자 44칸 (" + p.Count + ")");
        Check(p.Contains(new Point(1, 1)) && p.Contains(new Point(4, -1)) && p.Contains(new Point(-1, -4)) && !p.Contains(new Point(2, 2)), "파천각 모양");

        bool noSelf = !g.Contains(Point.Empty) && !s.Contains(Point.Empty) && !p.Contains(Point.Empty);
        Check(noSelf, "내 칸은 칠하지 않음");
        Check(SkillRange.Radius() == 4, "가장 먼 칸 4");

        HashSet<string> on = SkillRange.Parse(" 파천각,없는스킬,극백각,파천각 ");
        Check(on.Count == 2 && on.Contains("파천각") && on.Contains("극백각"), "켠 스킬 읽기 (모르는 이름 버림)");
        Check(SkillRange.Join(on) == "극백각,파천각", "켠 스킬 저장 순서 고정");
        Check(SkillRange.Parse("").Count == 0 && SkillRange.Parse(null).Count == 0, "빈 설정");

        // 게임 창 크기 → 1920×1200 기준값 옮기기
        {
            double k, ox, oy;
            CamModel.View(new Rectangle(0, 0, 1920, 1200), out k, out ox, out oy);
            Check(Math.Abs(k - 1) < 1e-6 && Math.Abs(ox) < 1e-6 && Math.Abs(oy) < 1e-6, "1920×1200 전체창은 그대로");
            // 2560×1440 최대화 창 (안쪽 0,23 2560×1369) 스샷: 게임 그림판 x 228~2333, 흉노족1 (33,13) 캐릭 ≈ 1385, 655
            CamModel.View(new Rectangle(0, 23, 2560, 1369), out k, out ox, out oy);
            double left = ox + CamModel.Bar1920 * k, right = left + CamModel.GameW * k;
            Check(Math.Abs(left - 228) < 3 && Math.Abs(right - 2333) < 3, "2560 창 그림판 228~2333 (" + left.ToString("0") + "~" + right.ToString("0") + ")");
            double cx = ox + (787.5 + 5 * 52.3) * k, cy = oy + (471.6 + 2 * 52.3) * k; // 흉노족1 28→787.5 에서 5칸, 세로 가운데에서 2칸
            Check(Math.Abs(cx - 1385) < 15 && Math.Abs(cy - 680) < 20, "2560 창 캐릭 자리 (" + cx.ToString("0") + ", " + cy.ToString("0") + ")");
            Check(Math.Abs(CamModel.Step1920 * k - 60.6) < 0.2, "2560 창 땅 한 칸 60.6px (도삭산 바닥 체크무늬)");
        }

        // 사용자 화면 기준값: 내 칸 중심 (893.5, 448), 칸 간격 52.3 (땅 한 칸), 칸 그림 크기는 간격의 %
        foreach (double pct in new[] { 100.0, 80.0, 120.0 })
        {
            double size = 52.3 * pct / 100;
            Rectangle w = SkillRange.WindowFor(893.5, 448, 52.3, size, 4);
            RectangleF me = SkillRange.Cell(893.5, 448, 52.3, size, 0, 0, w.Location);
            Check(Math.Abs(w.X + me.X + me.Width / 2 - 893.5) < 0.01 && Math.Abs(w.Y + me.Y + me.Height / 2 - 448) < 0.01, "내 칸 중심이 화면 893.5,448 (" + pct + "%)");
            Check(Math.Abs(me.Width - size) < 0.01, "칸 그림 크기 = 간격의 " + pct + "%");
            RectangleF far = SkillRange.Cell(893.5, 448, 52.3, size, -4, 4, w.Location);
            Check(far.X >= 0 && far.Bottom <= w.Height, "가장 먼 칸도 창 안 (" + pct + "%)");
            RectangleF right4 = SkillRange.Cell(893.5, 448, 52.3, size, 4, 0, w.Location);
            Check(Math.Abs(right4.X - me.X - 4 * 52.3) < 0.01, "4칸 오른쪽 = 땅 4칸 (크기와 상관없음, " + pct + "%)");
        }

        // 좌표 → 화면 (스샷에서 잰 값, 한 칸 52.3px)
        Func<int, int, double> X = delegate(int i, int n) { return CamModel.Pos(i, n, CamModel.HalfX, 52.3, CamModel.V1920X, CamModel.Small1920X); };
        Func<int, int, double> Y = delegate(int i, int n) { return CamModel.Pos(i, n, CamModel.HalfY, 52.3, CamModel.V1920Y, CamModel.Small1920Y); };
        Check(Math.Abs(X(13, 40) - 735) < 1, "맵 가운데쪽이면 캐릭은 화면 가운데 (" + X(13, 40) + ")");
        Check(Math.Abs(X(34, 40) - 1106.5) < 8, "오른쪽 끝 가까이: 5-3 34칸 → 1106.5 (" + X(34, 40) + ")");
        Check(Math.Abs(X(28, 40) - 787.5) < 8 && Math.Abs(X(29, 40) - 839.5) < 8, "흉노족1 28·29칸 → 787.5·839.5");
        Check(Math.Abs(X(31, 40) - 945) < 8, "5-2 31칸 → 945 (" + X(31, 40) + ")");
        Check(Math.Abs(Y(36, 40) - 733.6) < 10, "아래 끝 가까이: 36칸 → 733.6 (" + Y(36, 40) + ")");
        Check(Math.Abs(Y(11, 40) - 471.6) < 3, "5-2 11칸 → 471.6 (" + Y(11, 40) + ")");
        Check(Math.Abs(X(8, 20) - 680) < 6, "흉노족4 (폭 20칸, 화면보다 좁음) 8칸 → 680 (" + X(8, 20) + ")");
        Check(Math.Abs(X(6, 10) - 840) < 5 && Math.Abs(Y(6, 10) - 577.1) < 6, "집안성우성황 10×10 (6,6) → 840·551 (" + X(6, 10) + ", " + Y(6, 10) + ")");
        Check(X(3, 0) == 735, "맵 크기 모르면 가운데");
        Console.WriteLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
    }
}
