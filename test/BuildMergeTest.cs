using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BuildAlimi;

// 업데이트 때 새 기본 빌드만 덧붙이는지 테스트
// 사용법: BuildMergeTest.exe  (임시 폴더만 씀)
class BuildMergeTest
{
    static int fails = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static int Main()
    {
        string f = Path.Combine(Path.GetTempPath(), "merge_test_빌드목록.txt");
        string defaults = "# 머리말\r\n\r\n[흉노족 / 태성빌드]\r\n2=a\r\n\r\n[제단 / 촙태성빌드]\r\n1=b\r\n\r\n[북방 / 북방]\r\n1=1굴\r\n";
        // 사용자가 태성빌드 내용을 바꿔 둔 상태 (안 건드려야 함), 띄어쓰기 다른 헤더도 같은 빌드로 봄
        string mine = "# 내 목록\r\n[흉노족/태성빌드]\r\n2=내가 바꾼 내용\r\n";
        File.WriteAllText(f, mine, Encoding.GetEncoding(949)); // ANSI 저장된 파일도

        List<string> a1 = BuildData.AddMissingDefaults(f, defaults);
        string t1 = File.ReadAllText(f, Encoding.UTF8);
        Check("없는 빌드 2개 추가", a1.Count == 2 && a1[0] == "제단 / 촙태성빌드" && a1[1] == "북방 / 북방", string.Join(",", a1.ToArray()));
        Check("내 내용 그대로", t1.Contains("2=내가 바꾼 내용") && !t1.Contains("2=a"), "");
        Check("추가 기록 줄", t1.Contains(BuildData.AddedMark), "");

        List<string> a2 = BuildData.AddMissingDefaults(f, defaults);
        Check("두 번째는 추가 없음", a2.Count == 0 && File.ReadAllText(f, Encoding.UTF8) == t1, a2.Count.ToString());

        // 사용자가 북방 빌드를 지워도 다시 안 생김
        string t3 = t1.Replace("[북방 / 북방]\r\n1=1굴\r\n", "");
        File.WriteAllText(f, t3, new UTF8Encoding(true));
        List<string> a3 = BuildData.AddMissingDefaults(f, defaults);
        Check("지운 빌드 다시 안 생김", a3.Count == 0 && !File.ReadAllText(f, Encoding.UTF8).Contains("[북방 / 북방]"), a3.Count.ToString());

        // 파일 없으면 아무것도 안 함
        File.Delete(f);
        Check("파일 없으면 그대로", BuildData.AddMissingDefaults(f, defaults).Count == 0 && !File.Exists(f), "");

        // exe에 넣은 실제 기본 빌드목록: 예전 기본(흉노족 2개 + 제단 태성)을 쓰던 사람에게 촙태성·북방이 붙어야 함
        string old = "[흉노족 / 태성빌드]\r\n2=x\r\n[흉노족 / 검성빌드]\r\n2=x\r\n[제단 / 태성빌드]\r\n1=x\r\n";
        File.WriteAllText(f, old, new UTF8Encoding(true));
        List<string> a4 = BuildData.AddMissingDefaults(f, BuildData.Default);
        Check("실제 기본값 → 촙태성·북방·균열 2·레이드·난파선·유적·갯바위·화산굴 2 추가", a4.Count == 10 && a4.Contains("제단 / 촙태성빌드") && a4.Contains("북방 / 북방")
            && a4.Contains("균열 / 두방컷") && a4.Contains("균열 / 네방컷") && a4.Contains("레이드 / 레이드") && a4.Contains("난파선 / 난파선") && a4.Contains("유적 / 유적")
            && a4.Contains("갯바위 / 갯바위") && a4.Contains("화산굴 / 검황빌드") && a4.Contains("화산굴 / 귀검빌드"), string.Join(",", a4.ToArray()));
        File.Delete(f);

        // 굴 그림 zip: 내 1굴.png가 있으면 받은 1굴.jpg는 안 넣고, 없는 2굴.jpg만 넣음
        string root = Path.Combine(Path.GetTempPath(), "merge_test_굴그림");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(Path.Combine(root, "북방"));
        File.WriteAllBytes(Path.Combine(root, "북방", "1굴.png"), new byte[] { 1 });
        byte[] zip;
        using (var ms = new MemoryStream())
        {
            using (var za = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                foreach (string n in new[] { "굴그림/북방/1굴.jpg", "굴그림/북방/2굴.jpg" })
                    using (Stream s = za.CreateEntry(n).Open()) s.WriteByte(2);
            zip = ms.ToArray();
        }
        int addedPics = Updater.AddPicsFromZip(zip, root);
        Check("같은 굴 그림 두 벌 안 만듦", addedPics == 1 && !File.Exists(Path.Combine(root, "북방", "1굴.jpg")) && File.Exists(Path.Combine(root, "북방", "2굴.jpg")), addedPics + "장");
        Directory.Delete(root, true);
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
