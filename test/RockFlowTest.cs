using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Runtime.InteropServices; using System.Text; using BuildAlimi;
// 갯바위 지도가 실제로 뜨는지 (알리미 화면까지): 게임과 같은 점 글꼴로 그린 이름 (제1~제16, 여러 화면 크기). exe 옆에 굴그림\갯바위 가 있어야 함
class RockFlowTest {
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
 const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
 static object G(object o, string n) { return typeof(MainForm).GetField(n, F).GetValue(o); }
 static void S(object o, string n, object v) { typeof(MainForm).GetField(n, F).SetValue(o, v); }
 static int bad;
 static void Walk(MainForm f, string label, GroundDef gr, BuildDef bld, string[] names, string before) {
  S(f, "curGround", gr); S(f, "curBuild", bld); S(f, "shownStage", -1); S(f, "candStage", -2); S(f, "autoGround", null);
  ((System.Collections.IDictionary)G(f, "nameCharTally")).Clear(); ((System.Collections.IDictionary)G(f, "namePending")).Clear();
  var on = typeof(MainForm).GetMethod("OnRecognized", F); Func<string, int, bool> step = delegate(string nm, int times) {
   for (int i = 0; i < times; i++) { var b = Draw(nm, 1.875, false); on.Invoke(f, new object[] { b, MapOcr.Recognize(b, -1, -1, delegate(int q) { return q >= 0; }) }); } return true; };
  if (before != null) step(before, 60);
  string miss = ""; int n = 0;
  foreach (string nm in names) for (int st = 1; st <= 10; st++) { step(nm + st, 5);   /* 10굴 → 1굴 은 4번 확인함 */ string p = (string)G(f, "picPath"); n++; if (p == null || !p.EndsWith("\\갯바위\\" + st + "굴.png")) miss += " " + nm + st; }
  if (miss != "") bad++; Console.WriteLine((miss == "" ? "OK   " : "FAIL ") + label + "  " + n + "곳" + (miss == "" ? "" : " 안 뜸:" + miss)); }
 [STAThread] static void Main(string[] a) {
  Console.OutputEncoding = Encoding.UTF8; MapNames.NoSave = true; MainForm.SnapDir = AppDomain.CurrentDomain.BaseDirectory; Theme.Init();
  var f = new MainForm(); var h = f.Handle; var ov = (OverlayForm)G(f, "overlay"); ov.Location = new Point(-6000, 400); ov.Show(); ov.Location = new Point(-6000, 400);
  S(f, "region", new Rectangle(792, 23, 460, 42)); S(f, "picShow", true); ((ToggleSwitch)G(f, "tSaveFail")).Checked = false; ((ToggleSwitch)G(f, "tVoice")).Checked = false;
  var gr = BuildData.FindGround("갯바위"); string[] all = { "가릉도갯바위", "제1가릉도갯바위", "제4가릉도갯바위", "제13가릉도갯바위" };
  foreach (string pc in new[] { "처음 쓰는 PC", "앞 번호 없는 이름만 배운 PC" }) {
   MapNames.ResetForTest(true); if (pc[0] == '앞') using (var b = Draw("가릉도갯바위3", 1.875, false)) MapNames.Add("갯바위", MapNames.Extract(b));
   Walk(f, pc + ", 빌드 고름", gr, gr.Builds[0], all, null); MapNames.ResetForTest(true); if (pc[0] == '앞') using (var b = Draw("가릉도갯바위3", 1.875, false)) MapNames.Add("갯바위", MapNames.Extract(b));
   Walk(f, pc + ", 빌드 고르고 다른 맵(고양이굴3)에 30초 있다 옴", gr, gr.Builds[0], all, "고양이굴3");
   Walk(f, pc + ", 빌드 안 고름", null, null, all, null); }
  Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAIL"); Environment.Exit(bad); } }