using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace BuildAlimi
{
    // 굴 번호 코드: "흉노족2" → 2,  "흉노족5-2" → 5002 (앞번호 × 1000 + 굴 번호)
    // 이름 맵 (레이드처럼 굴 번호가 없는 맵): "해골왕의방=해골왕" → 코드 100000 + 순번
    public static class StageCode
    {
        public const int NamedBase = 100000;
        static readonly List<string> names = new List<string>();
        static readonly object nameLock = new object();

        public static bool IsNamed(int code) { return code >= NamedBase; }
        public static int NameCode(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return -1;
            lock (nameLock)
            {
                int i = names.IndexOf(name);
                if (i < 0) { names.Add(name); i = names.Count - 1; }
                return NamedBase + i;
            }
        }
        public static string NameOf(int code)
        {
            lock (nameLock) { int i = code - NamedBase; return i >= 0 && i < names.Count ? names[i] : ""; }
        }

        public static int Make(int floor, int x) { return x < 0 ? -1 : IsNamed(x) ? x : (floor > 0 ? floor * 1000 + x : x); }
        public static int Floor(int code) { return code >= 1000 && !IsNamed(code) ? code / 1000 : 0; }
        public static int X(int code) { return code < 0 || IsNamed(code) ? -1 : code % 1000; }
        public static string Label(int code) { return code < 0 ? "" : IsNamed(code) ? NameOf(code) : code >= 1000 ? (code / 1000) + "-" + (code % 1000) : code.ToString(); }
        // 화면에 보일 이름: "6굴", "5-19굴", 이름 맵은 이름 그대로
        public static string Title(int code) { return code < 0 ? "" : IsNamed(code) ? NameOf(code) : Label(code) + "굴"; }

        // 이름 맵 이름 → 끝 숫자(없으면 -1), 그 앞 글자 수
        public static void Split(string name, out int digits, out int chars)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"^(.*?)(\d{1,3})$");
            if (m.Success) { digits = int.Parse(m.Groups[2].Value); chars = m.Groups[1].Value.Length; }
            else { digits = -1; chars = (name ?? "").Length; }
        }
    }

    class BuildDef
    {
        public string Ground = "", Name = "", Glyph = "", Sub = "";
        // 키: 숫자만(2=) 이면 2,  앞번호까지(5-2=) 면 5002
        public readonly SortedDictionary<int, string> Steps = new SortedDictionary<int, string>();
        public Color A, B;
        // 5-2= 처럼 앞번호까지 적은 줄이 하나라도 있으면 앞번호까지 맞춰 봄.
        // 숫자만 적은 빌드(예전 방식)는 앞번호와 상관없이 굴 번호만 맞춤 (흉노족5-2, 흉노족2 둘 다 2)
        public bool Floored;

        public int Min { get { foreach (int k in Steps.Keys) return k; return 0; } }
        public int Max { get { int m = 0; foreach (int k in Steps.Keys) m = k; return m; } }
        public string FullName { get { return Ground + "-" + Name; } }

        // 맵 코드 → 이 빌드의 키
        public int KeyOf(int code) { return code < 0 ? -1 : Floored || StageCode.IsNamed(code) ? code : code % 1000; }
        public bool HasNamed { get { foreach (int k in Steps.Keys) if (StageCode.IsNamed(k)) return true; return false; } }
        // 이름 맵 중 지금 화면과 맞는 것: 끝 숫자가 같고(없으면 둘 다 없고) 글자 수가 가장 가까운 것 (1글자 차이까지, 동점이면 못 고름)
        public int MatchNamed(int digits, int chars)
        {
            int best = -1, bestDiff = 99; bool tie = false;
            foreach (int k in Steps.Keys)
            {
                if (!StageCode.IsNamed(k)) continue;
                int d, c;
                StageCode.Split(StageCode.NameOf(k), out d, out c);
                if (d != digits) continue;
                int diff = chars < 0 ? (d >= 0 ? 0 : 99) : Math.Abs(c - chars);
                if (diff > 1) continue;
                if (diff < bestDiff) { best = k; bestDiff = diff; tie = false; }
                else if (diff == bestDiff) tie = true;
            }
            return tie ? -1 : best;
        }
        public bool Has(int code) { return code >= 0 && Steps.ContainsKey(KeyOf(code)); }
        public string Get(int code) { string s; return code >= 0 && Steps.TryGetValue(KeyOf(code), out s) ? s : null; }
        // 굴 번호(뒤 숫자)만 보고 이 빌드에 있을 수 있는지 (글자 인식 단계용)
        public bool HasX(int x)
        {
            if (x < 0) return false;
            foreach (int k in Steps.Keys) if (!StageCode.IsNamed(k) && k % 1000 == x) return true;
            return false;
        }
        // 다음 굴 (맵 코드로). 숫자만 적은 빌드는 지금 앞번호를 그대로 붙임
        public int NextStage(int code)
        {
            if (code < 0) return -1;
            int k0 = KeyOf(code);
            foreach (int k in Steps.Keys) if (k > k0) return Floored || StageCode.IsNamed(k) ? k : StageCode.Make(StageCode.Floor(code), k);
            return -1;
        }
    }

    class GroundDef
    {
        public string Name = "";
        public readonly List<BuildDef> Builds = new List<BuildDef>();
        public BuildDef Find(string build)
        {
            foreach (BuildDef b in Builds) if (b.Name == build) return b;
            return null;
        }
    }

    // 빌드 목록은 exe 옆 "빌드목록.txt"에서 읽음 (없으면 기본값으로 생성)
    static class BuildData
    {
        public static readonly List<GroundDef> Grounds = new List<GroundDef>();
        public static string FilePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "빌드목록.txt"); } }
        public static string LoadError;
        public static DateTime LoadedStamp = DateTime.MinValue;

        static readonly int[][] Palette = {
            new int[] { 0x38D6FF, 0x8B5CF6 }, new int[] { 0xFF3D6E, 0xFFA03D }, new int[] { 0x3DDC97, 0x1FA2FF },
            new int[] { 0xF472B6, 0xA855F7 }, new int[] { 0xF7C948, 0xFF7A3D }, new int[] { 0x60A5FA, 0x22D3EE } };

        public const string DefaultText =
@"# ─────────────────────────────────────────────
#  옛바 빌드 알리미 - 빌드 목록
# ─────────────────────────────────────────────
#  [사냥터 / 빌드이름]  으로 시작하고, 아래에  굴번호=내용  을 적습니다.
#  굴번호 = 맵 이름의 x 값입니다.
#    ""흉노족5-2""          → 2  (n-x 형식이면 뒤의 숫자)
#    ""동부여비밀세작의집2"" → 2  (그 외에는 맨 끝 숫자)
#  앞번호까지 구분하려면  5-2=내용  처럼 적습니다.
#    5-2= 는 흉노족5-2 에만,  2= 는 흉노족2 에만 맞습니다.
#    (빌드에 5-2= 같은 줄이 하나도 없으면 2= 가 흉노족2·흉노족5-2 둘 다에 맞음)
#  아이콘=  (카드에 표시할 글자 1개, 생략 가능)
#  설명=    (카드에 표시할 설명, 생략 가능)
#  # 으로 시작하는 줄은 무시됩니다.
#  저장하면 프로그램에 자동으로 반영됩니다.
#
#  새 사냥터 예시:
#  [북방사냥터 / 태성빌드]
#  아이콘=太
#  1=지폭지술
#  2=마기+잡
# ─────────────────────────────────────────────

[흉노족 / 태성빌드]
아이콘=太
설명=분혼경천 빌드
2=(첫굴)지폭지술 / 마기+잡
3=마기+잡
4=마기+잡
5=폭류유성
6=력 분혼경천
7=력 잡
8=마기+잡
9=마기+잡
10=쉬는중
11=쉬는중
12=지폭지술
13=력 분혼경천
14=력 잡
15=폭류유성
16=마기+잡
17=마기+잡
18=력 분혼경천
19=력 잡
20=지폭지술

[흉노족 / 검성빌드]
아이콘=劍
설명=혈겁만파 · 포효검황 빌드
2=(첫굴)지폭지술 / 마기+잡
3=마기+잡
4=마기+잡
5=폭류유성
6=혈겁만파
7=력 포효검황
8=마기+잡
9=마기+잡
10=쉬는중
11=쉬는중
12=지폭지술
13=력 포효검황
14=력 잡
15=폭류유성
16=혈겁만파
17=마기+잡
18=마기+잡
19=력 포효검황
20=지폭지술
";

        // exe 안에 넣어둔 기본 빌드목록 (없으면 코드 안의 기본값)
        static string defaultCache;
        public static string Default
        {
            get
            {
                if (defaultCache != null) return defaultCache;
                try
                {
                    using (Stream s = typeof(BuildData).Assembly.GetManifestResourceStream("buildlist.txt"))
                        if (s != null)
                            using (var r = new StreamReader(s, Encoding.UTF8)) defaultCache = r.ReadToEnd();
                }
                catch { }
                if (string.IsNullOrEmpty(defaultCache)) defaultCache = DefaultText;
                return defaultCache;
            }
        }

        public static void EnsureFile()
        {
            try { if (!File.Exists(FilePath)) File.WriteAllText(FilePath, Default, new UTF8Encoding(true)); } catch { }
        }

        // 업데이트 직후: 새 기본 빌드 중 내 빌드목록.txt에 없는 것만 끝에 덧붙임 (있는 건 안 건드림)
        // 덧붙인 이름은 맨 끝 "# 업데이트로 추가된 빌드:" 줄에 남겨서, 지운 빌드가 다음 업데이트 때 다시 생기지 않게 함
        public const string AddedMark = "# 업데이트로 추가된 빌드:";

        static string Key(string header)
        {
            return header.Trim().TrimStart('[').TrimEnd(']').Replace(" ", "").Replace("\t", "");
        }

        public static List<string> AddMissingDefaults() { return AddMissingDefaults(FilePath, Default); }

        public static List<string> AddMissingDefaults(string path, string defaults)
        {
            var added = new List<string>();
            try
            {
                if (!File.Exists(path)) return added; // 처음 실행이면 기본값 통째로 만들어짐
                byte[] raw = File.ReadAllBytes(path);
                string text = new UTF8Encoding(false, false).GetString(raw);
                if (text.IndexOf('�') >= 0) text = Encoding.GetEncoding(949).GetString(raw);
                if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);

                var have = new HashSet<string>();
                foreach (string l0 in text.Replace("\r", "").Split('\n'))
                {
                    string l = l0.Trim();
                    if (l.StartsWith("[") && l.EndsWith("]")) have.Add(Key(l));
                    else if (l.StartsWith(AddedMark))
                    {
                        string rest = l.Substring(AddedMark.Length);
                        int paren = rest.IndexOf('(');
                        if (paren >= 0) rest = rest.Substring(0, paren); // "(지워도 다시 안 생겨요)" 빼기
                        foreach (string n in rest.Split(',')) if (n.Trim().Length > 0) have.Add(Key(n));
                    }
                }

                // 기본 빌드목록을 [ ] 단위로 자름
                var sb = new StringBuilder();
                var names = new List<string>();
                StringBuilder cur = null; string curKey = null, curName = null;
                Action flush = delegate
                {
                    if (cur != null && !have.Contains(curKey))
                    {
                        sb.Append("\r\n").Append(cur.ToString().TrimEnd()).Append("\r\n");
                        names.Add(curName); added.Add(curName);
                    }
                };
                foreach (string l0 in defaults.Replace("\r", "").Split('\n'))
                {
                    string l = l0.Trim();
                    if (l.StartsWith("[") && l.EndsWith("]"))
                    {
                        flush();
                        cur = new StringBuilder(); curKey = Key(l); curName = l.Trim('[', ']').Trim();
                    }
                    if (cur != null) cur.Append(l0).Append("\r\n");
                }
                flush();
                if (added.Count == 0) return added;

                sb.Append("\r\n").Append(AddedMark).Append(" ").Append(string.Join(", ", names.ToArray())).Append("  (지워도 다시 안 생겨요)\r\n");
                string outText = text.TrimEnd() + "\r\n" + sb.ToString();
                File.WriteAllText(path, outText, new UTF8Encoding(true));
            }
            catch { added.Clear(); }
            return added;
        }

        public static DateTime Stamp()
        {
            try { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        public static void Load()
        {
            EnsureFile();
            LoadError = null;
            string text = null;
            try
            {
                byte[] raw = File.ReadAllBytes(FilePath);
                text = new UTF8Encoding(false, false).GetString(raw);
                if (text.IndexOf('�') >= 0) text = Encoding.GetEncoding(949).GetString(raw); // ANSI(한글) 저장 대응
                if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            }
            catch (Exception ex) { LoadError = "빌드목록.txt를 읽을 수 없음: " + ex.Message; }

            List<GroundDef> parsed = text != null ? Parse(text) : null;
            if (parsed == null || parsed.Count == 0)
            {
                if (LoadError == null) LoadError = "빌드목록.txt에 빌드가 없어 기본값을 사용합니다.";
                parsed = Parse(Default);
            }
            Grounds.Clear();
            Grounds.AddRange(parsed);
            LoadedStamp = Stamp();
        }

        static List<GroundDef> Parse(string text)
        {
            var list = new List<GroundDef>();
            BuildDef cur = null;
            foreach (string line0 in text.Replace("\r", "").Split('\n'))
            {
                string line = line0.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string head = line.Substring(1, line.Length - 2).Trim();
                    int sep = head.IndexOf('/');
                    if (sep < 0) sep = head.IndexOf('-');
                    string g = sep >= 0 ? head.Substring(0, sep).Trim() : "기본";
                    string b = sep >= 0 ? head.Substring(sep + 1).Trim() : head;
                    if (g.Length == 0) g = "기본";
                    if (b.Length == 0) b = "빌드";
                    GroundDef gd = null;
                    foreach (GroundDef x in list) if (x.Name == g) gd = x;
                    if (gd == null) { gd = new GroundDef { Name = g }; list.Add(gd); }
                    cur = gd.Find(b);
                    if (cur == null)
                    {
                        cur = new BuildDef { Ground = g, Name = b };
                        int[] pal = Palette[gd.Builds.Count % Palette.Length];
                        cur.A = Theme.Hex(pal[0]); cur.B = Theme.Hex(pal[1]);
                        gd.Builds.Add(cur);
                    }
                    continue;
                }
                if (cur == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), val = line.Substring(eq + 1).Trim();
                int stage;
                System.Text.RegularExpressions.Match fm;
                if (int.TryParse(key, out stage)) { if (stage >= 0 && stage < 1000) cur.Steps[stage] = val; }
                else if ((fm = System.Text.RegularExpressions.Regex.Match(key, @"^(\d{1,2})\s*-\s*(\d{1,3})$")).Success && int.Parse(fm.Groups[1].Value) > 0)
                {
                    cur.Steps[StageCode.Make(int.Parse(fm.Groups[1].Value), int.Parse(fm.Groups[2].Value))] = val;
                    cur.Floored = true;
                }
                else if (key == "아이콘") cur.Glyph = val.Length > 2 ? val.Substring(0, 2) : val;
                else if (key == "설명") cur.Sub = val;
                else if (key.Length >= 2 && System.Text.RegularExpressions.Regex.IsMatch(key, @"^[가-힣]")) cur.Steps[StageCode.NameCode(key.Replace(" ", ""))] = val; // 이름 맵 (레이드)
            }
            // 빈 빌드 / 빈 사냥터 제거, 아이콘 기본값
            for (int i = list.Count - 1; i >= 0; i--)
            {
                list[i].Builds.RemoveAll(delegate(BuildDef b) { return b.Steps.Count == 0; });
                foreach (BuildDef b in list[i].Builds) if (b.Glyph.Length == 0) b.Glyph = b.Name.Substring(0, 1);
                if (list[i].Builds.Count == 0) list.RemoveAt(i);
            }
            return list;
        }

        public static GroundDef FindGround(string name)
        {
            foreach (GroundDef g in Grounds) if (g.Name == name) return g;
            return null;
        }
    }
}
