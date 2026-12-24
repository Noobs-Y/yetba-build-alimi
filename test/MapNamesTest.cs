using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 맵 이름 그림 대조 시험: 같은 사냥터는 같다고, 다른 사냥터는 다르다고 보는지
// 사용법: MapNamesTest.exe <그림파일 또는 폴더>...   (파일 이름 앞 "사냥터_" 로 정답 표시: 흉노족_195437.png)
//         전체 화면 스샷이면 맵 이름 칸을 자동으로 찾아 씀
class MapNamesTest
{
    static int Main(string[] args)
    {
        MapNames.NoSave = true;
        MapNames.ResetForTest(false);
        var sigs = new List<KeyValuePair<string, NameSig>>();
        var files = new List<string>(); var names = new List<string>();
        foreach (string a in args) if (Directory.Exists(a)) files.AddRange(Directory.GetFiles(a, "*.png")); else files.Add(a);
        foreach (string f in files)
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string truth = name.Contains("_") ? name.Substring(0, name.IndexOf('_')) : "?";
            using (Bitmap b = new Bitmap(f))
            {
                Bitmap crop = b;
                if (b.Width > 800)
                {
                    Rectangle m = AutoFind.FindMapName(b, new Rectangle(0, 0, b.Width, b.Height));
                    if (m.IsEmpty) { Console.WriteLine("  (맵 이름 못 찾음) " + name); continue; }
                    m.Intersect(new Rectangle(0, 0, b.Width, b.Height));
                    crop = b.Clone(m, b.PixelFormat);
                }
                NameSig s = MapNames.Extract(crop);
                MapDigitsResult r = MapDigits.Read(crop);
                Console.WriteLine(string.Format("{0,-40} 정답={1,-6} 그림={2} 굴={3}", name, truth, s == null ? "없음" : s.W + "x" + s.H, r == null ? "-" : r.Label));
                string dimg = Environment.GetEnvironmentVariable("DUMPIMG");
                if (dimg != null)
                {
                    crop.Save(Path.Combine(dimg, name + "_crop.png"));
                    if (s != null)
                        using (Bitmap o = new Bitmap(s.W * 4, s.H * 4))
                        {
                            for (int y = 0; y < s.H * 4; y++) for (int x = 0; x < s.W * 4; x++) { int c = (int)(s.V[(y / 4) * s.W + x / 4] * 255); o.SetPixel(x, y, Color.FromArgb(c, c, c)); }
                            o.Save(Path.Combine(dimg, name + "_sig.png"));
                        }
                }
                if (s != null) { s.Ground = truth; sigs.Add(new KeyValuePair<string, NameSig>(truth, s)); names.Add(name); }
                if (crop != b) crop.Dispose();
            }
        }
        // 같은 정답끼리 최대 차이, 다른 정답끼리 최소 차이
        float sameMax = 0, diffMin = 1; string sm = "", dm = "";
        for (int i = 0; i < sigs.Count; i++)
            for (int j = i + 1; j < sigs.Count; j++)
            {
                float d = Math.Max(MapNames.Diff(sigs[i].Value, sigs[j].Value), MapNames.Diff(sigs[j].Value, sigs[i].Value));
                if (sigs[i].Key == sigs[j].Key) { if (d > sameMax) { sameMax = d; sm = names[i] + " / " + names[j]; } }
                else if (d < diffMin) { diffMin = d; dm = names[i] + " / " + names[j]; }
            }
        Console.WriteLine("같은 사냥터끼리 가장 큰 차이: " + sameMax.ToString("0.000") + "  " + sm);
        Console.WriteLine("다른 사냥터끼리 가장 작은 차이: " + diffMin.ToString("0.000") + "  " + dm);
        Console.WriteLine("기준 " + MapNames.SameMax + " → " + (sameMax <= MapNames.SameMax && diffMin > MapNames.SameMax ? "PASS" : "FAIL"));
        // 기본 이름 그림으로 알아보기 (흉노족·제단·레이드(해골왕) 외는 "모름"이 맞음)
        MapNames.ResetForTest(true);
        int wrong = 0;
        for (int i = 0; i < sigs.Count; i++)
        {
            float d; string g = MapNames.Identify(sigs[i].Value, out d);
            string want = sigs[i].Key == "해골왕" ? "레이드" : sigs[i].Key == "유적" ? "유적" : (sigs[i].Key == "흉노족" || sigs[i].Key == "제단" || sigs[i].Key == "균열") ? sigs[i].Key : null;
            if (g != want) { wrong++; Console.WriteLine("  알아보기 틀림: " + names[i] + " → " + (g ?? "모름") + " (" + d.ToString("0.00") + ")"); }
        }
        Console.WriteLine("기본 그림으로 알아보기: " + (sigs.Count - wrong) + "/" + sigs.Count + (wrong == 0 ? " PASS" : " FAIL"));
        if (args.Length > 0 && Environment.GetEnvironmentVariable("DUMP") == "1")
            foreach (var kv in sigs) Console.WriteLine("ROW " + kv.Value.Encode());
        return 0;
    }
}
