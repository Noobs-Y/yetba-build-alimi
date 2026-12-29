using System; using BuildAlimi;
class NextExitTest { static int bad;
 static void Ok(string n, int got, int want) { if (got != want) bad++; Console.WriteLine((got == want ? "OK   " : "FAIL ") + n + "  " + got + " / " + want); }
 static int N(string g, int s) { return Portals.Toward(g, s, Portals.After(g, s)); }
 static void Main() { Console.OutputEncoding = new System.Text.UTF8Encoding(false);
  for (int i = 1; i <= 8; i++) Ok("화산굴 " + i, N("화산굴", i), i + 1);
  Ok("화산굴 9 (8굴 거쳐 10굴)", N("화산굴", 9), 8); Ok("화산굴 10 마지막", N("화산굴", 10), -1);
  for (int i = 1; i < 20; i++) Ok("흉노족 " + i, N("흉노족", i), i + 1);
  for (int i = 2; i < 20; i++) Ok("흉노족 5-" + i, N("흉노족", 5000 + i), 5001 + i);
  for (int i = 1; i < 40; i++) Ok("북방 " + i, N("북방", i), i + 1);
  for (int i = 1; i <= 7; i++) { int w = i + 1; if (i == 3) w = 5; Console.WriteLine("     유적 " + i + " → " + N("유적", i)); }
  for (int i = 1; i < 10; i++) Console.WriteLine("     난파선 " + i + " → " + N("난파선", i));
  Ok("빌드가 굴을 건너뜀 (유적 3 → 5)", Portals.Toward("유적", 3, 5), 5); Ok("모르는 사냥터", N("제단", 4), -1); Ok("사냥터 없음", N(null, 4), -1); Ok("굴 모름", N("화산굴", -1), -1); Ok("이름 맵", N("레이드", StageCode.NameCode("해골왕의방")), -1);
  Console.WriteLine(bad == 0 ? "ALL PASS" : "실패 " + bad); } }