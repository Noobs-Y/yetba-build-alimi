using System;
using System.IO;
using System.Text;
using BuildAlimi;

// 앞번호(층) 구분 시험: 흉노족2 ↔ 흉노족5-2
// 사용: FloorTest.exe <결과.txt>   (exe 옆에 빌드목록.txt·굴그림 폴더를 만들어 씀)
class FloorTest
{
    static int fail = 0; static StringBuilder log = new StringBuilder();
    static void Ok(string name, bool ok, object got) { if (!ok) fail++; log.AppendLine((ok ? "OK   " : "FAIL ") + name + "  → " + got); }

    static int Main(string[] a)
    {
        // 1) 맵 이름에서 앞번호 읽기
        Ok("흉노족5-2 앞번호 5", MapOcr.FloorOf("흉노족5-2") == 5, MapOcr.FloorOf("흉노족5-2"));
        Ok("흉노족5-20 앞번호 5", MapOcr.FloorOf("흉노족5-20") == 5, MapOcr.FloorOf("흉노족5-20"));
        Ok("흉노족 5 - 2 (띄어쓰기) 앞번호 5", MapOcr.FloorOf("흉노족 5 - 2") == 5, MapOcr.FloorOf("흉노족 5 - 2"));
        Ok("흉노족l-2 (l=1) 앞번호 1", MapOcr.FloorOf("흉노족l-2") == 1, MapOcr.FloorOf("흉노족l-2"));
        Ok("흉노족2 앞번호 없음", MapOcr.FloorOf("흉노족2") == 0, MapOcr.FloorOf("흉노족2"));
        Ok("동부여비밀세작의집2 앞번호 없음", MapOcr.FloorOf("동부여비밀세작의집2") == 0, MapOcr.FloorOf("동부여비밀세작의집2"));
        Ok("흉노족2 굴 번호는 그대로 2", MapOcr.Parse("흉노족2") == 2, MapOcr.Parse("흉노족2"));
        Ok("배운 이름 흉노족5- → 5", MapOcr.FloorDigits("흉노족5-") == "5", MapOcr.FloorDigits("흉노족5-"));
        Ok("배운 이름 흉노족 → 없음", MapOcr.FloorDigits("흉노족") == "", MapOcr.FloorDigits("흉노족"));

        // 2) 코드·표시
        Ok("5-2 코드 5002", StageCode.Make(5, 2) == 5002, StageCode.Make(5, 2));
        Ok("앞번호 없으면 그대로", StageCode.Make(0, 2) == 2, StageCode.Make(0, 2));
        Ok("표시 5-20", StageCode.Label(5020) == "5-20", StageCode.Label(5020));
        Ok("표시 2", StageCode.Label(2) == "2", StageCode.Label(2));

        // 3) 빌드목록: 예전처럼 숫자만 / 앞번호까지
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        File.WriteAllText(Path.Combine(dir, "빌드목록.txt"),
            "[흉노족 / 숫자만]\r\n2=가\r\n3=나\r\n20=다\r\n\r\n" +
            "[흉노족 / 앞번호]\r\n2=흉노2\r\n3=흉노3\r\n5-2=오이\r\n5-3=오삼\r\n5-20=오이공\r\n", new UTF8Encoding(true));
        BuildData.Load();
        GroundDef g = BuildData.FindGround("흉노족");
        BuildDef plain = g.Find("숫자만"), fl = g.Find("앞번호");
        Ok("숫자만 빌드: 흉노족2 맞음", plain.Has(2) && plain.Get(2) == "가", plain.Get(2));
        Ok("숫자만 빌드: 흉노족5-2 도 맞음 (예전과 같음)", plain.Has(5002) && plain.Get(5002) == "가", plain.Get(5002));
        Ok("숫자만 빌드: 5-2 다음은 5-3", plain.NextStage(5002) == 5003, StageCode.Label(plain.NextStage(5002)));
        Ok("숫자만 빌드: 5-3 다음은 5-20", plain.NextStage(5003) == 5020, StageCode.Label(plain.NextStage(5003)));
        Ok("숫자만 빌드: 2 다음은 3", plain.NextStage(2) == 3, plain.NextStage(2));
        Ok("숫자만 빌드: 5-20 은 마지막", plain.NextStage(5020) == -1, plain.NextStage(5020));
        Ok("앞번호 빌드로 표시됨", fl.Floored && !plain.Floored, fl.Floored);
        Ok("앞번호 빌드: 흉노족2 → 흉노2", fl.Get(2) == "흉노2", fl.Get(2));
        Ok("앞번호 빌드: 흉노족5-2 → 오이 (흉노2 아님)", fl.Get(5002) == "오이", fl.Get(5002));
        Ok("앞번호 빌드: 흉노족6-2 는 없음", !fl.Has(6002), fl.Has(6002));
        Ok("앞번호 빌드: 흉노족20 은 없음 (5-20만 있음)", !fl.Has(20), fl.Has(20));
        Ok("앞번호 빌드: 3 다음은 5-2", fl.NextStage(3) == 5002, StageCode.Label(fl.NextStage(3)));
        Ok("앞번호 빌드: 5-3 다음은 5-20", fl.NextStage(5003) == 5020, StageCode.Label(fl.NextStage(5003)));
        Ok("글자 인식용: 20 은 있을 수 있는 굴", fl.HasX(20) && !fl.HasX(7), fl.HasX(20));

        // 4) 사냥 기록: 숫자만 빌드(2~20)로 5-x 를 돌 때 바퀴 세기
        var s = new HuntSession();
        DateTime t = new DateTime(2026, 12, 7, 10, 0, 0);
        s.Begin(t, plain.FullName, plain.Min, plain.Max, plain.Has, 5002, 1000);
        s.OnStage(t.AddMinutes(1), 5003, 2000);
        s.OnStage(t.AddMinutes(2), 5020, 3000);
        s.OnStage(t.AddMinutes(3), 5002, 4000);
        Ok("5-20 → 5-2 이면 다음 바퀴", s.Laps.Count == 2 && s.LapsDone == 1, s.Laps.Count);
        Ok("첫 바퀴는 처음부터 (5-2부터라 '부터' 안 붙음)", !s.Laps[0].FromMiddle, s.Laps[0].FromMiddle);
        Ok("굴 이름 5-2굴", HuntSession.StageName(5002) == "5-2굴", HuntSession.StageName(5002));
        Ok("굴 이름 2굴", HuntSession.StageName(2) == "2굴", HuntSession.StageName(2));
        Ok("기록 읽기 5-2굴 → 5002", HuntSession.ParseStageName("5-2굴") == 5002, HuntSession.ParseStageName("5-2굴"));
        Ok("기록 읽기 9굴 → 9 (예전 기록)", HuntSession.ParseStageName("9굴") == 9, HuntSession.ParseStageName("9굴"));
        Ok("기록 읽기 이동·기타 → -1", HuntSession.ParseStageName("이동·기타") == -1, HuntSession.ParseStageName("이동·기타"));
        string lines = HuntFile.DetailLines(s, t.AddMinutes(4), 5000);
        Ok("기록 줄에 5-2굴·5-20굴 따로", lines.Contains("굴 | 5-2굴") && lines.Contains("굴 | 5-20굴"), lines.Replace("\r\n", " / "));

        // 5) 굴 그림 찾기
        string gd = StagePics.GroundDir("흉노족");
        Directory.CreateDirectory(gd);
        File.WriteAllText(Path.Combine(gd, "2.png"), "x");
        File.WriteAllText(Path.Combine(gd, "5-3굴.png"), "x");
        Ok("흉노족2 → 2.png", Path.GetFileName(StagePics.Find("흉노족", 2, true) ?? "") == "2.png", StagePics.Find("흉노족", 2, true));
        Ok("흉노족5-3 → 5-3굴.png", Path.GetFileName(StagePics.Find("흉노족", 5003, false) ?? "") == "5-3굴.png", StagePics.Find("흉노족", 5003, false));
        Ok("숫자만 빌드: 5-2 그림 없으면 2.png", Path.GetFileName(StagePics.Find("흉노족", 5002, true) ?? "") == "2.png", StagePics.Find("흉노족", 5002, true));
        Ok("앞번호 빌드: 5-2 그림 없으면 안 띄움", StagePics.Find("흉노족", 5002, false) == null, StagePics.Find("흉노족", 5002, false));

        log.AppendLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
        File.WriteAllText(a[0], log.ToString(), new UTF8Encoding(true));
        return fail;
    }
}
