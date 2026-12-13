using System; using System.Text; using System.IO; using BuildAlimi;
class T {
  static int fail = 0; static StringBuilder log = new StringBuilder();
  static void Eq(string name, object got, object exp) { bool ok = Equals(got, exp); if (!ok) fail++; log.AppendLine((ok ? "OK   " : "FAIL ") + name + " → " + got + (ok ? "" : "  (기대 " + exp + ")")); }
  static void Feed(ExpTracker t, long v, int n) { for (int i = 0; i < n; i++) t.Feed(v); }
  static void FeedO(ExpTracker t, long v, int n) { for (int i = 0; i < n; i++) t.Feed(v, false); }
  static int Main(string[] a) {
    Eq("73억 표시", ExpOcr.Korean(7347681815), "73억 4768만");
    Eq("3억 표시", ExpOcr.Korean(312300000), "3억 1230만");
    Eq("딱 1억", ExpOcr.Korean(100000000), "1억");
    Eq("5만", ExpOcr.Korean(52340), "5만");
    Eq("1만 미만", ExpOcr.Korean(9999), "9,999");
    Eq("숫자 변환 O·l", ExpOcr.ToNumber("73O7l8"), "730718");

    var t = new ExpTracker();
    t.Feed(1000000); Eq("1번 읽으면 아직 인정 안 함", t.Current, -1L);
    t.Feed(1000000); Eq("2번 연속이면 인정", t.Current, 1000000L);
    t.Begin(); Eq("시작값", t.Start, 1000000L);
    Feed(t, 1005000, 2); Eq("획득 5000", t.Gained, 5000L);
    t.Feed(9005000); Feed(t, 1006000, 2); Eq("한 번 튄 오인식 무시", t.Gained, 6000L);
    Feed(t, 9006000, 2); Eq("큰 점프 2번은 아직 무시", t.Current, 1006000L);
    Feed(t, 1007000, 2); Eq("다시 정상", t.Gained, 7000L);
    t.End(); Feed(t, 1990000, 3); Eq("종료 후 읽은 값은 획득에 안 들어감", t.Gained, 7000L);
    var u = new ExpTracker(); u.Begin(); Eq("값 모르고 시작", u.Start, -1L);
    Feed(u, 5000, 2); Eq("첫 인정값이 시작값", u.Start, 5000L); Eq("시작 직후 획득 0", u.Gained, 0L);

    // 실제 사례 재현: 95억대에서 OCR이 앞자리/끝자리를 빼먹고 읽음
    var r = new ExpTracker();
    Feed(r, 9500000000, 2); r.Begin();
    for (int i = 0; i < 8; i++) { r.Feed(951444790, false); r.Feed(514447908, false); Feed(r, 9514447908, 2); }
    Eq("오인식 섞여도 정상값 인정", r.Current, 9514447908L);
    FeedO(r, 951444790, 5); Eq("끝자리 빠진 값 5번 연속(OCR)도 무시", r.Current, 9514447908L);
    FeedO(r, 514447908, 9); Eq("앞자리 빠진 값 9번 연속도 무시", r.Current, 9514447908L);
    Eq("획득량 정상 (1444만)", r.Gained, 14447908L);
    // 혹시 잘못된 값이 인정돼도, 다시 맞게 읽히면 획득량이 정상으로 돌아옴
    Feed(r, 9400000000, 3); Eq("감소 오인식 인정됨", r.Current, 9400000000L);
    Feed(r, 9520000000, 3); Eq("다시 정상값 → 획득 2000만 (부풀지 않음)", r.Gained, 20000000L);
    // 자릿수 진짜로 바뀜 (99억 → 100억)은 10번 연속이면 인정
    var d = new ExpTracker(); Feed(d, 9999000000, 2); Feed(d, 10001000000, 10); Eq("자릿수 넘어가는 진짜 증가", d.Current, 10001000000L);

    // 사냥 중(값이 계속 오름)에 자릿수가 바뀌어도 인정
    var e = new ExpTracker(); Feed(e, 9999000000, 2); e.Begin();
    for (int i = 0; i < 12; i++) e.Feed(10000500000 + i * 300000L);
    Eq("계속 오르는 중 자릿수 넘어감", e.Current, 10000500000 + 11 * 300000L);
    // 창을 내렸을 때 엉뚱한 값이 인정돼도, 사냥 중 계속 오르는 진짜 값으로 돌아옴
    var w = new ExpTracker(); Feed(w, 7347681815, 2); w.Begin();
    Feed(w, 123456, 30); Eq("사냥 중 자릿수 줄어든 값 30번 연속도 무시", w.Current, 7347681815L);
    Eq("획득 0으로 안 떨어짐", w.Gained, 0L);
    long last = 0;
    for (int i = 0; i < 32; i++) { last = 7348000000 + i * 400000L; w.Feed(last); }
    Eq("계속 오르는 진짜 값으로 회복", w.Current, last);
    Eq("획득량 정상", w.Gained, last - 7347681815);
    // 오르는 중에 끝자리 빠진 오인식이 끼면 그 줄기는 끊김 (인정 안 함)
    var m = new ExpTracker(); Feed(m, 9514447908, 2);
    for (int i = 0; i < 20; i++) m.Feed(951444790 + i * 40L, false);
    Eq("OCR로 끝자리 빠진 채 오르는 값 20번도 무시", m.Current, 9514447908L);
    // 200억대에서 맨 앞 2가 잘려 98억으로 읽혀도 획득 유지
    var c = new ExpTracker(); Feed(c, 29800000000, 2); c.Begin(); Feed(c, 29850000000, 2);
    Feed(c, 9850000000, 40); Eq("앞자리 잘린 98억 40번 무시", c.Current, 29850000000L);
    Eq("획득 5천만 유지", c.Gained, 50000000L);
    Feed(c, 29900000000, 2); Eq("다시 제대로 읽히면 이어서", c.Gained, 100000000L);
    // 500억 넘는 값은 늘 무시
    var x = new ExpTracker(); Feed(x, 49000000000, 2); Feed(x, 490000000001, 40); Eq("500억 넘는 값 무시", x.Current, 49000000000L);
    Feed(x, 50000000000, 3); Eq("딱 500억은 인정", x.Current, 50000000000L);
    // 사냥 중 캐릭 바꿈 (자릿수 줄어듦) → 그 사냥에선 무시, 다시 시작하면 새 값으로
    var k = new ExpTracker(); Feed(k, 7000000000, 2); k.Begin(); Feed(k, 7100000000, 2);
    Feed(k, 1710000, 12); Eq("사냥 중엔 무시", k.Current, 7100000000L);
    k.End(); k.Begin(); Eq("다시 시작하면 바뀐 캐릭 값이 시작값", k.Start, 1710000L);
    Feed(k, 1810000, 2); Eq("새 캐릭 획득", k.Gained, 100000L);
    // 사냥 안 할 땐 자릿수 줄어도 그대로 받아들임
    var q = new ExpTracker(); Feed(q, 7000000000, 2); Feed(q, 1710000, 30); Eq("사냥 전 캐릭 바꿈 인정", q.Current, 1710000L);

    File.WriteAllText(a[0], log.ToString() + (fail == 0 ? "ALL PASS" : fail + " FAIL"), new UTF8Encoding(true));
    return fail;
  }
}