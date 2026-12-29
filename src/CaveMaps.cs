using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace BuildAlimi
{
    // ── 빌드 목록 사냥터의 굴 그림을 한 번에 받기 (옛바도구 캡처 그림을 바꾸려고, 2026-12-29 사용자 결정) ──
    //   지도받기.txt 가 있는 PC에서 [굴 그림 ▾] 메뉴로 직접 시작할 때만. 한 장씩 천천히(요청 사이 쉼), 이미 받은 굴은 건너뜀
    //   저장: 지도저장\굴\사냥터\10굴_50x50.png (이름 끝 = 맵 칸 수, 그림 전체 = 맵 전체). StagePics.Find 가 예전 그림보다 먼저 씀
    //   막히면(401·403·429·503) 멈추고 피해 가지 않음
    // ── 예전에 나눠 준 굴 그림(옛바도구 캡처) 지우기 ──
    //   새 그림(10굴_50x50.jpg)이 있고, 파일 내용이 우리가 나눠 준 것과 똑같을 때만. 사용자가 바꾸거나 넣은 그림은 남김
    //   oldpics.txt = "흉노족\10굴.jpg|SHA256 앞 16글자"
    static class OldPics
    {
        public static int Clean(string root)
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(root)) return 0;
                using (Stream s = typeof(OldPics).Assembly.GetManifestResourceStream("oldpics.txt"))
                {
                    if (s == null) return 0;
                    using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    {
                        string line;
                        while ((line = r.ReadLine()) != null)
                        {
                            string[] p = line.Split((char)124);
                            if (p.Length != 2) continue;
                            string f = Path.Combine(root, p[0]);
                            if (!File.Exists(f) || WildMaps.SizedFile(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f)) == null) continue;
                            try
                            {
                                string h = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(f))).Replace("-", "");
                                if (h.StartsWith(p[1])) { File.Delete(f); n++; }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            return n;
        }
    }

    static partial class WildMaps
    {
        public class Cave { public string Ground, File; public string[] Names; }
        public static string CaveRoot { get { return Path.Combine(Root, "굴"); } }
        public static string CaveState = "";
        static volatile bool caveStop, caveRun;
        public static bool CaveRunning { get { return caveRun; } }
        public static void StopCaves() { caveStop = true; }

        static void Add(List<Cave> l, string ground, int from, int to, params string[] forms)
        {
            for (int i = from; i <= to; i++)
            {
                var n = new string[forms.Length];
                for (int k = 0; k < n.Length; k++) n[k] = string.Format(forms[k], i);
                l.Add(new Cave { Ground = ground, File = i + "굴", Names = n });
            }
        }

        // 받을 굴 전부. Names = 사이트에 있을 법한 이름들 (앞에서부터, 한 사냥터에서 한 번 맞은 모양을 다음부터 먼저 씀)
        public static List<Cave> AllCaves()
        {
            var l = new List<Cave>();
            Add(l, "제단", 1, 9, "제1폭염도제단{0}", "폭염도제단{0}");
            Add(l, "흉노족", 1, 20, "흉노족{0}");
            for (int i = 2; i <= 20; i++) l.Add(new Cave { Ground = "흉노족", File = "5-" + i + "굴", Names = new[] { "흉노족5-" + i } });
            Add(l, "북방", 1, 40, "북방대초원{0}", "북방대초원{0:00}");
            Add(l, "균열", 1, 40, "차원의균열{0}", "차원의균열{0}층");
            Add(l, "난파선", 1, 10, "난파선{0}");
            l.Add(new Cave { Ground = "난파선", File = "선장의방", Names = new[] { "선장의방", "난파선선장의방" } });
            Add(l, "유적", 1, 10, "제1폭염도유적{0}", "폭염도유적{0}");
            Add(l, "화산굴", 1, 10, "제1폭염도화산굴{0}", "폭염도화산굴{0}");
            Add(l, "갯바위", 1, 10, "가릉도갯바위{0}", "제1가릉도갯바위{0}");
            foreach (string s in new[] { "천상계제이계11", "해골왕의방", "용왕용마의침소" }) l.Add(new Cave { Ground = "레이드", File = s, Names = new[] { s } });
            return l;
        }

        // 짐작한 이름이 하나도 안 맞는 사냥터: 넓게 한 번 검색해서 "…제단3" 처럼 번호로 끝나는 이름 중 가장 많은 모양을 씀. 없으면 null
        static string LooseWord(string ground) { return ground == "제단" || ground == "균열" || ground == "갯바위" ? ground : null; }
        public static string LooseForm(IEnumerable<Item> found, string word)
        {
            var n = new Dictionary<string, int>(); string best = null;
            foreach (Item it in found)
            {
                Match m = Regex.Match(it.Name, @"^(.*\D)(\d+)(\D{0,2})$");
                if (!m.Success || !it.Name.Contains(word)) continue;
                string f = m.Groups[1].Value.Replace("{", "").Replace("}", "") + (m.Groups[2].Value.StartsWith("0") ? "{0:00}" : "{0}") + m.Groups[3].Value.Replace("{", "").Replace("}", "");
                int c; n.TryGetValue(f, out c); n[f] = c + 1;
                if (best == null || n[f] > n[best]) best = f;
            }
            return best;
        }

        // "10굴_50x50.jpg" 처럼 이름 끝에 적힌 칸 수. 없으면 Empty
        public static Size SizeInName(string path)
        {
            Match m = Regex.Match(Path.GetFileNameWithoutExtension(path) ?? "", @"_(\d{1,3})x(\d{1,3})$");
            return m.Success ? new Size(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : Size.Empty;
        }

        // 폴더에서 "이름_가로x세로" 그림 찾기. 없으면 null
        public static string SizedFile(string dir, string name)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, name + "_*"))
                if (Regex.IsMatch(Path.GetFileName(f), "^" + Regex.Escape(name) + @"_\d{1,3}x\d{1,3}\.(png|jpg)$", RegexOptions.IgnoreCase)) return f;
            return null;
        }

        // 이름이 똑같은 맵. 여럿이면 칸 수가 모두 같을 때만 첫 번째 (제1~제16 이 같은 맵인 사냥터)
        static Item PickSame(IEnumerable<Item> found, string name)
        {
            Item hit = null;
            foreach (Item it in found)
                if (Clean(it.Name) == Clean(name)) { if (hit == null) hit = it; else if (hit.Tiles != it.Tiles) return null; }
            return hit;
        }

        public static bool StartCaves(Action done)
        {
            lock (gate)
            {
                if (!On || busy) return false;
                if (blocked) { CaveState = "사이트가 막아서 멈춰 있어요. 알리미를 다시 켠 뒤에 하세요"; return false; }
                busy = true; caveRun = true; caveStop = false;
            }
            new Thread(delegate()
            {
                try { RunCaves(); } catch (Exception ex) { CaveState = "멈춤: " + ex.Message; }
                Log("굴 그림 한 번에 받기: " + CaveState);
                lock (gate) { busy = false; caveRun = false; }
                if (done != null) try { done(); } catch { }
            }) { IsBackground = true }.Start();
            return true;
        }

        static void RunCaves()
        {
            List<Cave> all = AllCaves();
            var known = new Dictionary<string, Item>();       // 지금까지 검색에 나온 맵 (다시 검색하지 않으려고)
            var form = new Dictionary<string, int>();         // 사냥터 → 맞은 이름 모양
            var miss = new Dictionary<string, int>();         // 사냥터 → 처음부터 이어서 못 찾은 수
            var loose = new Dictionary<string, string>();     // 사냥터 → 넓게 찾아 알아낸 이름 모양 (못 알아냈으면 null)
            int have = 0, got = 0, bad = 0, netFail = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Cave c = all[i];
                string dir = Path.Combine(CaveRoot, c.Ground);
                if (SizedFile(dir, c.File) != null) { have++; continue; }
                CaveState = (i + 1) + "/" + all.Count + "  " + c.Ground + " " + c.File + " 받는 중 (새로 " + got + ", 못 받음 " + bad + ")";
                int m; miss.TryGetValue(c.Ground, out m);
                if (m >= 3) { bad++; continue; }              // 이 사냥터는 이름 모양이 다른 듯 → 헛되이 계속 찾지 않음
                try
                {
                    Item hit = null; string near = "", lf; int num;
                    bool isNum = int.TryParse(c.File.Replace("굴", ""), out num);
                    if (isNum && loose.TryGetValue(c.Ground, out lf) && lf != null) c.Names = new[] { string.Format(lf, num) };
                    int first; form.TryGetValue(c.Ground, out first); if (first >= c.Names.Length) first = 0;
                    for (int k = 0; k < c.Names.Length && hit == null; k++)
                    {
                        if (caveStop) break;
                        int at = k == 0 ? first : k <= first ? k - 1 : k;
                        hit = PickSame(known.Values, c.Names[at]);
                        if (hit == null)
                        {
                            List<Item> found = ParseList(Text(Base + "/maps?q=" + Uri.EscapeDataString(c.Names[at])));
                            foreach (Item it in found) known[it.Page] = it;
                            hit = PickSame(known.Values, c.Names[at]);
                            if (hit == null) { near += " / " + c.Names[at] + ": " + found.Count + "개"; for (int q = 0; q < Math.Min(4, found.Count); q++) near += " " + found[q].Name; }
                        }
                        if (hit != null) form[c.Ground] = at;
                    }
                    string word = LooseWord(c.Ground);
                    if (hit == null && !caveStop && isNum && word != null && !form.ContainsKey(c.Ground) && !loose.ContainsKey(c.Ground))
                    {
                        List<Item> wide = ParseList(Text(Base + "/maps?q=" + Uri.EscapeDataString(word)));
                        string all2 = ""; for (int q = 0; q < Math.Min(40, wide.Count); q++) all2 += (q > 0 ? ", " : "") + wide[q].Name + " " + wide[q].Tiles.Width + "×" + wide[q].Tiles.Height;
                        foreach (Item it in wide) known[it.Page] = it;
                        loose[c.Ground] = lf = LooseForm(wide, word);
                        Log("\"" + word + "\" 로 넓게 찾음 " + wide.Count + "개 → 이름 모양 " + (lf ?? "모름") + " : " + all2);
                        if (lf != null) { i--; continue; }     // 알아낸 이름으로 이 굴부터 다시
                    }
                    if (caveStop) break;
                    if (hit == null)
                    {
                        bad++; if (!form.ContainsKey(c.Ground)) miss[c.Ground] = m + 1;
                        Log("굴 " + c.Ground + " " + c.File + " → 이름이 같은 맵 없음" + near); continue;
                    }
                    string ext, why; byte[] data = FetchMap(hit, out ext, out why);
                    netFail = 0;
                    if (data == null) { bad++; Log("굴 " + c.Ground + " " + c.File + " → " + hit.Name + " 그림을 못 받음 (" + why + ")"); continue; }
                    Directory.CreateDirectory(dir);
                    string f = Path.Combine(dir, c.File + "_" + hit.Tiles.Width + "x" + hit.Tiles.Height + ext);
                    File.WriteAllBytes(f + ".tmp", data); File.Move(f + ".tmp", f);
                    string ck = c.Ground + "\\" + c.File; NotePage(ck, hit.Page); TakePortals(ck, hit.Html); hit.Html = null;
                    got++; Log("굴 " + c.Ground + " " + c.File + " → " + hit.Name + " " + hit.Tiles.Width + "×" + hit.Tiles.Height + "칸 " + hit.Page);
                }
                catch (WebException ex)
                {
                    int code = CodeOf(ex);
                    if (code == 401 || code == 403 || code == 429 || code == 503) { blocked = true; CaveState = "사이트가 막아서 멈췄어요 (" + code + "). 받은 그림 " + (have + got) + "/" + all.Count + "장"; return; }
                    bad++; Log("굴 " + c.Ground + " " + c.File + " → 접속 실패 " + (code > 0 ? code.ToString() : ex.Status.ToString()));
                    if (++netFail >= 3) { CaveState = "접속이 잇달아 안 돼서 멈췄어요. 받은 그림 " + (have + got) + "/" + all.Count + "장"; return; }
                }
            }
            CaveState = (caveStop ? "멈췄어요. " : "다 돌았어요. ") + "받은 그림 " + (have + got) + "/" + all.Count + "장" + (bad > 0 ? ", 못 받은 굴 " + bad + "개 (지도저장\\기록.txt)" : "");
        }
    }
}