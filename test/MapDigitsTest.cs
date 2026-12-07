using System;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 맵 이름 숫자 그림 대조 테스트 (OCR 안 씀)
// 사용법: MapDigitsTest.exe <test\samples 폴더>
class MapDigitsTest
{
    static int fails = 0;

    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static int Main(string[] args)
    {
        string dir = args[0];
        Console.WriteLine("숫자 그림 " + MapDigits.TemplateCount + "개");
        // 파일 → 기대값 (null = 굴 번호 없음)
        string[][] cases = {
            new[] { "맵_제13폭염도제단1.png", "1" }, new[] { "맵_제13폭염도제단2.png", "2" }, new[] { "맵_제13폭염도제단3.png", "3" },
            new[] { "맵_제13폭염도제단4.png", "4" }, new[] { "맵_제13폭염도제단5.png", "5" }, new[] { "맵_제13폭염도제단6.png", "6" },
            new[] { "맵_제13폭염도제단7.png", "7" }, new[] { "맵_제13폭염도제단8.png", "8" }, new[] { "맵_제13폭염도제단9.png", "9" },
            new[] { "맵_흉노족5-19_스크린샷.png", "5-19" }, new[] { "맵_흉노족5-19_미리보기.png", "5-19" },
            // 예전에 OCR이 틀렸던 화면들
            new[] { "흉노족10_오인식_70.png.crop.png", "10" }, new[] { "흉노족11_오인식_77.png.crop.png", "11" },
            new[] { "흉노족12_오인식_72.png.crop.png", "12" }, new[] { "흉노족9_오인식_느낌표괄호.png.crop.png", "9" },
            new[] { "흉노족16_번짐_15로오인식.png", "16" }, new[] { "흉노족19_번짐_11로오인식.png", "19" },
            new[] { "흉노족20_번짐_21로오인식.png", "20" }, new[] { "동부여비밀세작의집2_정상.png.crop.png", "2" },
            // 숫자 없는 맵
            new[] { "맵_폭염도_숫자없음.png", null }, new[] { "맵_부여-고균도배선실_숫자없음.png", null },
        };
        foreach (string[] c in cases)
        {
            string f = Path.Combine(dir, c[0]);
            if (!File.Exists(f)) { Check(c[0], false, "파일 없음"); continue; }
            using (var b = new Bitmap(f))
            {
                MapDigitsResult r = MapDigits.Read(b);
                string got = r == null ? null : r.Label;
                Check(c[0] + " → " + (c[1] ?? "없음"), got == c[1], (got ?? "없음") + (r != null ? "  " + r.Log : ""));
            }
        }
        // 앱 경로(MapOcr.Recognize)로도: 앞번호가 붙어 나오는지
        using (var b = new Bitmap(Path.Combine(dir, "맵_흉노족5-19_스크린샷.png")))
        {
            OcrResultInfo info = MapOcr.Recognize(b, -1, -1, null);
            Check("Recognize 5-19 → 굴 19, 앞번호 5", info.Stage == 19 && MapOcr.FloorOf(info.Text) == 5 && info.Method == MapOcr.MethodDigits, info.Text + " / " + info.Method);
        }
        using (var b = new Bitmap(Path.Combine(dir, "흉노족11_오인식_77.png.crop.png")))
        {
            OcrResultInfo info = MapOcr.Recognize(b, -1, -1, null);
            Check("Recognize 11 → 굴 11, 앞번호 없음", info.Stage == 11 && MapOcr.FloorOf(info.Text) == 0, info.Text);
        }
        // 속도
        using (var b = new Bitmap(Path.Combine(dir, "맵_흉노족5-19_스크린샷.png")))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++) MapDigits.Read(b);
            Console.WriteLine("  읽기 1번 평균 " + (sw.ElapsedMilliseconds / 50.0).ToString("0.0") + "ms");
        }
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
