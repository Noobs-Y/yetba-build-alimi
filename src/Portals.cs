using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BuildAlimi
{
    // 맵 출입구: 맵 칸 좌표(양 끝 포함)와 가는 맵 이름
    class Portal
    {
        public string Name; public int X1, Y1, X2, Y2;
        public string Label;        // 그림에 적을 짧은 이름 ("11굴", "상점1")
        public int Stage = -1;      // 같은 사냥터의 굴이면 그 굴 코드
    }

    // ── 굴 그림 위 출입구 표시 ──
    //   한 줄: "흉노족\10굴<탭>흉노족9|0|43|0|48;흉노족11|20|0|29|0"  목록에 없는 맵은 "지도\용의다리_281"
    //   exe 안 portals.txt (모든 사용자) + 지도저장\포털.txt (받는 PC). 같은 맵이면 exe 쪽을 씀: 사이트에 빠진 출입구를 채워 두었음
    static class Portals
    {
        static Dictionary<string, List<Portal>> all;
        static readonly object gate = new object();
        static string FilePath { get { return Path.Combine(WildMaps.Dir, "지도저장\\포털.txt"); } }

        // 사냥터 폴더 이름 → 사이트·게임 맵 이름의 번호 앞부분
        static readonly Dictionary<string, string> heads = new Dictionary<string, string> { { "흉노족", "흉노족" }, { "북방", "북방대초원" }, { "난파선", "난파선" }, { "유적", "폭염도유적" }, { "화산굴", "폭염도화산굴" } };

        // 그림 파일 → 열쇠. 칸 수를 정확히 모르는 그림(사용자가 넣은 그림, 예전 그림)은 null
        public static string KeyOf(string path)
        {
            if (path == null) return null;
            string n = Path.GetFileNameWithoutExtension(path), g = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
            bool sized = !WildMaps.SizeInName(path).IsEmpty;
            if (!sized && g != "지도저장") return null;
            if (sized) n = n.Substring(0, n.LastIndexOf('_'));
            return (g == "지도저장" ? "지도" : g) + "\\" + n;
        }

        public static List<Portal> For(string path)
        {
            string k = KeyOf(path); List<Portal> l;
            if (k == null) return null;
            lock (gate) { Load(); return all.TryGetValue(k, out l) ? l : null; }
        }
        static List<Portal> Of(string ground, int stage)
        {
            List<Portal> l; if (ground == null || stage < 0 || StageCode.IsNamed(stage)) return null;
            lock (gate) { Load(); return all.TryGetValue(ground + "\\" + StageCode.Title(stage), out l) ? l : null; }
        }
        // 다음 번호 굴 (그런 굴이 없으면 -1)
        public static int After(string ground, int stage) { return Of(ground, stage) != null && Of(ground, stage + 1) != null ? stage + 1 : -1; }
        // target 굴로 가려면 지금 굴에서 어느 굴 출입구로 나가야 하는지. 바로 이어지지 않으면 거쳐 가는 굴 (화산굴 9 → 10 은 8굴)
        public static int Toward(string ground, int from, int target)
        {
            List<Portal> l = Of(ground, from);
            if (target < 0 || target == from || l == null) return -1;
            var first = new Dictionary<int, int>(); var q = new Queue<int>(); first[from] = -1; q.Enqueue(from);
            while (q.Count > 0)
            {
                int s = q.Dequeue(); if (s == target) return first[s];
                List<Portal> e = Of(ground, s); if (e == null) continue;
                foreach (Portal p in e) if (p.Stage >= 0 && !first.ContainsKey(p.Stage)) { first[p.Stage] = s == from ? p.Stage : first[s]; q.Enqueue(p.Stage); }
            }
            return -1;
        }
        public static bool Has(string key) { lock (gate) { Load(); return all.ContainsKey(key); } }
        public static bool NoBuiltin;   // 시험용
        public static void ResetForTest() { lock (gate) all = null; }

        static void Load()
        {
            if (all != null) return;
            all = new Dictionary<string, List<Portal>>(StringComparer.OrdinalIgnoreCase);
            try { if (WildMaps.On && File.Exists(FilePath)) ReadAll(File.ReadAllText(FilePath, Encoding.UTF8)); } catch { }
            if (!NoBuiltin) try { using (Stream s = typeof(Portals).Assembly.GetManifestResourceStream("portals.txt")) if (s != null) using (var r = new StreamReader(s, Encoding.UTF8)) ReadAll(r.ReadToEnd()); } catch { }
        }

        static void ReadAll(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                string[] p = line.TrimEnd('\r').Split('\t');
                if (p.Length != 2) continue;
                var l = new List<Portal>();
                foreach (string s in p[1].Split(';'))
                {
                    string[] v = s.Split('|'); int a, b, c, e;
                    if (v.Length == 5 && int.TryParse(v[1], out a) && int.TryParse(v[2], out b) && int.TryParse(v[3], out c) && int.TryParse(v[4], out e))
                        l.Add(Named(new Portal { Name = v[0], X1 = a, Y1 = b, X2 = c, Y2 = e }, p[0]));
                }
                all[p[0]] = l;
            }
        }

        // 짧은 이름과 굴 코드
        static Portal Named(Portal p, string key)
        {
            string g = key.Substring(0, Math.Max(0, key.IndexOf('\\'))), head; p.Label = p.Name;
            if (g == "지도") { p.Label = Short(p.Name, key.Substring(3)); return p; }
            if (!heads.TryGetValue(g, out head) || !p.Name.StartsWith(head) || p.Name.Length == head.Length) return p;
            string rest = p.Name.Substring(head.Length);
            Match m = Regex.Match(rest, @"^(?:(\d{1,2})-)?(\d{1,3})$");
            if (m.Success)
            {
                p.Stage = StageCode.Make(m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0, int.Parse(m.Groups[2].Value));
                p.Label = StageCode.Title(p.Stage);
            }
            else p.Label = rest;
            return p;
        }

        // 마을 이름표 줄이기: 부여범안성의 "범안대장간" → "대장간", 국내성의 "고구려흉가1" → "흉가1"
        static string Short(string name, string map)
        {
            int u = map.LastIndexOf((char)95); if (u > 0) map = map.Substring(0, u);
            string b = map.EndsWith("성") ? map.Substring(0, map.Length - 1) : map;
            foreach (string h in new[] { b, b.Length > 2 && b.StartsWith("부여") ? b.Substring(2) : b, b == "국내" ? "고구려" : b })
                if (name.StartsWith(h) && name.Length >= h.Length + 2 && !name.StartsWith(h + "성") && name[h.Length] != (char)45) return name.Substring(h.Length);
            return name;
        }

        // 맵 페이지: aria-label="포탈: 흉노족9 (0, 43–48)로 이동"
        public static List<Portal> Parse(string html)
        {
            var l = new List<Portal>(); var seen = new HashSet<string>();
            foreach (Match m in Regex.Matches(html, "\"포탈: ([^\"]+?) \\((\\d+)(?:[^\\d,\"]+(\\d+))?, ?(\\d+)(?:[^\\d,)\"]+(\\d+))?\\)로 이동\""))
            {
                if (!seen.Add(m.Value)) continue;
                int x = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[4].Value);
                l.Add(new Portal { Name = Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value), "[|;\\t\\r\\n]", " ").Trim(), X1 = x, Y1 = y,
                    X2 = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : x, Y2 = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) : y });
            }
            return l;
        }

        // 페이지에 적힌 포탈 수 ("포탈 <small>4<!-- -->곳"). 못 찾으면 -1
        public static int CountIn(string html)
        {
            Match m = Regex.Match(Regex.Replace(html, "<!--.*?-->", ""), "포탈\\s*<small>\\s*(\\d+)\\s*곳");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        public static void Save(string key, List<Portal> l)
        {
            var sb = new StringBuilder(key + "\t");
            for (int i = 0; i < l.Count; i++) sb.Append((i > 0 ? ";" : "") + l[i].Name + "|" + l[i].X1 + "|" + l[i].Y1 + "|" + l[i].X2 + "|" + l[i].Y2);
            lock (gate)
            {
                Load();
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.AppendAllText(FilePath, sb + "\r\n", new UTF8Encoding(false));
                foreach (Portal p in l) Named(p, key);
                all[key] = l;
            }
        }

        // 그림 위에 그리기. dst = 맵 전체가 그려진 자리, 빌드의 다음 굴로 가는 곳은 금색
        public static void Draw(Graphics g, Rectangle dst, Size tiles, List<Portal> l, int next, FontFamily ff)
        {
            float tx = dst.Width / (float)tiles.Width, ty = dst.Height / (float)tiles.Height;
            int min = Theme.S(4);
            var used = new List<RectangleF>(); var order = new List<Portal>(l);
            order.Sort(delegate(Portal a, Portal b) { return Rank(a, next).CompareTo(Rank(b, next)); });
            var box = new Dictionary<Portal, RectangleF>();
            foreach (Portal p in order)
            {
                float x = dst.X + p.X1 * tx, y = dst.Y + p.Y1 * ty, w = Math.Max(min, (p.X2 - p.X1 + 1) * tx), h = Math.Max(min, (p.Y2 - p.Y1 + 1) * ty);
                x = Math.Max(dst.X, Math.Min(x, dst.Right - w)); y = Math.Max(dst.Y, Math.Min(y, dst.Bottom - h));
                var r = new RectangleF(x, y, w, h); box[p] = r; used.Add(r);
                Color c = p.Stage >= 0 && p.Stage == next ? Color.FromArgb(255, 200, 60) : Color.FromArgb(125, 205, 255);
                using (var br = new SolidBrush(Color.FromArgb(235, c))) g.FillRectangle(br, r);
            }
            using (var f = new Font(ff, Theme.S(10), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
                foreach (Portal p in order)
                {
                    SizeF z = g.MeasureString(p.Label, f, 1000, sf);
                    float w = z.Width + Theme.S(6), h = z.Height + Theme.S(2), gap = Theme.S(2);
                    RectangleF r = box[p]; float cx = r.X + r.Width / 2 - w / 2, cy = r.Y + r.Height / 2 - h / 2;
                    var L = new PointF(r.X - gap - w, cy); var R = new PointF(r.Right + gap, cy); var U = new PointF(cx, r.Y - gap - h); var D = new PointF(cx, r.Bottom + gap);
                    PointF[] tries = r.X - dst.X < min ? new[] { R, U, D, L } : dst.Right - r.Right < min ? new[] { L, U, D, R } : r.Y - dst.Y < min ? new[] { D, R, L, U } : dst.Bottom - r.Bottom < min ? new[] { U, R, L, D } : new[] { D, U, R, L };
                    foreach (PointF q in tries)
                    {
                        var b = new RectangleF(Math.Max(dst.X, Math.Min(q.X, dst.Right - w)), Math.Max(dst.Y, Math.Min(q.Y, dst.Bottom - h)), w, h);
                        bool hit = false; foreach (RectangleF o in used) if (o.IntersectsWith(b)) { hit = true; break; }
                        if (hit) continue;      // 자리가 없으면 이름 없이 띠만
                        used.Add(b); bool nx = p.Stage >= 0 && p.Stage == next;
                        using (var br = new SolidBrush(Color.FromArgb(200, 12, 14, 26))) g.FillRectangle(br, b);
                        using (var br = new SolidBrush(nx ? Color.FromArgb(255, 215, 90) : Color.White)) g.DrawString(p.Label, f, br, b.X + Theme.S(3), b.Y + Theme.S(1), sf);
                        break;
                    }
                }
        }
        static int Rank(Portal p, int next) { return p.Stage >= 0 && p.Stage == next ? 0 : p.Stage >= 0 ? 1 : 2; }
    }

    // ── 이미 받은 그림들의 출입구 좌표 받기 (지도받기.txt PC에서 메뉴로 시작할 때만) ──
    static partial class WildMaps
    {
        static string PagesPath { get { return Path.Combine(Root, "굴페이지.txt"); } }   // "흉노족\10굴<탭>/maps/37610"
        static void NotePage(string key, string page) { try { File.AppendAllText(PagesPath, key + "\t" + page + "\r\n", new UTF8Encoding(false)); } catch { } }

        // 출입구를 아직 모르는 그림: 열쇠 → 페이지
        public static List<KeyValuePair<string, string>> NeedPortals()
        {
            var l = new List<KeyValuePair<string, string>>(); var seen = new HashSet<string>();
            try
            {
                if (File.Exists(PagesPath)) foreach (string line in File.ReadAllLines(PagesPath, Encoding.UTF8))
                { string[] p = line.Split('\t'); if (p.Length == 2 && Regex.IsMatch(p[1], @"^/maps/\d+$") && !Portals.Has(p[0]) && seen.Add(p[0])) l.Add(new KeyValuePair<string, string>(p[0], p[1])); }
            }
            catch { }
            lock (gate)
            {
                Ensure();
                foreach (Item it in items)
                {
                    string k = Portals.KeyOf(Path.Combine(Root, it.File));
                    if (k != null && Regex.IsMatch(it.Page, @"^/maps/\d+$") && !Portals.Has(k) && seen.Add(k)) l.Add(new KeyValuePair<string, string>(k, it.Page));
                }
            }
            return l;
        }

        // 페이지 글에서 출입구를 읽어 저장. 적힌 수와 다르면 저장 안 함 (false)
        static bool TakePortals(string key, string html)
        {
            List<Portal> l = Portals.Parse(html); int n = Portals.CountIn(html);
            if (n != l.Count) { Log("출입구 " + key + " → 읽은 수 " + l.Count + ", 적힌 수 " + n + " 이라 안 씀"); return false; }
            Portals.Save(key, l); return true;
        }

        public static bool StartPortals(Action done)
        {
            lock (gate)
            {
                if (!On || busy) return false;
                if (blocked) { CaveState = "사이트가 막아서 멈춰 있어요. 알리미를 다시 켠 뒤에 하세요"; return false; }
                busy = true; caveRun = true; caveStop = false;
            }
            new Thread(delegate()
            {
                int got = 0, bad = 0, row = 0; string end = null;
                try
                {
                    List<KeyValuePair<string, string>> need = NeedPortals();
                    foreach (KeyValuePair<string, string> p in need)
                    {
                        if (caveStop) { end = "멈췄어요. "; break; }
                        CaveState = "출입구 " + (got + bad + 1) + "/" + need.Count + "  " + p.Key + " 받는 중";
                        try { if (TakePortals(p.Key, Text(Base + p.Value))) got++; else bad++; row = 0; }
                        catch (WebException ex)
                        {
                            int code = CodeOf(ex); bad++; Log("출입구 " + p.Key + " → 접속 실패 " + (code > 0 ? code.ToString() : ex.Status.ToString()));
                            if (code == 401 || code == 403 || code == 429 || code == 503) { blocked = true; end = "사이트가 막아서 멈췄어요 (" + code + "). "; break; }
                            if (++row >= 3) { end = "접속이 잇달아 안 돼서 멈췄어요. "; break; }
                        }
                        if (got == 0 && bad >= 3) { end = "출입구를 못 읽어서 멈췄어요. "; break; }   // 페이지 모양이 다름 → 헛되이 계속 받지 않음
                    }
                    CaveState = (end ?? "다 받았어요. ") + "출입구를 새로 받은 맵 " + got + "/" + need.Count + "곳" + (bad > 0 ? ", 못 받음 " + bad + " (지도저장\\기록.txt)" : "");
                }
                catch (Exception ex) { CaveState = "멈춤: " + ex.Message; }
                Log("출입구 받기: " + CaveState);
                lock (gate) { busy = false; caveRun = false; }
                if (done != null) try { done(); } catch { }
            }) { IsBackground = true }.Start();
            return true;
        }
    }
}