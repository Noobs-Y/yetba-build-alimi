using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Runtime.InteropServices; using System.Text; using BuildAlimi;
// 아무것도 배우지 않은 PC에서 모든 사냥터·지도가 뜨는지 (알리미 화면까지): 게임과 같은 점 글꼴로 그린 이름 (제1~제16, 여러 화면 크기). exe 옆에 굴그림 폴더 전체가 있어야 함. AllMapsTest.exe <배율> <어긋남 0~1> <0 사냥터 앞|1 사냥터 뒤|2 지도>  (배율: 1080 창 1.81, 1080 전체 1.94, 1200 전체 2.15, 1440 창 2.45, 1440 전체 2.58)
class AllMapsTest {
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string face);
 [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint c); [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int m);
 static Bitmap Draw(string nm, double k, bool soft) {
  var b = new Bitmap((int)(220 * k), (int)(17 * k));
  using (var s = new Bitmap(220, 17)) {
   using (Graphics g = Graphics.FromImage(s)) { g.Clear(Color.FromArgb(18, 16, 14)); IntPtr dc = g.GetHdc(), ft = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 129, 0, 0, 3, 0, "굴림"), o = SelectObject(dc, ft); SetTextColor(dc, 0xFFFFFF); SetBkMode(dc, 1); TextOutW(dc, 40, 2, nm, nm.Length); SelectObject(dc, o); DeleteObject(ft); g.ReleaseHdc(dc); }
   using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = soft ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(s, 0, 0, b.Width, b.Height); } }
  return b; }
 static void Show(NameSig s) { for (int y = 0; y < s.H; y++) { var sb = new StringBuilder(); for (int x = 0; x < s.W; x++) sb.Append(s.V[y * s.W + x] > 0.5f ? '#' : '.'); Console.WriteLine(sb); } }
 static string Id(NameSig s, out float d) { return MapNames.Identify(s, out d) ?? "모름"; }
 const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
 static object G(object o, string n) { return typeof(MainForm).GetField(n, F).GetValue(o); }
 static void S(object o, string n, object v) { typeof(MainForm).GetField(n, F).SetValue(o, v); }
 static double Ox, Oy;
 static Bitmap Real(string nm, double k) {
  using (var s = Draw(nm, 1, false)) { int W = (int)(220 * k), H = (int)(17 * k); var b = new Bitmap(W, H);
   for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { double on = 0; double x0 = (x + Ox) / k, x1 = (x + 1 + Ox) / k, y0 = (y + Oy) / k, y1 = (y + 1 + Oy) / k;
    for (int sy = (int)y0; sy < y1 && sy < 17; sy++) for (int sx = (int)x0; sx < x1 && sx < 220; sx++) if (s.GetPixel(sx, sy).R > 128) on += (Math.Min(x1, sx + 1) - Math.Max(x0, sx)) * (Math.Min(y1, sy + 1) - Math.Max(y0, sy));
    double f = on * k * k; int c = (int)Math.Round(16 + f * 239); b.SetPixel(x, y, Color.FromArgb(c, c, c)); }
   return b; } }
 static MainForm f; static System.Reflection.MethodInfo on; static double K; static int bad, n;
 static void Reset(string build) {
  MapNames.ResetForTest(true); GroundDef gr = build == null ? null : BuildData.FindGround(build);
  S(f, "curGround", gr); S(f, "curBuild", gr == null ? null : gr.Builds[0]); S(f, "shownStage", -1); S(f, "candStage", -2); S(f, "candCount", 0); S(f, "autoGround", null); S(f, "otherGround", null); S(f, "otherStage", -1);
  S(f, "wildPath", null); S(f, "wildSig", null); S(f, "wildLabel", null); S(f, "wildName", null); S(f, "wildRead", false); S(f, "wildCount", 0); S(f, "picPath", null);
  ((System.Collections.IDictionary)G(f, "nameCharTally")).Clear(); ((System.Collections.IDictionary)G(f, "namePending")).Clear(); }
 static string See(string nm, bool wait) {
  var b0 = Real(nm, K); for (int i = 0; i < 5; i++) { var b = (Bitmap)b0.Clone(); on.Invoke(f, new object[] { b, MapOcr.Recognize(b0, -1, -1, null) });
   if (wait) { var t0 = DateTime.Now; do { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(5); } while ((bool)G(f, "wildReading") && (DateTime.Now - t0).TotalSeconds < 8); } }
  typeof(MainForm).GetMethod("UpdatePic", F).Invoke(f, null); string p = (string)G(f, "picPath"); return p == null ? null : p.Substring(p.IndexOf("굴그림\\") + 4); }
 static void Row(string label, List<string[]> want, string build, bool wait) {
  Reset(build); string miss = ""; int m = 0; foreach (string[] w in want) { n++; string p = See(w[0], wait); if (p == null || !(p == w[1] || p.StartsWith(w[1] + ".") || p.StartsWith(w[1] + "_"))) { m++; if (m <= 12) miss += " " + w[0] + "→" + (p ?? "없음"); } }
  if (m > 0) bad++; Console.WriteLine((m == 0 ? "OK   " : "FAIL ") + label + " | " + (build == null ? "빌드 안 고름" : build + " 빌드") + "  " + (want.Count - m) + "/" + want.Count + miss); }
 [STAThread] static void Main(string[] a) {
  Console.OutputEncoding = Encoding.UTF8; K = double.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture); Ox = Oy = double.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture); int part = int.Parse(a[2]); MapNames.NoSave = true; MainForm.SnapDir = AppDomain.CurrentDomain.BaseDirectory; Theme.Init(); MapNames.Warm();
  f = new MainForm(); var h = f.Handle; var ov = (OverlayForm)G(f, "overlay"); ov.Location = new Point(-6000, 400); ov.Show(); ov.Location = new Point(-6000, 400); on = typeof(MainForm).GetMethod("OnRecognized", F);
  S(f, "region", new Rectangle(792, 23, 460, 42)); S(f, "picShow", true); ((ToggleSwitch)G(f, "tSaveFail")).Checked = false; ((ToggleSwitch)G(f, "tVoice")).Checked = false;
  var sets = new List<KeyValuePair<string, List<string[]>>>(); string[] pre = { "", "제1", "제2", "제3", "제4", "제5", "제6", "제7", "제8", "제9", "제10", "제11", "제12", "제13", "제14", "제15", "제16" };
  Action<string, string, string, int> add = delegate(string g, string label, string form, int max) { var l = new List<string[]>(); if (form.StartsWith("*")) { int st = 0; foreach (string p in pre) for (int k = 0; k < 2; k++) { st = st % max + 1; l.Add(new[] { p + form.Substring(1) + st, g + "\\" + st + "굴" }); } } else for (int st = 1; st <= max; st++) l.Add(new[] { form.Contains("00") ? form.Replace("00", st.ToString("00")) : form + st, g + "\\" + st + "굴" }); sets.Add(new KeyValuePair<string, List<string[]>>(g, l)); };
  add("제단", "", "*폭염도제단", 9); add("유적", "", "*폭염도유적", 10); add("화산굴", "", "*폭염도화산굴", 10); add("갯바위", "", "*가릉도갯바위", 10);
  add("흉노족", "", "흉노족", 20); add("북방", "", "북방대초원", 40); add("북방", "", "북방대초원00", 40); add("균열", "", "차원의균열", 40); add("난파선", "", "난파선", 10);
  var five = new List<string[]>(); for (int s = 2; s <= 20; s++) five.Add(new[] { "흉노족5-" + s, "흉노족\\5-" + s + "굴" }); sets.Add(new KeyValuePair<string, List<string[]>>("흉노족", five));
  if (part < 2) for (int si = part * 5; si < Math.Min(sets.Count, part * 5 + 5); si++) foreach (var s in new[] { sets[si] }) foreach (string b in new[] { null, s.Key, s.Key == "흉노족" ? "북방" : "흉노족", s.Key == "갯바위" ? "유적" : "갯바위" }) Row(s.Value[0][0] + "~", s.Value, b, false);
  if (part < 2) goto end; var named = new List<string[]> { new[] { "천상계제이계11", "레이드\\천상계제이계11" }, new[] { "해골왕의방", "레이드\\해골왕의방" }, new[] { "용왕용마의침소", "레이드\\용왕용마의침소" } };
  Row("레이드 방", named, "레이드", true); Row("선장의방", new List<string[]> { new[] { "난파선선장의방", "난파선\\선장의방" } }, null, true); Row("선장의방", new List<string[]> { new[] { "난파선선장의방", "난파선\\선장의방" } }, "난파선", true);
  named.RemoveAt(0); Row("레이드 방", named, null, true); Row("레이드 방", named, "흉노족", true);
  var maps = new List<string[]>(); foreach (string p in Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "굴그림\\지도"))) { string fn = Path.GetFileNameWithoutExtension(p); maps.Add(new[] { fn.Substring(0, fn.IndexOf('_')), "지도\\" + fn }); }
  foreach (string b in new[] { null, "흉노족", "갯바위", "유적", "레이드" }) { var l = maps; if (b == "레이드") { l = new List<string[]>(maps); l.RemoveAll(delegate(string[] x) { return x[0] == "천상계제이계11"; }); } Row("지도", l, b, true); }
  end: Console.WriteLine((bad == 0 ? "ALL PASS " : bad + " FAIL ") + n); Environment.Exit(bad); } }