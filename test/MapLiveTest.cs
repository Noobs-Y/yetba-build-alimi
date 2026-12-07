using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 실제 프로그램처럼 같은 캡처를 여러 번 읽기: 처음엔 OCR → 배운 뒤엔 모양 비교
class MapLiveTest
{
    static int Main(string[] args)
    {
        string err;
        if (!MapOcr.Init(out err)) { Console.WriteLine("INIT FAIL " + err); return 1; }
        MapShape.FilePath = Path.Combine(Path.GetTempPath(), "맵모양학습_live.txt");
        if (File.Exists(MapShape.FilePath)) File.Delete(MapShape.FilePath);
        MapShape.Reset();
        Func<int, bool> valid = delegate(int s) { return s >= 2 && s <= 20; };
        var files = new List<string[]> {
            new[] { "흉노족9_오인식_느낌표괄호.png.crop.png", "9" }, new[] { "흉노족10_오인식_70.png.crop.png", "10" },
            new[] { "흉노족11_오인식_77.png.crop.png", "11" }, new[] { "흉노족12_오인식_72.png.crop.png", "12" },
            new[] { "동부여비밀세작의집2_정상.png.crop.png", "2" } };
        int wrong = 0;
        for (int round = 1; round <= 4; round++)
        {
            Console.Write("[" + round + "바퀴] ");
            foreach (string[] f in files)
                using (var bmp = new Bitmap(Path.Combine(args[0], f[0])))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int k = int.Parse(f[1]);
                    bool hn = f[0].StartsWith("흉노족");
                    // 프로그램처럼: 지금 굴 = 직전 굴, 다음 굴 = 이번 굴 (흉노족 9→10→11→12 순서)
                    OcrResultInfo r = MapOcr.Recognize(bmp, hn ? k - 1 : -1, hn ? k : -1, valid);
                    sw.Stop();
                    bool ok = r.Stage.ToString() == f[1];
                    if (!ok) wrong++;
                    Console.Write(f[1] + "→" + r.Stage + "(" + r.Method + " " + sw.ElapsedMilliseconds + "ms)" + (ok ? "" : "✗") + "  ");
                }
            Console.WriteLine();
            Console.WriteLine("    배운 것: " + MapShape.Summary());
        }
        // 배운 이름 뒤 숫자 칸 수 (20굴을 2로 읽는 문제 확인용)
        foreach (string[] f in files)
            using (var bmp = new Bitmap(Path.Combine(args[0], f[0])))
            {
                int dc = MapShape.DigitCount(bmp);
                bool ok = dc == f[1].Length;
                if (!ok) wrong++;
                Console.Write("숫자칸 " + f[1] + "→" + dc + (ok ? "" : "✗") + "  ");
            }
        Console.WriteLine();
        Console.WriteLine(wrong == 0 ? "ALL PASS" : wrong + " WRONG");
        return wrong;
    }
}
