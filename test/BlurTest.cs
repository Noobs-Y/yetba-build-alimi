using System;
using System.Drawing;
using System.IO;
using System.Text;
using BuildAlimi;

// 전체창모드로 늘어나 번진 글자: "0"이 "|〕" 두 조각으로 갈라져 흉노족20 → 21 로 읽던 문제
// 사용: BlurTest.exe <samples 폴더> <결과.txt>
class BlurTest
{
    static int fail = 0; static StringBuilder log = new StringBuilder();
    static void Ok(string name, bool ok, object got) { if (!ok) fail++; log.AppendLine((ok ? "OK   " : "FAIL ") + name + "  → " + got); }

    static int Main(string[] a)
    {
        string err; MapOcr.Init(out err);
        MapShape.FilePath = Path.Combine(Path.GetTempPath(), "맵모양학습_blurtest.txt");
        if (File.Exists(MapShape.FilePath)) File.Delete(MapShape.FilePath);
        MapShape.Reset();
        using (var b = new Bitmap(Path.Combine(a[0], "흉노족20_번짐_21로오인식.png")))
        {
            string cols = MapShape.DescribeColumns(b);
            int n = cols.Split('[').Length - 1;
            Ok("칸 5개 (흉·노·족·2·0, 0이 안 갈라짐)", n == 5, cols);
            var cands = MapOcr.ReadAll(b);
            var sb = new StringBuilder();
            foreach (OcrCandidate c in cands) sb.Append(c.Text + "→" + c.Stage + "  ");
            // 지금 11굴로 잘못 표시 중이던 상황 그대로 (cur 11, next 12)
            OcrResultInfo d = MapOcr.Decide(cands, 11, 12, delegate(int s) { return s >= 1 && s <= 20; });
            Ok("투표 결과 20", d.Stage == 20, d.Stage + "  /  " + sb);
            int fixedStage = MapOcr.CorrectToNext(d.Stage, d.Digits, 11, 12, d.Stage >= 1 && d.Stage <= 20);
            Ok("11굴로 되돌리지 않음", fixedStage == 20, fixedStage);
        }
        using (var b = new Bitmap(Path.Combine(a[0], "흉노족19_번짐_11로오인식.png")))
        {
            string cols = MapShape.DescribeColumns(b);
            Ok("19: 칸 5개 (9가 안 갈라짐)", cols.Split('[').Length - 1 == 5, cols);
            var cands = MapOcr.ReadAll(b);
            OcrResultInfo d = MapOcr.Decide(cands, 11, 12, delegate(int s) { return s >= 1 && s <= 20; });
            int fixedStage = MapOcr.CorrectToNext(d.Stage, d.Digits, 11, 12, d.Stage >= 1 && d.Stage <= 20);
            Ok("19: 11굴 표시 중에도 19로 읽음", fixedStage == 19, d.Stage + " → " + fixedStage);
        }
        // 모양 비교: 획 하나 다른 숫자(16 ↔ 15/19)를 배운 적 있는 굴 번호로 착각하지 않아야 함
        MapShape.Reset();
        using (var b19 = new Bitmap(Path.Combine(a[0], "흉노족19_번짐_11로오인식.png")))
        using (var b20 = new Bitmap(Path.Combine(a[0], "흉노족20_번짐_21로오인식.png")))
        using (var b16 = new Bitmap(Path.Combine(a[0], "흉노족16_번짐_15로오인식.png")))
        {
            MapShape.Learn(b19, "19", "흉노족"); MapShape.Learn(b20, "20", "흉노족");
            MapShapeResult r = MapShape.Read(b16);
            Ok("16을 아직 안 배웠으면 모양으로 못 읽음 (15·19로 착각 안 함)", r == null, r == null ? "못 읽음" : r.Digits);
            r = MapShape.Read(b19);
            Ok("배운 19는 모양으로 19", r != null && r.Stage == 19, r == null ? "못 읽음" : r.Digits + " 차이 " + r.Score.ToString("0.0"));
            r = MapShape.Read(b20);
            Ok("배운 20은 모양으로 20", r != null && r.Stage == 20, r == null ? "못 읽음" : r.Digits);
            MapShape.Learn(b16, "16", "흉노족");
            r = MapShape.Read(b16);
            Ok("16 배운 뒤엔 모양으로 16", r != null && r.Stage == 16, r == null ? "못 읽음" : r.Digits);
            // 저장했다 다시 읽어도 그대로
            MapShape.Learn(b16, "16", "흉노족");
            string saved = File.ReadAllText(MapShape.FilePath);
            Ok("굴 번호 모양 저장됨 (S|16)", saved.Contains("S|16|") && saved.Contains("S|19|"), saved.Length);
        }
        log.AppendLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
        File.WriteAllText(a[1], log.ToString(), new UTF8Encoding(true));
        return fail;
    }
}
