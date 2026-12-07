using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 맵 이름 모양 비교 테스트: 샘플 캡처로 배우고 → 다시 읽기
class MapShapeTest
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
        MapShape.FilePath = Path.Combine(Path.GetTempPath(), "맵모양학습_test.txt");
        if (File.Exists(MapShape.FilePath)) File.Delete(MapShape.FilePath);
        MapShape.Reset();

        var imgs = new Dictionary<string, Bitmap>();
        foreach (string f in Directory.GetFiles(dir, "*.crop.png"))
        {
            string key = Path.GetFileName(f);
            key = key.Substring(0, key.IndexOf('_'));
            imgs[key] = new Bitmap(f);
            Console.WriteLine(key + " " + imgs[key].Width + "x" + imgs[key].Height + " : " + MapShape.DescribeColumns(imgs[key]));
        }

        // 숫자끼리 거리 (같은 숫자 / 다른 숫자)
        Console.WriteLine("거리 10의1 vs 11의1 = " + MapShape.DebugDist(imgs["흉노족10"], -2, imgs["흉노족11"], -1).ToString("0.00"));
        Console.WriteLine("거리 10의1 vs 12의1 = " + MapShape.DebugDist(imgs["흉노족10"], -2, imgs["흉노족12"], -2).ToString("0.00"));
        Console.WriteLine("거리 10의0 vs 12의2 = " + MapShape.DebugDist(imgs["흉노족10"], -1, imgs["흉노족12"], -1).ToString("0.00"));
        Console.WriteLine("거리 10의1 vs 12의2 = " + MapShape.DebugDist(imgs["흉노족10"], -2, imgs["흉노족12"], -1).ToString("0.00"));
        Console.WriteLine("거리 9의9 vs 10의0 = " + MapShape.DebugDist(imgs["흉노족9"], -1, imgs["흉노족10"], -1).ToString("0.00"));
        Console.WriteLine("거리 9의9 vs 12의2 = " + MapShape.DebugDist(imgs["흉노족9"], -1, imgs["흉노족12"], -1).ToString("0.00"));
        Console.WriteLine("거리 9의9 vs 10의1 = " + MapShape.DebugDist(imgs["흉노족9"], -1, imgs["흉노족10"], -2).ToString("0.00"));
        Console.WriteLine("거리 2(동부여) vs 12의2 = " + MapShape.DebugDist(imgs["동부여비밀세작의집2"], -1, imgs["흉노족12"], -1).ToString("0.00"));

        // 배우기 전에는 못 읽음
        Check("배우기 전 → 못 읽음", MapShape.Read(imgs["흉노족10"]) == null, "");

        // 한 번만 배우면 아직 안 씀 (두 번 확인돼야 사용)
        MapShape.Learn(imgs["흉노족10"], "10", "흉노족");
        Check("한 번 배움 → 아직 안 씀", MapShape.Read(imgs["흉노족10"]) == null, MapShape.Summary());
        MapShape.Learn(imgs["흉노족10"], "10", "흉노족");
        MapShape.Learn(imgs["흉노족12"], "12", "흉노족");
        MapShape.Learn(imgs["흉노족12"], "12", "흉노족");
        Console.WriteLine("배운 것: " + MapShape.Summary());

        Expect(imgs, "흉노족10", 10);
        Expect(imgs, "흉노족12", 12);
        Expect(imgs, "흉노족11", -1);          // 11은 OCR이 확인한 적 없음 → 1·1 글자를 알아도 OCR로 넘김 (획 하나 다른 숫자 착각 방지)
        MapShape.Learn(imgs["흉노족11"], "11", "흉노족");
        Expect(imgs, "흉노족11", 11);
        Expect(imgs, "흉노족9", -1);           // 9는 아직 모름 → OCR로 넘김
        Expect(imgs, "동부여비밀세작의집2", -1); // 모르는 이름 → OCR로 넘김

        // 저장 → 다시 불러와도 같음
        MapShape.Reset();
        typeof(MapShape).GetField("loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, false);
        Expect(imgs, "흉노족11", 11);

        // 9 배우기
        MapShape.Learn(imgs["흉노족9"], "9", "흉노족");
        MapShape.Learn(imgs["흉노족9"], "9", "흉노족");
        Expect(imgs, "흉노족9", 9);
        Expect(imgs, "흉노족10", 10);

        // 잘못된 정답으로 배우려 하면 (10을 "70"이라고) → 이미 아는 1과 헷갈리므로 거부
        bool learned = MapShape.Learn(imgs["흉노족10"], "70", "흉노족");
        Check("10을 70으로 배우기 거부", !learned, "");
        Expect(imgs, "흉노족10", 10);

        // 동부여 배우기 → 이름이 다른 맵도 읽음
        MapShape.Learn(imgs["동부여비밀세작의집2"], "2", "동부여비밀세작의집");
        MapShape.Learn(imgs["동부여비밀세작의집2"], "2", "동부여비밀세작의집");
        Expect(imgs, "동부여비밀세작의집2", 2);
        Expect(imgs, "흉노족12", 12);

        // 속도
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100; i++) MapShape.Read(imgs["흉노족11"]);
        Console.WriteLine("읽기 1번 평균 " + (sw.ElapsedMilliseconds / 100.0).ToString("0.00") + "ms");
        Console.WriteLine(File.ReadAllText(MapShape.FilePath).Length + " 바이트 저장됨");

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }

    static void Expect(Dictionary<string, Bitmap> imgs, string key, int stage)
    {
        MapShapeResult r = MapShape.Read(imgs[key]);
        int got = r != null ? r.Stage : -1;
        Check(key + " → " + (stage < 0 ? "못 읽음(OCR로)" : stage.ToString()), got == stage,
            r != null ? "(" + r.Prefix + r.Digits + ", 차이 " + r.Score.ToString("0.00") + ")" : "(결과 없음)");
    }
}
