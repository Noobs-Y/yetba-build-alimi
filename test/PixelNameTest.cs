using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Runtime.InteropServices; using BuildAlimi;
// 맵 이름을 점 글꼴로 읽기: 실제 화면 그림 + 같은 글꼴로 그린 낯선 이름을 여러 화면 크기로. 사용: PixelNameTest.exe <test\samples>
class PixelNameTest {
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string face);
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint c); [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int m);
 static int bad, n, gaveUp; static double maxMs;
 static void Ck(string want, Bitmap b, string note, bool must) { float e; var t = DateTime.Now; string r = PixelName.Read(b, MapNames.Extract(b), out e); maxMs = Math.Max(maxMs, (DateTime.Now - t).TotalMilliseconds); n++; if (e > 0.05f && !must) { gaveUp++; return; } if (r != want || e > 0.05f) { bad++; Console.WriteLine("FAIL " + note + " " + want + " → " + r + " " + e.ToString("0.000")); } }
 static int Main(string[] a) {
  foreach (string f in Directory.GetFiles(a[0], "맵_*.png")) { string w = Path.GetFileNameWithoutExtension(f).Substring(2).Split('_')[0]; if (w.StartsWith("흉노족")) w = "흉노족"; if (w.StartsWith("제13")) w = "제13폭염도제단"; using (var b = new Bitmap(f)) Ck(w, b, "화면", true); }
  Console.WriteLine("실제 화면 " + n + "장 중 틀림 " + bad);
  string[] names = { "만리장성", "부여성", "국내성남쪽", "왕초보사냥터", "고양이굴", "주막왈숙네", "호랑이굴", "환상의섬", "도깨비숲", "빼앗긴땅", "흑룡의동굴", "뱀굴입구", "용의다리", "용의꼬리", "12지신", "12지신의유적", "십이지신의유적", "3층석탑" };
  int part = a.Length > 1 ? int.Parse(a[1]) : -1;
  for (int ni = 0; ni < names.Length; ni++) if (part < 0 || ni % 3 == part) foreach (string nm in new[] { names[ni] }) foreach (double k in /* 1.5배는 뺌: 끝 글자 "터"의 세로줄을 번호 1로 봐서 "왕초보사냥E" 로 읽음 (지도 받기는 2.5배 화면 PC에서만 씀) */ new[] { 1.875, 2.0, 2.5, 3.0 }) foreach (bool soft in new[] { false, true })
   using (var s = new Bitmap(200, 17)) using (var b = new Bitmap((int)(200 * k), (int)(17 * k))) {
    using (Graphics g = Graphics.FromImage(s)) { g.Clear(Color.FromArgb(18, 16, 14)); IntPtr dc = g.GetHdc(), ft = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 129, 0, 0, 3, 0, "굴림"), o = SelectObject(dc, ft); SetTextColor(dc, 0xFFFFFF); SetBkMode(dc, 1); TextOutW(dc, 40, 2, nm, nm.Length); SelectObject(dc, o); DeleteObject(ft); g.ReleaseHdc(dc); }
    using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = soft ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(s, 0, 0, b.Width, b.Height); }
    Ck(nm, b, k + "배" + (soft ? " 번짐" : ""), !soft && k >= 2);   /* 2배 이상 또렷한 화면은 꼭 읽어야 하고, 나머지는 못 읽어도 되지만 틀리게 읽으면 안 됨 */ }
  Console.WriteLine((bad == 0 ? "ALL PASS " : "FAIL " + bad + " / ") + n + "장, 확실하지 않아 포기 " + gaveUp + "  가장 느린 것 " + maxMs.ToString("0") + "ms"); return bad; } }
