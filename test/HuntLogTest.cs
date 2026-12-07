using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BuildAlimi;

// 굴별·바퀴별 기록과 통계 계산 테스트
class HuntLogTest
{
    static int fails = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static int Main()
    {
        DateTime t0 = new DateTime(2026, 12, 6, 20, 0, 0);
        Func<int, bool> valid = delegate(int s) { return s >= 2 && s <= 20; }; // 흉노족 2~20굴
        var s1 = new HuntSession();

        // 9굴에서 시작 (경험치는 아직 못 읽음)
        s1.Begin(t0, "흉노족-태성빌드", 2, 20, valid, 9, -1);
        s1.OnExp(1000);                                     // 시작값 늦게 읽힘
        s1.OnStage(t0.AddSeconds(60), 10, 1600);            // 9굴 1분 +600
        s1.OnStage(t0.AddSeconds(90), -1, 1600);            // 마을 등 (빌드에 없는 맵)
        s1.OnStage(t0.AddSeconds(100), 10, 1600);           // 다시 10굴
        s1.OnStage(t0.AddSeconds(160), 20, 2200);           // 10굴 +600 (총 90초)
        s1.OnStage(t0.AddSeconds(220), 2, 3000);            // 20 → 2 : 새 바퀴
        s1.OnStage(t0.AddSeconds(280), 3, 3500);
        s1.OnStage(t0.AddSeconds(300), 2, 3600);            // 3 → 2 (첫 굴로 돌아감) : 새 바퀴
        s1.OnStage(t0.AddSeconds(330), 9, 3900);
        s1.OnStage(t0.AddSeconds(340), 8, 3950);            // 9 → 8 (한 칸 뒤로) : 새 바퀴 아님
        s1.End(t0.AddSeconds(400), 4500);

        var st = s1.ByStage(t0.AddSeconds(400), 4500);
        StageStat s9 = Find(st, 9), s10 = Find(st, 10), sx = Find(st, -1);
        Check("9굴 2번, 획득 600+50", s9 != null && s9.Visits == 2 && s9.Gain == 650, s9 == null ? "" : s9.Visits + "번 " + s9.Gain);
        Check("10굴 2번 90초 +600", s10 != null && s10.Visits == 2 && (int)s10.Seconds == 90 && s10.Gain == 600, s10 == null ? "" : s10.Visits + "번 " + s10.Seconds + "초 " + s10.Gain);
        Check("이동·기타 10초", sx != null && (int)sx.Seconds == 10 && sx.Key == "이동·기타", sx == null ? "" : sx.Seconds + "초");
        Check("이동·기타는 맨 아래", st[st.Count - 1].Stage == -1, "");
        long sum = 0; foreach (StageStat x in st) sum += x.Gain;
        Check("굴별 합 = 전체 획득", sum == 3500, sum.ToString());

        var laps = s1.LapRows(t0.AddSeconds(400), 4500, true);
        Check("바퀴 3개", laps.Count == 3, laps.Count.ToString());
        Check("1바퀴: 9굴부터, 220초, +2000", laps[0].Seconds == 220 && laps[0].Gain == 2000 && laps[0].Note.Contains("9굴부터"), laps[0].Seconds + "초 " + laps[0].Gain + " " + laps[0].Note);
        Check("2바퀴: 80초, +600", laps[1].Seconds == 80 && laps[1].Gain == 600 && laps[1].Note == "", laps[1].Seconds + "초 " + laps[1].Gain);
        Check("3바퀴: 도는 중 종료", laps[2].Note.Contains("도는 중") && laps[2].Gain == 900, laps[2].Note + " " + laps[2].Gain);
        Check("완료 바퀴 2", s1.LapsDone == 2, s1.LapsDone.ToString());

        // 파일로 쓰고 다시 읽기
        string path = Path.Combine(Path.GetTempPath(), "사냥기록_test.txt");
        var sb = new StringBuilder();
        sb.AppendLine("2026-12-06 18:40:46 ~ 18:54:17 | 0:13:30 | 획득 215억 4033만 (21540331197) | 시간당 956억 3849만 | 시작 7359681815 → 종료 70008 | 중간에 줄어든 경험치 28899943004 보정");
        sb.AppendLine("2026-12-06 19:05:54 ~ 19:31:52 | 0:25:58 | 획득 61억 7957만 (6179578294) | 시간당 142억 7260만 | 시작 10948920044 → 종료 17128498338");
        sb.Append("2026-12-06 20:00:00 ~ 20:06:40 | 0:06:40 | 획득 3,500 (3500) | 시간당 - | 시작 1000 → 종료 4500 | 빌드 흉노족-태성빌드 | 바퀴 2\r\n");
        sb.Append(HuntFile.DetailLines(s1, t0.AddSeconds(400), 4500));
        sb.AppendLine("2026-11-20 10:00:00 ~ 11:00:00 | 1:00:00 | 획득 10억 (1000000000) | 시간당 10억 | 시작 1 → 종료 1000000001");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        Console.WriteLine(sb.ToString());

        List<HuntRecord> all = HuntFile.Load(path);
        Check("기록 4건 읽음", all.Count == 4, all.Count.ToString());
        Check("계산 오류 기록 표시", all[0].Broken, "");
        Check("정상 기록은 오류 아님", !all[1].Broken && !all[2].Broken, "");
        HuntRecord r = all[2];
        Check("빌드·바퀴 읽음", r.Build == "흉노족-태성빌드" && r.Laps == 2 && r.Ground == "흉노족", r.Build + " " + r.Laps);
        Check("굴별 줄 읽음", r.Stages.Count == st.Count && Find(r.Stages, 10).Gain == 600 && Find(r.Stages, 10).Visits == 2, r.Stages.Count + "줄");
        Check("바퀴 줄 읽음", r.LapList.Count == 3 && r.LapList[0].Gain == 2000 && r.LapList[2].Note.Contains("도는 중"), r.LapList.Count + "줄");

        // 예전 형식 최근 기록 읽기와 충돌 없는지 (굴/바퀴 줄은 날짜가 아니라 건너뜀)
        DateTime day = new DateTime(2026, 12, 6);
        PeriodStats today = PeriodStats.Compute(all, day, day.AddDays(1));
        Check("오늘: 오류 1건 빼고 2건", today.Count == 2 && today.Broken == 1, today.Count + "건, 오류 " + today.Broken);
        Check("오늘 총 획득", today.Gain == 6179578294 + 3500, today.Gain.ToString());
        Check("최고 시간당 = 5분 이상 중 최고", today.Best == all[1], today.Best != null ? today.Best.Start.ToString() : "없음");
        Check("굴 순위에 사냥터 이름", today.Stages.Count > 0 && today.Stages[0].Key.StartsWith("흉노족 "), today.Stages.Count > 0 ? today.Stages[0].Key : "");
        bool noMove = true; foreach (StageStat x in today.Stages) if (x.Stage < 0) noMove = false;
        Check("순위에 이동·기타 없음", noMove, "");
        PeriodStats week = PeriodStats.Compute(all, PeriodStats.WeekStart(day), PeriodStats.WeekStart(day).AddDays(7));
        Check("이번 주(월요일 시작) 2건", week.Count == 2, week.Count + "건, 주 시작 " + PeriodStats.WeekStart(day).ToString("MM-dd ddd"));
        PeriodStats total = PeriodStats.Compute(all, DateTime.MinValue, DateTime.MaxValue);
        Check("전체 3건", total.Count == 3, total.Count.ToString());

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }

    static StageStat Find(List<StageStat> list, int stage)
    {
        foreach (StageStat s in list) if (s.Stage == stage) return s;
        return null;
    }
}
