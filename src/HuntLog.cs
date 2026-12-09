using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BuildAlimi
{
    // 굴에 머문 한 구간
    public class StageSeg
    {
        public int Stage = -1;              // -1 = 빌드에 없는 맵 (이동·마을 등)
        public DateTime Start, End;
        public long ExpStart = -1, ExpEnd = -1;
        public bool Open = true;
    }

    // 한 바퀴 (빌드 첫 굴 → 마지막 굴)
    public class LapInfo
    {
        public int No;
        public DateTime Start, End;
        public long ExpStart = -1, ExpEnd = -1;
        public bool FromMiddle;   // 사냥을 중간 굴에서 시작함
        public bool Done;         // 다음 바퀴로 넘어가서 끝난 바퀴
        public int FirstStage = -1, LastStage = -1;
    }

    // 굴별 합계
    public class StageStat
    {
        public string Key = "";   // 표시 이름 (예: 9굴, 흉노족 9굴, 이동·기타)
        public int Stage = -1;
        public int Visits;
        public double Seconds;
        public long Gain;
        public long PerHour { get { return Seconds >= 10 ? (long)(Gain / (Seconds / 3600.0)) : -1; } }
    }

    public class LapRow
    {
        public int No;
        public double Seconds;
        public long Gain;
        public string Note = "";
        public long PerHour { get { return Seconds >= 10 ? (long)(Gain / (Seconds / 3600.0)) : -1; } }
    }

    // ── 사냥 한 번 동안의 굴별·바퀴별 기록 ──
    // 굴 번호는 빌드 알림이 쓰는 값(화면에 표시 중인 굴)을 그대로 받음
    // 바퀴: 굴 번호가 크게 되돌아가면(마지막 굴 → 첫 굴) 새 바퀴
    public class HuntSession
    {
        public string Build = "";
        public int Min = -1, Max = -1;
        public readonly List<StageSeg> Segs = new List<StageSeg>();
        public readonly List<LapInfo> Laps = new List<LapInfo>();
        Func<int, bool> valid = delegate(int s) { return s >= 0; };
        int lastValid = -1;

        public bool Active { get { return Segs.Count > 0; } }
        public StageSeg Current { get { return Segs.Count > 0 ? Segs[Segs.Count - 1] : null; } }
        public LapInfo CurrentLap { get { return Laps.Count > 0 ? Laps[Laps.Count - 1] : null; } }

        public static long Gain(long a, long b) { return a >= 0 && b >= 0 ? Math.Max(0, b - a) : 0; }

        public void Begin(DateTime now, string build, int min, int max, Func<int, bool> isValid, int stage, long exp)
        {
            Segs.Clear(); Laps.Clear();
            Build = build ?? ""; Min = min; Max = max;
            valid = isValid ?? delegate(int s) { return s >= 0; };
            int s0 = valid(stage) ? stage : -1;
            Segs.Add(new StageSeg { Stage = s0, Start = now, ExpStart = exp });
            lastValid = -1;
            if (s0 >= 0) { StartLap(now, s0, exp, Rel(s0) != Min); lastValid = s0; }
        }

        // 빌드 키와 비교할 값: 숫자만 적은 빌드(2~20)는 앞번호를 떼고 비교 (5-2 → 2)
        int Rel(int code) { return Max < 1000 ? StageCode.X(code) : code; }

        void StartLap(DateTime now, int stage, long exp, bool fromMiddle)
        {
            Laps.Add(new LapInfo { No = Laps.Count + 1, Start = now, ExpStart = exp, FromMiddle = fromMiddle, FirstStage = stage, LastStage = stage });
        }

        // 마지막 굴 쪽에서 첫 굴 쪽으로 크게 돌아가면 새 바퀴
        public bool IsWrap(int from, int to)
        {
            from = Rel(from); to = Rel(to);
            if (to >= from) return false;
            if (to == Min) return true;
            return Max > Min && from - to > (Max - Min) / 2;
        }

        // 표시 중인 굴이 바뀜
        public void OnStage(DateTime now, int stage, long exp)
        {
            if (Segs.Count == 0) return;
            int s = valid(stage) ? stage : -1;
            StageSeg cur = Current;
            if (cur.Stage == s) return;
            cur.End = now; cur.ExpEnd = exp; cur.Open = false;
            Segs.Add(new StageSeg { Stage = s, Start = now, ExpStart = exp });
            if (s < 0) return;
            if (Laps.Count == 0) StartLap(now, s, exp, Rel(s) != Min);
            else if (lastValid >= 0 && IsWrap(lastValid, s))
            {
                LapInfo l = CurrentLap;
                l.End = now; l.ExpEnd = exp; l.Done = true;
                StartLap(now, s, exp, false);
            }
            CurrentLap.LastStage = s;
            lastValid = s;
        }

        // 시작 경험치를 늦게 읽었을 때 비어 있는 값 채우기
        public void OnExp(long exp)
        {
            if (exp < 0) return;
            foreach (StageSeg g in Segs) { if (g.ExpStart < 0) g.ExpStart = exp; if (!g.Open && g.ExpEnd < 0) g.ExpEnd = exp; }
            foreach (LapInfo l in Laps) { if (l.ExpStart < 0) l.ExpStart = exp; if (l.Done && l.ExpEnd < 0) l.ExpEnd = exp; }
        }

        public void End(DateTime now, long exp)
        {
            StageSeg cur = Current;
            if (cur != null && cur.Open) { cur.End = now; cur.ExpEnd = exp; cur.Open = false; }
            LapInfo l = CurrentLap;
            if (l != null && !l.Done) { l.End = now; l.ExpEnd = exp; }
        }

        public static string StageName(int stage) { return stage >= 0 ? StageCode.Title(stage) : "이동·기타"; }

        // "9굴" → 9,  "5-9굴" → 5009,  그 외 -1
        public static int ParseStageName(string s)
        {
            Match m = Regex.Match(s ?? "", @"^(?:(\d{1,2})-)?(\d{1,3})굴$");
            if (!m.Success) return Regex.IsMatch(s ?? "", @"^[가-힣]") && s != "이동·기타" ? StageCode.NameCode(s) : -1; // 이름 맵 (레이드)
            return StageCode.Make(m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0, int.Parse(m.Groups[2].Value));
        }

        // 굴별 합계 (진행 중인 구간은 now·curExp 기준)
        public List<StageStat> ByStage(DateTime now, long curExp)
        {
            var map = new Dictionary<int, StageStat>();
            foreach (StageSeg g in Segs)
            {
                StageStat st;
                if (!map.TryGetValue(g.Stage, out st)) { st = new StageStat { Stage = g.Stage, Key = StageName(g.Stage) }; map[g.Stage] = st; }
                st.Visits++;
                DateTime e = g.Open ? now : g.End;
                st.Seconds += Math.Max(0, (e - g.Start).TotalSeconds);
                st.Gain += Gain(g.ExpStart, g.Open ? curExp : g.ExpEnd);
            }
            var list = new List<StageStat>(map.Values);
            list.Sort(delegate(StageStat a, StageStat b)
            {
                if ((a.Stage < 0) != (b.Stage < 0)) return a.Stage < 0 ? 1 : -1; // 이동·기타는 맨 아래
                return a.Stage.CompareTo(b.Stage);
            });
            return list;
        }

        public List<LapRow> LapRows(DateTime now, long curExp, bool finished)
        {
            var list = new List<LapRow>();
            foreach (LapInfo l in Laps)
            {
                bool open = !l.Done && !finished;
                DateTime e = open ? now : l.End;
                var r = new LapRow { No = l.No, Seconds = Math.Max(0, (e - l.Start).TotalSeconds), Gain = Gain(l.ExpStart, open ? curExp : l.ExpEnd) };
                var notes = new List<string>();
                if (l.FromMiddle) notes.Add(StageCode.Title(l.FirstStage) + "부터");
                if (!l.Done) notes.Add(finished ? "도는 중 종료" : "진행 중");
                r.Note = string.Join(" · ", notes.ToArray());
                list.Add(r);
            }
            return list;
        }

        public int LapsDone { get { int n = 0; foreach (LapInfo l in Laps) if (l.Done) n++; return n; } }
    }

    // ── 사냥기록.txt 한 건 ──
    public class HuntRecord
    {
        public DateTime Start, End;
        public double Seconds;
        public long Gain;
        public long ExpStart = -1, ExpEnd = -1;
        public string Build = "";
        public int Laps = -1;
        public bool Broken;   // 예전 버전 계산 오류 기록 (획득 ≠ 종료 − 시작)
        public readonly List<StageStat> Stages = new List<StageStat>();
        public readonly List<LapRow> LapList = new List<LapRow>();
        public long PerHour { get { return Seconds >= 10 ? (long)(Gain / (Seconds / 3600.0)) : -1; } }
        public string Ground { get { int i = Build.IndexOf('-'); return i > 0 ? Build.Substring(0, i) : Build; } }
    }

    public static class HuntFile
    {
        public static string Dur(double sec)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Max(0, sec));
            return (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        static string Rate(long ph) { return ph >= 0 ? ExpOcr.Korean(ph) : "-"; }

        // 굴별·바퀴별 줄 (본 줄 아래에 들여쓰기로 붙음)
        public static string DetailLines(HuntSession s, DateTime now, long endExp)
        {
            var sb = new StringBuilder();
            if (s == null || !s.Active) return "";
            foreach (StageStat st in s.ByStage(now, endExp))
                sb.Append("    굴 | " + st.Key + " | " + st.Visits + "번 | " + Dur(st.Seconds) + " | 획득 " + ExpOcr.Korean(st.Gain) + " (" + st.Gain + ") | 시간당 " + Rate(st.PerHour) + "\r\n");
            foreach (LapRow r in s.LapRows(now, endExp, true))
                sb.Append("    바퀴 | " + r.No + "바퀴 | " + Dur(r.Seconds) + " | 획득 " + ExpOcr.Korean(r.Gain) + " (" + r.Gain + ") | 시간당 " + Rate(r.PerHour) + (r.Note.Length > 0 ? " | " + r.Note : "") + "\r\n");
            return sb.ToString();
        }

        static readonly Regex rxNum = new Regex(@"\((\d+)\)");

        static double ParseDur(string s)
        {
            string[] p = s.Trim().Split(':');
            if (p.Length != 3) return 0;
            int h, m, sec;
            if (!int.TryParse(p[0], out h) || !int.TryParse(p[1], out m) || !int.TryParse(p[2], out sec)) return 0;
            return h * 3600 + m * 60 + sec;
        }

        static long ParseGain(string s)
        {
            Match m = rxNum.Match(s);
            long v;
            return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : -1;
        }

        public static List<HuntRecord> Load(string path)
        {
            var list = new List<HuntRecord>();
            try
            {
                if (!File.Exists(path)) return list;
                HuntRecord cur = null;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.TrimEnd();
                    if (line.Length == 0) continue;
                    string[] p = line.Split('|');
                    for (int i = 0; i < p.Length; i++) p[i] = p[i].Trim();
                    if (char.IsWhiteSpace(line[0]))
                    {
                        if (cur == null || p.Length < 4) continue;
                        if (p[0] == "굴" && p.Length >= 5)
                        {
                            int stage = HuntSession.ParseStageName(p[1]);
                            int visits; int.TryParse(p[2].Replace("번", ""), out visits);
                            cur.Stages.Add(new StageStat { Key = p[1], Stage = stage, Visits = visits, Seconds = ParseDur(p[3]), Gain = Math.Max(0, ParseGain(p[4])) });
                        }
                        else if (p[0] == "바퀴")
                        {
                            int no; int.TryParse(p[1].Replace("바퀴", ""), out no);
                            cur.LapList.Add(new LapRow { No = no, Seconds = ParseDur(p[2]), Gain = Math.Max(0, ParseGain(p[3])), Note = p.Length >= 6 ? p[5] : "" });
                        }
                        continue;
                    }
                    cur = null;
                    if (p.Length < 3 || p[0].Length < 19) continue;
                    DateTime st;
                    if (!DateTime.TryParseExact(p[0].Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out st)) continue;
                    var r = new HuntRecord { Start = st, Seconds = ParseDur(p[1]), Gain = Math.Max(0, ParseGain(p[2])) };
                    r.End = st.AddSeconds(r.Seconds);
                    for (int i = 3; i < p.Length; i++)
                    {
                        if (p[i].StartsWith("빌드 ")) r.Build = p[i].Substring(3).Trim();
                        else if (p[i].StartsWith("바퀴 ")) int.TryParse(p[i].Substring(3).Trim(), out r.Laps);
                        else if (p[i].StartsWith("시작 "))
                        {
                            Match m = Regex.Match(p[i], @"시작\s+(-?\d+)\s*→\s*종료\s+(-?\d+)");
                            if (m.Success) { long.TryParse(m.Groups[1].Value, out r.ExpStart); long.TryParse(m.Groups[2].Value, out r.ExpEnd); }
                        }
                    }
                    // 예전 버전(판매 보정) 계산 오류: 획득이 종료−시작과 크게 다름
                    if (r.ExpStart >= 0 && r.ExpEnd >= 0 && Math.Abs((r.ExpEnd - r.ExpStart) - r.Gain) > 1000) r.Broken = true;
                    list.Add(r);
                    cur = r;
                }
            }
            catch { }
            return list;
        }
    }

    // ── 기간별 통계 ──
    public class PeriodStats
    {
        public int Count, Broken;
        public double Seconds;
        public long Gain;
        public long BestPerHour = -1;
        public HuntRecord Best;
        public readonly List<HuntRecord> Records = new List<HuntRecord>();
        public readonly List<StageStat> Stages = new List<StageStat>();
        public long AvgPerHour { get { return Seconds >= 10 ? (long)(Gain / (Seconds / 3600.0)) : -1; } }
        public const double MinBestSeconds = 300; // 최고 기록은 5분 이상 사냥만

        public static PeriodStats Compute(List<HuntRecord> all, DateTime from, DateTime to)
        {
            var ps = new PeriodStats();
            var map = new Dictionary<string, StageStat>();
            foreach (HuntRecord r in all)
            {
                if (r.Start < from || r.Start >= to) continue;
                if (r.Broken) { ps.Broken++; continue; }
                ps.Records.Add(r);
                ps.Count++; ps.Seconds += r.Seconds; ps.Gain += r.Gain;
                if (r.Seconds >= MinBestSeconds && r.PerHour > ps.BestPerHour) { ps.BestPerHour = r.PerHour; ps.Best = r; }
                foreach (StageStat s in r.Stages)
                {
                    if (s.Stage < 0) continue; // 이동·기타는 순위에서 뺌
                    string key = (r.Ground.Length > 0 ? r.Ground + " " : "") + s.Key;
                    StageStat a;
                    if (!map.TryGetValue(key, out a)) { a = new StageStat { Key = key, Stage = s.Stage }; map[key] = a; }
                    a.Visits += s.Visits; a.Seconds += s.Seconds; a.Gain += s.Gain;
                }
            }
            ps.Records.Sort(delegate(HuntRecord a, HuntRecord b) { return b.Start.CompareTo(a.Start); });
            ps.Stages.AddRange(map.Values);
            // 시간당 경험치 높은 순 (30초 미만 머문 굴은 아래로)
            ps.Stages.Sort(delegate(StageStat a, StageStat b)
            {
                bool sa = a.Seconds >= 30, sb = b.Seconds >= 30;
                if (sa != sb) return sa ? -1 : 1;
                return b.PerHour.CompareTo(a.PerHour);
            });
            return ps;
        }

        public static DateTime WeekStart(DateTime d)
        {
            int diff = ((int)d.DayOfWeek + 6) % 7; // 월요일 시작
            return d.Date.AddDays(-diff);
        }
    }
}
