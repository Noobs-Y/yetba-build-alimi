using System; using System.IO; using System.Text; using BuildAlimi;
class FailLogTest { static int bad; static void Ok(string n, bool ok, object x) { if (!ok) bad++; Console.WriteLine((ok ? "OK   " : "FAIL ") + n + "  " + x); }
 static void Main() { Console.OutputEncoding = new UTF8Encoding(false); string dir = Path.Combine(Path.GetTempPath(), "alimi_faillog_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
  string f = Path.Combine(dir, "기록.txt");
  FailLog.Add(dir, "처음 줄\r\n"); Ok("작을 때는 그대로", File.ReadAllText(f) == "처음 줄\r\n", "");
  var sb = new StringBuilder(); int k = 0; while (sb.Length < 11000000) sb.Append("좌표 줄 번호 " + (k++) + " 못 읽음\r\n"); File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true)); long big = new FileInfo(f).Length;
  FailLog.Add(dir, "마지막 줄\r\n"); string[] l = File.ReadAllLines(f); long z = new FileInfo(f).Length;
  Ok("큰 파일은 1MB 로", z <= FailLog.Keep + 3 && z > FailLog.Keep - 200, big + " → " + z);
  Ok("줄 처음부터, 최근 것이 남음", l[0].StartsWith("좌표 줄 번호 ") && l[l.Length - 1] == "마지막 줄" && l[l.Length - 2] == "좌표 줄 번호 " + (k - 1) + " 못 읽음", l[0]);
  for (int i = 0; i < 30000; i++) if (i % 100 == 0) FailLog.Add(dir, new string('가', 10000) + "\r\n"); Ok("계속 써도 2MB 이하", new FileInfo(f).Length <= FailLog.Max, new FileInfo(f).Length);
  for (int i = 0; i < 230; i++) { string p = Path.Combine(dir, (i % 2 == 0 ? "좌표_" : "") + i + ".png"); File.WriteAllText(p, ""); File.SetLastWriteTime(p, DateTime.Now.AddMinutes(i - 500)); }
  FailLog.Add(dir, "x\r\n"); Ok("그림은 최근 200장", Directory.GetFiles(dir, "*.png").Length == 200 && !File.Exists(Path.Combine(dir, "29.png")) && File.Exists(Path.Combine(dir, "좌표_30.png")), ""); Ok("임시 파일 안 남음", !File.Exists(f + ".tmp"), "");
  Directory.Delete(dir, true); Console.WriteLine(bad == 0 ? "ALL PASS" : "실패 " + bad); } }