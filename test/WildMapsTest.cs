using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using BuildAlimi;

// 그림 없는 맵 지도 받기 시험. 내 컴퓨터 안의 작은 서버만 씀 (인터넷 접속 없음)
// 사용: WildMapsTest.exe <test\samples 폴더>
class WildMapsTest
{
    static int fail = 0;
    static void Ok(string n, bool ok, object extra) { if (!ok) fail++; Console.WriteLine((ok ? "OK   " : "FAIL ") + n + "  " + extra); }
    static readonly List<string> hits = new List<string>();
    static byte[] map, npc; static int code = 200, portals = 2;
    static string[][] Maps = { new[] { "1", "용노인의방", "20", "15" }, new[] { "2", "소호의방", "30", "20" }, new[] { "3", "용궁노점", "20", "15" }, new[] { "4", "소호의집", "20", "20" }, new[] { "8", "용의꼬리", "20", "15" }, new[] { "9", "용의다리", "20", "15" }, new[] { "10", "12지신의유적", "20", "15" }, new[] { "5", "만리장성4", "20", "15" }, new[] { "6", "만리장성5", "20", "15" } };

    static void Serve(TcpListener l)
    {
        while (true)
            using (TcpClient c = l.AcceptTcpClient())
            using (NetworkStream s = c.GetStream())
            {
                var sr = new StreamReader(s, Encoding.ASCII);
                string path = Uri.UnescapeDataString((sr.ReadLine() ?? "x /").Split(' ')[1]);
                string line; while (!string.IsNullOrEmpty(line = sr.ReadLine())) { }
                lock (hits) hits.Add(path);
                byte[] body = new byte[0];
                if (path.StartsWith("/maps?q="))
                {
                    var sb = new StringBuilder("<html><a href=\"/maps/330\">부여성 지도 상세 열기</a><ul>");
                    foreach (string[] m in Maps) if (m[1].Contains(path.Substring(8)))
                        sb.Append("<li><a class=\"r\" href=\"/maps/" + m[0] + "\"><span>" + m[1] + "</span><small>" + m[2] + "<!-- -->×<!-- -->" + m[3] + "칸</small><i>지도</i></a></li>");
                    body = Encoding.UTF8.GetBytes(sb + "</ul></html>");
                }
                else if (path.StartsWith("/maps/")) body = Encoding.UTF8.GetBytes("<img src=\"/icons/brand.png\"><img src=\"/api/v1/assets/" + new string('a', 64) + "\"><img src=\"/api/v1/assets/" + new string('b', 64) + "\"><a title=\"x\" aria-label=\"포탈: 흉노족9 (0, 3–8)로 이동\"></a><a aria-label=\"포탈: 흉노족상점1 (5, 6)로 이동\"></a><h2>포탈 <small>" + portals + "<!-- -->곳</small></h2>");
                else if (path.EndsWith("aaaa")) body = npc;
                else if (path.EndsWith("bbbb")) body = map;
                byte[] hb = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                s.Write(hb, 0, hb.Length); s.Write(body, 0, body.Length);
            }
    }

    static byte[] Png(int w, int h) { using (var b = new Bitmap(w, h)) using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); } }
    static NameSig Sig(string f, out Bitmap crop)
    {
        using (var b = new Bitmap(f)) { crop = (Bitmap)b.Clone(); return MapNames.Extract(b); }
    }
    static bool Run(string f, string label)
    {
        Bitmap c; NameSig s = Sig(f, out c); string why, name; using (c) name = WildMaps.ReadName(c, s, label, out why);
        return Go(name, s, label);
    }
    static bool Go(string name, NameSig s, string label)
    {
        using (var ev = new ManualResetEvent(false)) { if (!WildMaps.Request(name, s, label, delegate { ev.Set(); })) return false; ev.WaitOne(30000); }
        return true;
    }
    static bool GoPortals() { using (var ev = new ManualResetEvent(false)) { if (!WildMaps.StartPortals(delegate { ev.Set(); })) return false; ev.WaitOne(50000); } return true; }
    static bool Caves() { using (var ev = new ManualResetEvent(false)) { if (!WildMaps.StartCaves(delegate { ev.Set(); })) return false; ev.WaitOne(50000); } return true; }

    // 굴 그림 한 번에 받기. 북방은 01 처럼 두 자리, 유적은 앞번호 없는 이름, 제단은 짐작과 전혀 다른 이름, 난파선3 은 칸 수 다른 맵 둘, 흉노족10 만 빠짐, 균열은 사이트에 없음
    static void CaveTest()
    {
        code = 200; map = Png(200, 150);
        WildMaps.ResetForTest(); int n = hits.Count;
        Ok("다른 사용자 PC에서는 굴 그림 받기도 안 됨", !Caves() && hits.Count == n, null);
        var l = new List<string[]>(); int id = 100;
        foreach (WildMaps.Cave c in WildMaps.AllCaves())
        {
            if (c.Ground == "균열" || c.File == "10굴" && c.Ground == "흉노족") continue;
            string nm = c.Names[c.Ground == "북방" || c.Ground == "유적" ? 1 : 0];
            if (c.Ground == "제단") nm = "불타는제단 " + c.File.Replace("굴", "") + "층";
            l.Add(new[] { (id++).ToString(), nm, "20", "15" });
            if (c.Ground == "난파선" && c.File == "3굴") l.Add(new[] { (id++).ToString(), nm, "40", "30" });
            if (c.Ground == "제단" && c.File == "3굴") l.Add(new[] { (id++).ToString(), nm, "20", "15" });
        }
        Maps = l.ToArray();
        File.WriteAllText(Path.Combine(WildMaps.Dir, "지도받기.txt"), ""); WildMaps.ResetForTest();
        Ok("굴은 모두 172개", WildMaps.AllCaves().Count == 172, WildMaps.AllCaves().Count);
        Ok("한 번에 받기", Caves(), WildMaps.CaveState);
        int files = Directory.GetFiles(WildMaps.CaveRoot, "*.png", SearchOption.AllDirectories).Length;
        Ok("172 - 균열40 - 흉노족10 - 난파선3 = 130장", files == 130, files);
        int q = 0; lock (hits) foreach (string h in hits) if (h.StartsWith("/maps?q=차원의균열")) q++;
        Ok("없는 사냥터는 세 굴만 찾아 보고 넘어감", q > 0 && q <= 6, q);
        Ok("짐작과 다른 이름도 넓게 찾아 알아냄 (제단 9장)", Directory.GetFiles(Path.Combine(WildMaps.CaveRoot, "제단")).Length == 9, null);
        string p = StagePics.Find("흉노족", 5002, true);
        Ok("새 그림을 먼저 씀 (5-2굴)", p != null && p.EndsWith("굴\\흉노족\\5-2굴_20x15.png"), p);
        PicGrid g = PicGrid.For(p, StagePics.Load(p));
        Ok("칸 수는 이름에서", g.Cur.Nx == 20 && g.Cur.Ny == 15 && g.ToPixel(19, 14, true) == new PointF(195, 145), g.Status);
        Ok("1굴이 10굴·11굴과 안 섞임", Path.GetFileName(StagePics.Find("흉노족", 1, true)) == "1굴_20x15.png" && StagePics.Find("흉노족", 10, true) == null, null);
        n = hits.Count; File.Delete(StagePics.Find("북방", 7, true));
        Ok("다시 하면 빠진 것만", Caves() && StagePics.Find("북방", 7, true) != null && hits.Count - n < 30, (hits.Count - n) + "번 접속, " + WildMaps.CaveState);
        Portals.NoBuiltin = true; Portals.ResetForTest();
        var ex = Portals.For(StagePics.Find("흉노족", 5002, true));
        Ok("굴을 받을 때 출입구도 같이", ex != null && ex.Count == 2 && ex[0].Label == "9굴" && ex[0].Stage == 9 && ex[0].Y1 == 3 && ex[0].Y2 == 8 && ex[0].X2 == 0 && ex[1].Label == "상점1" && ex[1].X1 == 5 && ex[1].Y2 == 6, null);
        string pf = Path.Combine(WildMaps.Dir, "지도저장\\포털.txt"); File.Delete(pf); Portals.ResetForTest(); WildMaps.ResetForTest();
        int need = WildMaps.NeedPortals().Count; n = hits.Count; portals = 3;
        Ok("적힌 수와 다르면 세 번 만에 멈추고 안 씀", GoPortals() && hits.Count == n + 3 && !File.Exists(pf), WildMaps.CaveState);
        portals = 2; WildMaps.ResetForTest(); n = hits.Count; Ok("출입구만 따로 받기", GoPortals() && WildMaps.NeedPortals().Count == 0 && hits.Count - n == need, need + "곳, " + WildMaps.CaveState);
        Portals.ResetForTest(); Ok("껐다 켜도 기억", Portals.For(StagePics.Find("북방", 7, true)).Count == 2, null);
        if (File.Exists("test\\samples\\맵페이지_흉노족10.html"))
        {
            string h = File.ReadAllText("test\\samples\\맵페이지_흉노족10.html", Encoding.UTF8); var r = Portals.Parse(h);
            Ok("진짜 페이지 읽기", r.Count == 4 && Portals.CountIn(h) == 4 && r[3].Name == "흉노족11" && r[3].X1 == 20 && r[3].X2 == 29 && r[3].Y1 == 0 && r[3].Y2 == 0, r.Count);
        }
        File.Delete(StagePics.Find("북방", 7, true)); code = 429; n = hits.Count;
        Ok("막히면 바로 멈춤", Caves() && hits.Count == n + 1 && WildMaps.CaveState.Contains("막아서"), WildMaps.CaveState);
        Ok("막힌 뒤엔 다시 시작 안 됨", !Caves() && hits.Count == n + 1, null);
        code = 200;
    }
    static int Main(string[] a)
    {
        Console.OutputEncoding = new UTF8Encoding(false); map = Png(200, 150); npc = Png(64, 64);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        new Thread(delegate() { Serve(l); }) { IsBackground = true }.Start();
        
        WildMaps.Base = "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port; WildMaps.GapMs = 0;
        WildMaps.Dir = Path.Combine(Path.GetTempPath(), "wild_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(WildMaps.Dir);
        string yong = Path.Combine(a[0], "맵_용노인의방.png"), soho = Path.Combine(a[0], "맵_소호의방.png"), hn = Path.Combine(a[0], "맵_흉노족5-19_스크린샷.png");

        WildMaps.ResetForTest(); Ok("지도받기.txt 없으면 꺼짐, 접속 없음", !WildMaps.On && !Run(yong, "") && hits.Count == 0, hits.Count);
        File.WriteAllText(Path.Combine(WildMaps.Dir, "지도받기.txt"), ""); WildMaps.ResetForTest();

        Ok("용노인의방 받음", Run(yong, ""), WildMaps.Status);
        Bitmap c; NameSig sy = Sig(yong, out c); string p = WildMaps.Find("용노인의방");
        Ok("맞는 맵으로 저장", p != null && Path.GetFileName(p) == "용노인의방_1.png", p);
        PicGrid g = PicGrid.For(p, StagePics.Load(p));
        Ok("칸 수·내 위치 점", g.Cur.Nx == 20 && g.Cur.Ny == 15 && g.ToPixel(19, 14, true) == new PointF(195, 145) && g.ToPixel(20, 0, true) == null, g.Status);
        int n = hits.Count; WildMaps.ResetForTest();
        Ok("껐다 켜도 저장된 걸 바로 씀, 접속 없음", WildMaps.Find("용노인의방") == p && hits.Count == n, null);
        Ok("끝 번호가 다르면 다른 맵", WildMaps.Find("용노인의방3") == null, null);

        Go("용의꼬리", sy, "");
        Ok("용의꼬리를 받아도 용의다리는 다른 맵", WildMaps.Find("용의꼬리") != null && WildMaps.Find("용의다리") == null, null);
        Ok("용의다리도 따로 받음", Go("용의다리", sy, "") && WildMaps.Find("용의다리").EndsWith("용의다리_9.png"), WildMaps.Status);
        Ok("12지신의유적 받음", Go("12지신의유적", sy, "") && WildMaps.Find("12지신의유적") != null, WildMaps.Status);
        Ok("유적 가리기", !MainForm.KnownByText("유적", "12지신의유적") && MainForm.KnownByText("유적", "제13폭염도유적") && MainForm.KnownByText("흉노족", "흉노족5-19"), null);

        n = hits.Count; Run(soho, ""); // 소호의방 20x30 인데 그림은 4:3 → 지도로 안 봄
        Ok("칸 수와 안 맞는 그림은 버림", WildMaps.Find("소호의방") == null, WildMaps.Status);
        n = hits.Count; Ok("못 받은 맵은 바로 다시 안 찾음", !Run(soho, "") && hits.Count == n, null);
        Run(hn, "5-19"); Ok("검색에 없는 맵", WildMaps.Status.Contains("결과 0개"), WildMaps.Status);

        var found = WildMaps.ParseList("<a href=\"/maps/5\"><b>만리장성4</b> 20×15칸</a><a href=\"/maps/6\"><b>만리장성5</b> 20×15칸</a><a href=\"/maps/7\"><b>만리장선4</b> 20×15칸</a><a href=\"/maps/8\"><b>소호의집</b> 9×9칸</a>");
        Ok("결과 4개 읽음", found.Count == 4, found.Count);
        Ok("번호까지 똑같은 것", WildMaps.Pick(found, "만리장성4").Page == "/maps/5", null);
        Ok("한 글자라도 다르면 안 고름", WildMaps.Pick(found, "만리장섬4") == null, null);
        map = File.ReadAllBytes(a[1]); WildMaps.ResetForTest(); File.Delete(Path.Combine(WildMaps.Dir, "지도저장", "지도목록.txt")); Run(yong, "");
        p = WildMaps.Find("용노인의방");
        Ok("WebP 그림도 받아 PNG 로 저장", p != null && p.EndsWith(".png"), WildMaps.Status);
        if (p != null) using (var b = new Bitmap(p)) Ok("WebP 색·크기 그대로", b.Width == 200 && b.Height == 150 && b.GetPixel(10, 10).ToArgb() == Color.FromArgb(200, 40, 40).ToArgb() && b.GetPixel(150, 100).ToArgb() == Color.FromArgb(90, 120, 60).ToArgb(), b.Size + " " + b.GetPixel(10, 10));
        map = Encoding.ASCII.GetBytes("this is not a picture"); WildMaps.ResetForTest(); File.Delete(Path.Combine(WildMaps.Dir, "지도저장", "지도목록.txt")); Run(yong, "");
        Ok("그림이 아니면 버리고 이유 남김", WildMaps.Find("용노인의방") == null && WildMaps.Status.Contains("모르는 형식"), WildMaps.Status);
        found.AddRange(WildMaps.ParseList("<a href=\"/maps/9\"><b>만리장성4</b> 9×9칸</a>"));
        Ok("같은 이름이 둘이면 안 고름", WildMaps.Pick(found, "만리장성4") == null, null);
        WildMaps.ResetForTest(); code = 403; n = hits.Count; Run(soho, "");
        Ok("막히면 한 번에 멈춤", hits.Count == n + 1 && WildMaps.Status.Contains("막음"), WildMaps.Status);
        code = 200; Ok("막힌 뒤엔 다른 맵도 접속 안 함", !Run(hn, "5-19") && hits.Count == n + 1, null);

        // 다른 사용자 PC: 지도받기.txt 없이 배포에 같이 든 지도만
        File.Delete(Path.Combine(WildMaps.Dir, "지도받기.txt")); Directory.Delete(Path.Combine(WildMaps.Dir, "지도저장"), true);
        WildMaps.ResetForTest(); Ok("같이 든 지도가 없으면 맵 이름도 안 읽음", !WildMaps.Any, null);
        string pk = Path.Combine(WildMaps.Dir, "굴그림\\지도"); Directory.CreateDirectory(pk); int bad = 0, all = 0;
        foreach (string f in Directory.GetFiles(a[2])) File.Copy(f, Path.Combine(pk, Path.GetFileName(f)));
        WildMaps.ResetForTest(); n = hits.Count;
        foreach (string f in Directory.GetFiles(pk))
        {
            string nm = WildMaps.Clean(Path.GetFileName(f).Split('_')[0]), q = WildMaps.Find(nm); var it = WildMaps.Of(q); all++;
            PicGrid pg = q == null ? null : PicGrid.For(q, StagePics.Load(q));
            using (var im = Image.FromFile(f))
                if (it == null || pg == null || pg.Cur == null || pg.Cur.Nx != it.Tiles.Width || pg.Cur.Ny != it.Tiles.Height || Math.Abs(im.Width / (double)it.Tiles.Width / (im.Height / (double)it.Tiles.Height) - 1) > 0.03) { bad++; Console.WriteLine("  " + f); }
        }
        Ok("같이 든 지도 모두 찾음·칸 수 맞음", all > 0 && bad == 0 && WildMaps.Any, all + "장");
        Ok("다른 사용자는 접속 안 함·기록 안 남김", !Go("없는맵", sy, "") && hits.Count == n && !Directory.Exists(Path.Combine(WildMaps.Dir, "지도저장")), null);
        CaveTest();
        GC.Collect(); GC.WaitForPendingFinalizers();
        Directory.Delete(WildMaps.Dir, true);   // 이 시험이 만든 임시 폴더
        Console.WriteLine(fail == 0 ? "ALL PASS" : "FAIL " + fail);
        return fail;
    }
}
