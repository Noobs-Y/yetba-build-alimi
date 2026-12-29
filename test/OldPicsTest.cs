using System; using System.IO; using System.Collections.Generic; using BuildAlimi;
// 다른 사용자 PC 업데이트 흉내: 예전 굴 그림 폴더에 새 gulgrim.zip 추가 → 새 알리미가 켜지며 예전 그림 정리
// 사용: 빈 폴더에서 OldPicsTest.exe <gulgrim.zip> <백업_옛바도구그림>  (exe 옆에 굴그림 폴더를 만듦)
class OldPicsTest
{
    static int bad; static void Ok(string n, bool ok, object x) { if (!ok) bad++; Console.WriteLine((ok ? "OK   " : "FAIL ") + n + "  " + x); }
    static int Main(string[] a)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        string root = StagePics.Root; if (Directory.Exists(root)) { Console.WriteLine("빈 폴더에서 돌리세요"); return 1; }
        int olds = 0;
        foreach (string f in Directory.GetFiles(a[1], "*", SearchOption.AllDirectories)) { string t = Path.Combine(root, Path.GetFileName(Path.GetDirectoryName(f)), Path.GetFileName(f)); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(f, t); olds++; }
        File.WriteAllText(Path.Combine(root, "흉노족\\3굴.jpg"), "내가 바꾼 그림"); File.WriteAllText(Path.Combine(root, "북방\\내메모.png"), "내 그림");
        Ok("새 그림이 없으면 아무것도 안 지움", OldPics.Clean(root) == 0, null);
        int add = Updater.AddPicsFromZip(File.ReadAllBytes(a[0]), root);
        Ok("새 그림 추가 (굴 113 + 제단 9·균열 40·갯바위 10 + 지도)", add >= 172 + 48, add);
        int n = OldPics.Clean(root); Ok("나눠 준 예전 그림만 지움", n == olds - 1, n + "/" + olds);
        Ok("내가 바꾼 그림은 남고 먼저 씀", File.ReadAllText(StagePics.Find("흉노족", 3, true)) == "내가 바꾼 그림" && File.Exists(Path.Combine(root, "북방\\내메모.png")), StagePics.Find("흉노족", 3, true));
        Ok("나머지는 새 그림", StagePics.Find("흉노족", 5002, false).EndsWith("5-2굴_40x40.jpg") && StagePics.Find("북방", 4, true).EndsWith("4굴_200x120.jpg"), null);
        Ok("제단은 예전 그림 그대로", StagePics.Find("제단", 2, true).EndsWith("제단\\2굴.png"), null);
        int miss = 0; foreach (WildMaps.Cave c in WildMaps.AllCaves()) if (c.File != "선장의방" && c.Ground != "레이드") { string s = c.File.Replace("굴", ""); int code = s.StartsWith("5-") ? 5000 + int.Parse(s.Substring(2)) : int.Parse(s); if (StagePics.Find(c.Ground, code, false) == null) { miss++; Console.WriteLine("  " + c.Ground + c.File); } }
        Ok("번호 있는 굴 모두 그림 나옴", miss == 0, null);
        Ok("두 번째 켤 때는 할 일 없음", OldPics.Clean(root) == 0, null);
        Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAIL"); return bad;
    }
}
