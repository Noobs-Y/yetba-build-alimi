using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BuildAlimi;

class CorrectTest
{
    static int fail = 0;
    static StringBuilder log = new StringBuilder();
    static bool Valid(int s) { return s >= 2 && s <= 20; } // 흉노족처럼 2~20굴

    // 프로그램과 같은 순서: 굴 번호 읽기 → 투표 → 다음 굴 보정
    static int Pipeline(string[] ocrTexts, int cur, int next, out string info)
    {
        var cands = new List<OcrCandidate>();
        foreach (string t in ocrTexts) cands.Add(MapOcr.MakeCandidate(t));
        OcrResultInfo r = MapOcr.Decide(cands, cur, next, Valid);
        int got = r.Stage;
        if (cur >= 0) got = MapOcr.CorrectToNext(r.Stage, r.Digits, cur, next, Valid(r.Stage));
        info = "투표=" + r.Stage + "(" + r.Digits + (r.Weak ? ",글자" : "") + ")";
        return got;
    }

    static void Check(string ocr, int cur, int next, int expect) { CheckVote(new string[] { ocr }, cur, next, expect); }

    static void CheckVote(string[] ocrs, int cur, int next, int expect)
    {
        string info;
        int got = Pipeline(ocrs, cur, next, out info);
        bool ok = got == expect;
        if (!ok) fail++;
        log.AppendLine((ok ? "OK  " : "FAIL") + "  " + string.Join(" | ", ocrs) + "   현재=" + cur + " 다음=" + next + "  " + info + " → " + got + "  기대=" + expect);
    }

    static int Main(string[] args)
    {
        log.AppendLine("── 정상 인식");
        Check("흉노족5-11", 10, 11, 11);
        Check("흘노족5-2", -1, -1, 2);
        Check("동부여비밀세작의집2", 1, 2, 2);
        Check("등부며비텔세작의집2", -1, -1, 2);
        Check("동부여비밀세작의집12", 11, 12, 12);
        Check("흉노족9", 8, 9, 9);

        log.AppendLine("── 숫자 없는 맵은 굴로 인식하면 안 됨");
        Check("연실ㄴ-11", -1, -1, -1);
        Check("연실ㄴ-11", 10, 11, -1);
        Check("연실ㄴ-ll", 10, 11, -1);
        Check("연실ㄴ-||", -1, -1, -1);
        Check("연실네", 10, 11, -1);
        Check("연실ㄴ11", -1, -1, -1);
        Check("마을-1", -1, -1, -1);
        Check("연실니l", 10, 11, -1);     // 니 뒤 l → 글자로만 된 1 → 지금/다음 굴 아님 → 인정 안 함
        Check("마을Oo", -1, -1, -1);
        Check("마을B", 17, 18, -1);

        log.AppendLine("── 굴 번호 자리의 l·I·| 는 1로 봄 (지금/다음 굴과 맞을 때만)");
        Check("흉노족Il", 10, 11, 11);
        Check("흉노족ll", 10, 11, 11);
        Check("흉노족Il", -1, -1, -1);    // 기준 굴 모르면 인정 안 함
        Check("흉노족1l", 10, 11, 11);    // 진짜 숫자 1 + l
        Check("흉노족l2", 11, 12, 12);
        Check("흉노족5-ll", 10, 11, 11);
        Check("흉노족5-1l", 10, 11, 11);
        Check("흉노족5-1O", 9, 10, 10);
        Check("흉노족1O", 9, 10, 10);
        Check("흉노족IB", 17, 18, 18);   // 실제 사례: 18을 IB로 읽음
        Check("흉노족1B", 17, 18, 18);
        Check("흉노족1B", -1, -1, 18);   // 진짜 숫자 1이 있으면 기준 없이도 인정
        Check("흉노족IB", -1, -1, -1);   // 글자로만 된 숫자 + 기준 모름 → 인정 안 함
        Check("흉노족5-IB", 17, 18, 18);
        Check("연실니B", 17, 18, -1);    // 숫자 없는 맵은 여전히 막힘

        log.AppendLine("── 투표 (여러 방식 중 많이 나온 값)");
        CheckVote(new string[] { "흉노족!」", "흘노족|긜", "흉노족I크", "흘노족닌", "흘노족9", "흉노족9" }, 8, 9, 9);
        CheckVote(new string[] { "흉노족70", "흘노족10", "흘노족10" }, 9, 10, 10);
        CheckVote(new string[] { "흉노족77", "흉노족11", "흘노족11" }, 10, 11, 11);
        CheckVote(new string[] { "흉노족72", "흉노족12", "흉노족12" }, 11, 12, 12);
        CheckVote(new string[] { "흉노족77", "흉노족Il" }, 10, 11, 11);  // 77(2점) vs Il(1점+다음 굴 1점) → 동점 → 다음 굴 우선 → 11
        CheckVote(new string[] { "흉노족77", "흉노족77", "흉노족Il" }, 10, 11, 77); // 77이 확실히 많으면 77 (보정도 안 됨)
        CheckVote(new string[] { "흉노족70", "흉노족!)" }, -1, -1, 70);  // 기준 없음 + 표 하나 → 그대로

        log.AppendLine("── 다음 굴 보정");
        Check("횽노족5-121", 10, 11, 11);
        Check("흉노족5-111", 10, 11, 11);
        Check("흉노족5-100", 9, 10, 10);
        Check("흉노족5-24", 3, 4, 4);
        Check("흉노족5-13", 3, 4, 13);
        Check("흉노족70", 9, 10, 10);     // 70: 10과 1글자, 9와 2글자 → 10

        log.AppendLine("── 애매하면 지금 굴 유지");
        Check("동부여비밀세작의집23", 2, 3, 2);
        Check("흉노족5-110", 10, 11, 10);
        Check("흉노족5-21", 20, -1, 20);
        Check("흉노족5-8", 5, 6, 8);

        log.AppendLine("── 기타");
        Check("흉노족5-10", 10, 11, 10);
        Check("흉노족5-121", -1, -1, 121);
        Check("흉노족5-2", 20, -1, 2);
        Check("흉노족5-2", 10, 11, 2);
        Check("흉노족", 10, 11, -1);
        Check("흉노족5111", 10, 11, -1);

        log.AppendLine("── 20굴을 2굴로 읽던 문제");
        Check("흉노족5-2ㅇ", 20, -1, 20);   // 0을 ㅇ으로
        Check("흉노족5-2D", 20, -1, 20);
        Check("흉노족5-2Q", 19, 20, 20);
        Check("흉노족5-2U", 20, -1, -1);    // 뒤에 모르는 글자 → 약한 표 → 지금 굴(20)과 달라서 버림
        CheckVote(new[] { "흉노족5-2U", "흉노족5-20", "흉노족5-20" }, 20, -1, 20);
        Check("흉노족5-2", 19, 20, 20);     // 다음 굴 보정
        bool t1 = MapOcr.IsTruncated(2, 20), t2 = MapOcr.IsTruncated(1, 12), t3 = MapOcr.IsTruncated(2, 3), t4 = MapOcr.IsTruncated(12, 2);
        if (!(t1 && t2 && !t3 && !t4)) fail++;
        log.AppendLine((t1 && t2 && !t3 && !t4 ? "OK   " : "FAIL ") + "앞자리만 읽힘 판단 (2/20, 1/12 예 · 2/3, 12/2 아니오)");
        // 맵 이름 모양으로 숫자 칸이 2개인데 OCR이 "2"만 읽음 → 자리 수 맞는 후보로 / 없으면 버림
        var cs = new List<OcrCandidate> { MapOcr.MakeCandidate("흉노족5-2"), MapOcr.MakeCandidate("흉노족5-2"), MapOcr.MakeCandidate("흉노족5-20") };
        OcrResultInfo ri = MapOcr.Decide(cs, 20, -1, Valid); MapOcr.FixDigitCount(ri, 2, Valid);
        if (ri.Stage != 20) fail++;
        log.AppendLine((ri.Stage == 20 ? "OK   " : "FAIL ") + "자리 수 보정: 2,2,20 + 숫자칸 2개 → " + ri.Stage);
        cs = new List<OcrCandidate> { MapOcr.MakeCandidate("흉노족5-2"), MapOcr.MakeCandidate("흉노족5-2") };
        ri = MapOcr.Decide(cs, 20, -1, Valid); MapOcr.FixDigitCount(ri, 2, Valid);
        if (ri.Stage != -1) fail++;
        log.AppendLine((ri.Stage == -1 ? "OK   " : "FAIL ") + "자리 수 안 맞음: 2,2 + 숫자칸 2개 → " + ri.Stage);

        log.AppendLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
        File.WriteAllText(args[0], log.ToString(), Encoding.UTF8);
        return fail;
    }
}
