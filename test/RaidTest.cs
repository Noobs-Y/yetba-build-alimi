using System;
using System.Drawing;
using System.IO;
using BuildAlimi;

// 레이드(이름 맵) 테스트: 빌드목록 읽기 · 이름 맞추기 · 숫자 없는 맵 이름 글자 수
static class RaidTest
{
    static int fail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fail++; }

    static void Main()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        File.WriteAllText(Path.Combine(dir, "빌드목록.txt"),
            "[흉노족 / 태성빌드]\n2=a\n3=b\n\n[레이드 / 레이드]\n천상계제이계11=진백호왕\n해골왕의방=해골왕\n용왕용마의침소=진용왕용마\n", System.Text.Encoding.UTF8);
        BuildData.Load();
        GroundDef g = BuildData.FindGround("레이드");
        Check(g != null && g.Builds.Count == 1, "레이드 사냥터 읽음");
        BuildDef b = g.Builds[0];
        Check(b.Steps.Count == 3 && b.HasNamed, "이름 맵 3곳");
        var keys = new System.Collections.Generic.List<int>(b.Steps.Keys);
        Check(StageCode.Title(keys[0]) == "천상계제이계11" && StageCode.Title(keys[1]) == "해골왕의방" && StageCode.Title(keys[2]) == "용왕용마의침소", "순서 그대로");
        Check(b.Get(keys[1]) == "해골왕", "해골왕의방=해골왕");
        Check(b.NextStage(keys[0]) == keys[1] && b.NextStage(keys[1]) == keys[2] && b.NextStage(keys[2]) == -1, "다음 맵");
        Check(!b.HasX(1) && !b.HasX(0), "이름 맵이 숫자 굴로 안 잡힘");

        Check(b.MatchNamed(11, 6) == keys[0], "11 + 6글자 → 천상계제이계11");
        Check(b.MatchNamed(11, 5) == keys[0], "11 + 5글자(1 차이) → 천상계제이계11");
        Check(b.MatchNamed(11, 3) == -1, "흉노족11 은 아님");
        Check(b.MatchNamed(-1, 5) == keys[1], "숫자 없음 + 5글자 → 해골왕의방");
        Check(b.MatchNamed(-1, 7) == keys[2], "숫자 없음 + 7글자 → 용왕용마의침소");
        Check(b.MatchNamed(-1, 6) == -1, "6글자는 애매 → 안 고름");
        Check(b.MatchNamed(-1, 3) == -1, "폭염도(3글자) 는 아님");
        Check(b.MatchNamed(-1, -1) == -1, "글자 수 모름 → 안 고름");
        Check(b.MatchNamed(-2, 6) == -1, "5-11 처럼 앞번호 있으면 아님");

        BuildDef h = BuildData.FindGround("흉노족").Builds[0];
        Check(!h.HasNamed && h.MatchNamed(-1, 5) == -1, "보통 빌드는 영향 없음");
        Check(StageCode.Title(6) == "6굴" && StageCode.Title(5019) == "5-19굴", "숫자 굴 이름 그대로");
        Check(HuntSession.ParseStageName("해골왕의방") == keys[1] && HuntSession.ParseStageName("이동·기타") == -1 && HuntSession.ParseStageName("6굴") == 6, "기록 읽기");

        // 숫자 없는 맵 이름 글자 수 (실제 캡처)
        string sd = Path.Combine(Environment.CurrentDirectory, "test\\samples");
        using (Bitmap bm = new Bitmap(Path.Combine(sd, "맵_폭염도_숫자없음.png")))
        {
            int n = MapDigits.NameOnlyChars(bm);
            Check(n == 3, "폭염도 → 3글자 (" + n + ")");
        }
        using (Bitmap bm = new Bitmap(Path.Combine(sd, "맵_부여-고균도배선실_숫자없음.png")))
            Console.WriteLine("  (참고) 부여-고균도배선실 → " + MapDigits.NameOnlyChars(bm));
        using (Bitmap bm = new Bitmap(Path.Combine(sd, "맵_제13폭염도제단1.png")))
            Check(MapDigits.NameOnlyChars(bm) == -1, "끝이 숫자면 -1");
        // 흉노족5-19 에서 '흉노족'만 잘라 봄
        using (Bitmap bm = new Bitmap(Path.Combine(sd, "맵_흉노족5-19_스크린샷.png")))
        {
            var gs = MapDigits.Glyphs(bm);
            int cut = -1;
            for (int i = 0; i < gs.Count; i++) { float d, m; if (MapDigits.Classify(gs[i], out d, out m) == '5') { cut = gs[i].R.X - 2; break; } }
            if (cut > 0)
                using (Bitmap c = bm.Clone(new Rectangle(0, 0, cut, bm.Height), bm.PixelFormat))
                {
                    int n = MapDigits.NameOnlyChars(c);
                    Check(n == 3, "흉노족(숫자 잘라냄) → 3글자 (" + n + ")");
                }
            else Check(false, "흉노족5-19 에서 5를 못 찾음");
        }
        Console.WriteLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
        Environment.Exit(fail == 0 ? 0 : 1);
    }
}
