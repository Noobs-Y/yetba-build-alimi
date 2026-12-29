using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Runtime.InteropServices; using System.Text; using BuildAlimi;
// 갯바위 이름 알아보기: 게임과 같은 점 글꼴로 그린 이름 (제1~제16, 여러 화면 크기). 사용: RockNameTest.exe [맵이름모양.txt 를 보여 줄 때 그 경로]
class RockNameTest {
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string face);
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint c); [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int m);
 static Bitmap Draw(string nm, double k, bool soft) {
  var b = new Bitmap((int)(200 * k), (int)(17 * k));
  using (var s = new Bitmap(200, 17)) {
   using (Graphics g = Graphics.FromImage(s)) { g.Clear(Color.FromArgb(18, 16, 14)); IntPtr dc = g.GetHdc(), ft = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 129, 0, 0, 3, 0, "굴림"), o = SelectObject(dc, ft); SetTextColor(dc, 0xFFFFFF); SetBkMode(dc, 1); TextOutW(dc, 40, 2, nm, nm.Length); SelectObject(dc, o); DeleteObject(ft); g.ReleaseHdc(dc); }
   using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = soft ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(s, 0, 0, b.Width, b.Height); } }
  return b; }
 static void Show(NameSig s) { for (int y = 0; y < s.H; y++) { var sb = new StringBuilder(); for (int x = 0; x < s.W; x++) sb.Append(s.V[y * s.W + x] > 0.5f ? '#' : '.'); Console.WriteLine(sb); } }
 static string Id(NameSig s, out float d) { return MapNames.Identify(s, out d) ?? "모름"; }
 static float near = 1f; static float Rock(NameSig q) { float m = 1f; foreach (string r in MapNameDefaults.Rows) if (r.StartsWith("끝:갯바위")) m = Math.Min(m, MapNames.Diff(NameSig.Decode(r), q)); return m; }
 static int Main(string[] a) {
  Console.OutputEncoding = Encoding.UTF8; MapNames.ResetForTest(true); int bad = 0, n = 0, skip = 0; float d;
  if (a.Length > 0 && File.Exists(a[0])) foreach (string l in File.ReadAllLines(a[0], Encoding.UTF8)) { var s = l.StartsWith("#") ? null : NameSig.Decode(l); if (s == null) continue; Console.WriteLine("배운 모양 " + s.Ground + " " + s.W + "칸, 기본 모양으로 보면: " + Id(s, out d) + " " + d.ToString("0.00")); Show(s);
   foreach (string nm in new[] { "가릉도갯바위", "제1가릉도갯바위", "제4가릉도갯바위" }) using (var b = Draw(nm + "3", 2.5, false)) { var q = MapNames.Extract(b); Console.WriteLine(nm + " " + q.W + "칸, 배운 모양과 차이 " + MapNames.Diff(s, q).ToString("0.00")); } }
  // 갯바위로 알아봐야 하는 이름
  foreach (double k in new[] { 1.5, 1.875, 2.0, 2.5, 2.8125, 3.0, 3.75 }) foreach (bool soft in new[] { false, true })
   foreach (string nm in new[] { "가릉도갯바위1", "제1가릉도갯바위1", "제2가릉도갯바위5", "제4가릉도갯바위1", "제7가릉도갯바위10", "제10가릉도갯바위7", "제13가릉도갯바위9", "제16가릉도갯바위2" })
    using (var b = Draw(nm, k, soft)) { if (MapOcr.Recognize(b, -1, -1, delegate(int z) { return z >= 0; }).Stage != int.Parse(nm.Substring(nm.LastIndexOf((char)0xC704) + 1))) { skip++; continue; } n++; string g = Id(MapNames.Extract(b), out d); if (g != "갯바위") { bad++; Console.WriteLine("FAIL " + nm + " " + k + (soft ? "배 번짐" : "배") + " → " + g + " " + d.ToString("0.00")); } }
  // 갯바위로 보면 안 되는 이름
  foreach (string nm in new[] { "제4가릉도유적1", "제4가릉도화산굴1", "제1폭염도유적3", "제3폭염도화산굴2", "제13폭염도제단4", "제2가릉도제단4", "흉노족7", "북방대초원3", "차원의균열5", "난파선2", "고양이굴3", "만리장성4", "가릉도주막", "가릉도", "해골왕의방", "흉가3", "제4가릉도서쪽바위2", "갯벌3", "바위3", "가릉도바위2", "제3가릉도갯벌4", "거북바위5", "폭염도주막", "용의다리2", "쥐굴4", "뱀굴6", "가릉도주막3", "큰바위3", "호랑이굴2" }) foreach (double k in new[] { 1.5, 1.875, 2.0, 2.5, 3.0 }) foreach (bool soft in new[] { false, true })
   using (var b = Draw(nm, k, soft)) { n++; string g = Id(MapNames.Extract(b), out d); near = Math.Min(near, Rock(MapNames.Extract(b))); if (g == "갯바위") { bad++; Console.WriteLine("FAIL " + nm + " → 갯바위 " + d.ToString("0.00")); } }
  if (a.Length > 0 && Directory.Exists(a[0])) { int c = 0; foreach (string f in Directory.GetFiles(a[0], "맵_*.png")) using (var b = new Bitmap(f)) { c++; float r = Rock(MapNames.Extract(b)); near = Math.Min(near, r); if (r <= MapNames.SameMax) { bad++; Console.WriteLine("FAIL 화면 " + Path.GetFileName(f) + " " + r); } } Console.WriteLine("실제 화면 " + c + "장"); }
  Console.WriteLine((bad == 0 ? "ALL PASS " : "FAIL " + bad + " / ") + n + ", 번호를 못 읽어 뺀 것 " + skip + ", 다른 이름 중 가장 닮은 값 " + near.ToString("0.00") + " (0.35 이하면 갯바위로 봄)"); return bad; } }
