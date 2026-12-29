using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BuildAlimi
{
    // ── 그림 없는 맵(빌드 목록에 없는 맵)에 가면 지도를 한 번만 받아 저장 ──
    //   만드는 사람 PC에서만 켜짐: exe 옆에 "지도받기.txt" 가 있을 때만. 이 파일은 배포에 넣지 말 것
    //   (모든 사용자가 사이트로 몰리면 안 됨. 다른 PC에서는 배포에 같이 든 굴그림\지도 그림만 쓰고 접속은 절대 안 함)
    //   배포에 넣기: 지도모으기.ps1 이 지도저장 그림을 굴그림\지도\맵이름_번호_가로x세로.jpg 로 옮김 (2026-12-28 옛바지지 허락받음)
    //   맵 이름 그림 → 점 글꼴로 글자 읽기(PixelName) → 옛바지지(oldbaram.com) 맵 검색 → 이름이 똑같은 맵 → 그림·칸 수 저장
    //   저장: exe 옆 지도저장\맵이름.png + 지도목록.txt (다음부터는 이름 모양으로 알아보고 바로 씀, 접속 안 함)
    //   사이트가 막으면(401·403·429·503) 피해 가지 않고 알리미를 다시 켤 때까지 접속 안 함
    static partial class WildMaps
    {
        public static string Dir = AppDomain.CurrentDomain.BaseDirectory;
        public static string Base = "https://oldbaram.com";
        public static int GapMs = 1500;                         // 요청 사이 쉬는 시간
        public static TimeSpan Rest = TimeSpan.FromMinutes(30); // 못 받은 맵을 다시 찾기까지
        const int MaxBytes = 8 * 1024 * 1024;
        const float MaxErr = 0.05f;                             // 안 맞는 점이 이보다 많으면 이름을 잘못 읽은 것으로 봄

        public class Item { public string Name, File, Page; public Size Tiles; public NameSig Sig; public string Label; public string Html; }
        

        static readonly object gate = new object();
        static List<Item> items;
        static readonly Dictionary<string, DateTime> fails = new Dictionary<string, DateTime>();   // 맵 이름 → 못 받은 때
        static bool busy, blocked;
        static bool? on;
        static List<Item> pack;                                 // 배포에 같이 든 지도
        public static string Status = "";

        public static bool On
        {
            get { if (on == null) on = File.Exists(Path.Combine(Dir, "지도받기.txt")); return on.Value; }
        }
        public static void ResetForTest() { lock (gate) { on = null; items = null; pack = null; fails.Clear(); busy = blocked = false; Status = ""; } }

        // 받아 둔 지도나 같이 든 지도가 있어 맵 이름을 읽을 필요가 있는지
        public static bool Any { get { if (On) return true; lock (gate) { Ensure(); return pack.Count > 0; } } }

        static string PackRoot { get { return Path.Combine(Dir, "굴그림\\지도"); } }
        static string Root { get { return Path.Combine(Dir, "지도저장"); } }
        static string ListPath { get { return Path.Combine(Root, "지도목록.txt"); } }

        static void Ensure()
        {
            if (pack == null)
            {
                pack = new List<Item>();
                try
                {
                    if (Directory.Exists(PackRoot)) foreach (string f in Directory.GetFiles(PackRoot))
                    {
                        Match m = Regex.Match(Path.GetFileName(f), @"^(.+)_(\d+)_(\d{1,3})x(\d{1,3})\.(jpg|png)$", RegexOptions.IgnoreCase);
                        if (m.Success) pack.Add(new Item { Name = m.Groups[1].Value, File = Path.GetFileName(f), Page = "/maps/" + m.Groups[2].Value, Tiles = new Size(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)) });
                    }
                    // 굴그림의 번호 없는 방 (레이드\해골왕의방_50x50.jpg, 난파선\선장의방): 이름으로 찾음. File = 전체 경로
                    string pics = Path.Combine(Dir, "굴그림");
                    if (Directory.Exists(pics)) foreach (string sub in Directory.GetDirectories(pics))
                    {
                        string gr = Path.GetFileName(sub);
                        if (gr != "지도") foreach (string f in Directory.GetFiles(sub))
                        {
                            Match m = Regex.Match(Path.GetFileName(f), @"^([^_]+)_(\d{1,3})x(\d{1,3})\.(jpg|png)$", RegexOptions.IgnoreCase);
                            if (!m.Success || Regex.IsMatch(m.Groups[1].Value, @"\d굴$")) continue;
                            pack.Add(new Item { Name = (gr == "레이드" ? "" : gr) + m.Groups[1].Value, File = f, Page = "", Tiles = new Size(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) });
                        }
                    }
                }
                catch { }
            }
            if (items != null) return;
            items = new List<Item>();
            try
            {
                if (!On || !File.Exists(ListPath)) return;
                foreach (string line in File.ReadAllLines(ListPath, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');  // 이름, 칸 수, 끝 번호, 파일, 페이지, 이름 모양
                    if (p.Length != 6 || line.StartsWith("#")) continue;
                    Match m = Regex.Match(p[1], @"^(\d+)x(\d+)$");
                    NameSig s = NameSig.Decode(p[5]);
                    if (!m.Success || s == null || p[3] != Path.GetFileName(p[3])) continue;
                    items.Add(new Item { Name = p[0], Tiles = new Size(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)), Label = p[2], File = p[3], Page = p[4], Sig = s });
                }
            }
            catch { }
        }

        // 맵 이름을 글자로 (끝 번호까지). 확실하지 않으면 null. why = 이유
        public static string ReadName(Bitmap b, NameSig sig, string label, out string why)
        {
            float err; string r = PixelName.Read(b, sig, out err);
            why = r == null || err > MaxErr ? "맵 이름을 정확히 못 읽음 (" + r + label + ", " + err.ToString("0.00") + ")" : null;
            return why == null ? Clean(r) + label : null;
        }

        // 받아 둔 그림. 이름 글자가 똑같아야 함 (모양으로 비교하면 용의꼬리·용의다리가 같은 맵이 됨). 없으면 null
        public static string Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (gate)
            {
                Ensure();
                foreach (Item it in items)
                {
                    if (Clean(it.Name) != name) continue;
                    string f = Path.Combine(Root, it.File);
                    if (File.Exists(f)) return f;
                }
                Item near = null; int nears = 0;
                foreach (Item it in pack)
                {
                    string n = Clean(it.Name);
                    if (n == name && File.Exists(Path.Combine(PackRoot, it.File))) return Path.Combine(PackRoot, it.File);
                    if (OneDot(n, name)) { near = it; nears++; }
                }
                if (nears == 1 && File.Exists(Path.Combine(PackRoot, near.File))) return Path.Combine(PackRoot, near.File);
            }
            return null;
        }

        // 한 글자만, 그것도 ㅗ·ㅜ·ㅡ 만 다른 이름인지 (작은 화면에서 "가릉도"가 "가릉드"로 읽힘: 점 하나 차이)
        public static bool OneDot(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                int x = a[i] - 0xAC00, y = b[i] - 0xAC00;
                if (++diff > 1 || x < 0 || y < 0 || x > 11171 || y > 11171) return false;
                int vx = x / 28 % 21, vy = y / 28 % 21;   // 가운뎃소리: ㅗ 8, ㅜ 13, ㅡ 18
                if (x / 588 != y / 588 || x % 28 != y % 28 || (vx != 8 && vx != 13 && vx != 18) || (vy != 8 && vy != 13 && vy != 18)) return false;
            }
            return diff == 1;
        }

        public static Item Of(string path)
        {
            if (path == null) return null;
            lock (gate)
            {
                Ensure();
                foreach (Item it in items) if (string.Equals(Path.Combine(Root, it.File), path, StringComparison.OrdinalIgnoreCase)) return it;
                foreach (Item it in pack) if (string.Equals(Path.Combine(PackRoot, it.File), path, StringComparison.OrdinalIgnoreCase)) return it;
            }
            return null;
        }
        // 뒤에서 찾아 받기. name = ReadName 으로 읽은 이름. 시작 안 하면 false
        public static bool Request(string name, NameSig sig, string label, Action done)
        {
            lock (gate)
            {
                DateTime at;
                if (!On || busy || blocked || sig == null || string.IsNullOrEmpty(name)) return false;
                if (fails.TryGetValue(name, out at) && DateTime.UtcNow - at < Rest) return false;
                busy = true;
            }
            new Thread(delegate()
            {
                string say;
                bool ok = false;
                try { ok = Get(name, sig, label, out say); }                catch (WebException ex)
                {
                    int code = CodeOf(ex);
                    if (code == 401 || code == 403 || code == 429 || code == 503) { blocked = true; say = "사이트가 막음 (" + code + ") → 알리미를 다시 켤 때까지 접속 안 함"; }
                    else say = "접속 실패: " + (code > 0 ? code.ToString() : ex.Status.ToString());
                }
                catch (Exception ex) { say = "실패: " + ex.Message; }
                Log(say);
                lock (gate) { busy = false; if (!ok) fails[name] = DateTime.UtcNow; }
                if (done != null) try { done(); } catch { }
            }) { IsBackground = true }.Start();
            return true;
        }

        static int CodeOf(WebException ex)
        {
            var rs = ex.Response as HttpWebResponse;
            int code = rs != null ? (int)rs.StatusCode : 0;
            if (rs != null) rs.Close();
            return code;
        }

        static readonly HashSet<string> noted = new HashSet<string>();
        public static void Note(string s) { if (!On) return; lock (gate) if (!noted.Add(s)) return; Log(s); }   // 같은 말은 한 번만

        static void Log(string s)
        {
            Status = s;
            try { Directory.CreateDirectory(Root); File.AppendAllText(Path.Combine(Root, "기록.txt"), DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + s + "\r\n", new UTF8Encoding(true)); } catch { }
        }

        public static string Clean(string s) { return Regex.Replace(s ?? "", @"[^가-힣A-Za-z0-9\-']", ""); }

        public static bool Get(string read, NameSig sig, string label, out string say)
        {
            string head = "\"" + read + "\"";
            if (read.Length == 0) { say = "맵 이름을 못 읽음"; return false; }
            List<Item> found = ParseList(Text(Base + "/maps?q=" + Uri.EscapeDataString(read)));
            Item hit = Pick(found, read);
            if (hit == null)
            {
                string near = "";
                for (int i = 0; i < Math.Min(5, found.Count); i++) near += (i > 0 ? ", " : ": ") + found[i].Name;
                say = head + " → 이름이 똑같은 맵을 하나로 못 고름 (검색 결과 " + found.Count + "개" + near + ")"; return false;
            }
            string ext, why; byte[] data = FetchMap(hit, out ext, out why);
            if (data != null)
            {
                TakePortals(Portals.KeyOf(Path.Combine(Root, Save(hit, sig, label, data, ext))), hit.Html); hit.Html = null;
                say = head + " → " + hit.Name + " " + hit.Tiles.Width + "×" + hit.Tiles.Height + "칸 저장";
                return true;
            }
            say = head + " → " + hit.Name + " 은 찾았지만 지도 그림을 못 받음 (" + why + ")";
            return false;
        }

        // 맵 페이지에서 맵 칸 수와 비가 맞는 그림. 없으면 null, why = 이유
        static byte[] FetchMap(Item hit, out string ext, out string why)
        {
            hit.Html = Text(Base + hit.Page);
            string html = hit.Html.Replace("%2F", "/").Replace("%2f", "/").Replace("\\/", "/");
            var tried = new HashSet<string>(); why = ""; ext = null;
            foreach (Match m in Regex.Matches(html, "/api/v1/assets/[0-9a-fA-F]{16,128}"))
            {
                if (!tried.Add(m.Value)) continue;
                if (tried.Count > 3) break;
                byte[] data = Bytes(Base + m.Value);
                string bad;
                if (FitsMap(ref data, hit.Tiles, out ext, out bad)) return data;
                why += ", " + bad;
            }
            why = "그림 주소 " + tried.Count + "개" + why;
            return null;
        }

        // 검색 결과: <a href="/maps/292"> 안의 글 "용왕용마의침소 150×150칸 지도"
        public static List<Item> ParseList(string html)
        {
            var l = new List<Item>(); var ids = new HashSet<string>();
            foreach (Match m in Regex.Matches(html, "<a\\b[^>]*href=\"(/maps/\\d+)\"[^>]*>(.*?)</a>", RegexOptions.Singleline))
            {
                string t = Regex.Replace(m.Groups[2].Value, "<!--.*?-->", "", RegexOptions.Singleline);
                t = WebUtility.HtmlDecode(Regex.Replace(t, "<[^>]+>", " "));
                Match z = Regex.Match(t, @"^\s*(.+?)\s*(\d{1,3})\s*[×xX]\s*(\d{1,3})\s*칸", RegexOptions.Singleline);
                if (!z.Success || !ids.Add(m.Groups[1].Value)) continue;
                int w = int.Parse(z.Groups[2].Value), h = int.Parse(z.Groups[3].Value);
                if (w < 3 || h < 3) continue;
                l.Add(new Item { Name = z.Groups[1].Value.Trim(), Page = m.Groups[1].Value, Tiles = new Size(w, h) });
            }
            return l;
        }

        // 이름이 똑같은 맵 (띄어쓰기는 무시). 같은 이름이 둘 이상이면 어느 것인지 몰라 안 고름
        public static Item Pick(List<Item> found, string name)
        {
            Item hit = null;
            foreach (Item it in found) if (Clean(it.Name) == name) { if (hit != null) return null; hit = it; }
            return hit;
        }

        // 그림이고, 가로세로 비가 맵 칸 수와 맞는지. WebP 처럼 .NET 이 못 여는 형식은 윈도우 해독기로 풀어 PNG 로 바꿈. bad = 못 쓰는 이유
        static bool FitsMap(ref byte[] data, Size tiles, out string ext, out string bad)
        {
            ext = null; bad = null;
            string kind = Kind(data);
            if (kind != "PNG" && kind != "JPEG")
            {
                try { data = ToPng(data); }
                catch (Exception ex) { bad = kind + " 그림을 못 엶: " + ex.Message.Trim(); return false; }
            }
            try
            {
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms))
                {
                    ext = kind == "JPEG" ? ".jpg" : ".png";
                    double a = img.Width / (double)tiles.Width, b = img.Height / (double)tiles.Height;
                    if (img.Width >= 40 && img.Height >= 40 && img.Width <= 8000 && img.Height <= 8000 && Math.Abs(a - b) / Math.Max(a, b) <= 0.03) return true;
                    bad = kind + " " + img.Width + "×" + img.Height + " 이 " + tiles.Width + "×" + tiles.Height + "칸과 안 맞음";
                    return false;
                }
            }
            catch (Exception ex) { bad = kind + " 그림을 못 엶: " + ex.Message.Trim(); return false; }
        }

        static string Kind(byte[] d)
        {
            if (d.Length < 12) return "빈 파일";
            string h = Encoding.ASCII.GetString(d, 0, 12);
            if (d[0] == 0x89 && h.Substring(1, 3) == "PNG") return "PNG";
            if (d[0] == 0xFF && d[1] == 0xD8) return "JPEG";
            if (h.StartsWith("RIFF") && h.EndsWith("WEBP")) return "WebP";
            if (h.Substring(4, 4) == "ftyp") return "AVIF";
            return "모르는 형식(" + BitConverter.ToString(d, 0, 8) + ")";
        }

        static byte[] ToPng(byte[] d)
        {
            using (var st = new Windows.Storage.Streams.InMemoryRandomAccessStream())
            {
                var w = new Windows.Storage.Streams.DataWriter(st);
                w.WriteBytes(d);
                Windows.Foundation.IAsyncOperation<uint> put = w.StoreAsync(); MapOcr.Wait(put);
                w.DetachStream(); st.Seek(0);
                Windows.Graphics.Imaging.BitmapDecoder dec = MapOcr.Wait(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(st));
                int W = (int)dec.PixelWidth, H = (int)dec.PixelHeight;
                if (W > 8000 || H > 8000) throw new Exception("너무 큼 " + W + "×" + H);
                byte[] px = MapOcr.Wait(dec.GetPixelDataAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Straight,
                    new Windows.Graphics.Imaging.BitmapTransform(), Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation, Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage)).DetachPixelData();
                using (var b = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                using (var ms = new MemoryStream())
                {
                    BitmapData bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length);
                    b.UnlockBits(bd);
                    b.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }
        static string Save(Item hit, NameSig sig, string label, byte[] data, string ext)
        {
            Directory.CreateDirectory(Root);
            string file = Regex.Replace(hit.Name, "[\\\\/:*?\"<>|\\t]", "_") + "_" + hit.Page.Substring(hit.Page.LastIndexOf('/') + 1) + ext;
            string f = Path.Combine(Root, file), tmp = f + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(f)) File.Delete(f);
            File.Move(tmp, f);
            var s = new NameSig { Ground = "지도", W = sig.W, H = sig.H, V = sig.V, Ink = sig.Ink };
            lock (gate)
            {
                Ensure();
                items.Add(new Item { Name = hit.Name, Tiles = hit.Tiles, Label = label, File = file, Page = hit.Page, Sig = s });
                File.AppendAllText(ListPath, hit.Name.Replace('\t', ' ') + "\t" + hit.Tiles.Width + "x" + hit.Tiles.Height + "\t" + label + "\t" + file + "\t" + hit.Page + "\t" + s.Encode() + "\r\n", new UTF8Encoding(false));
            }
            return file;
        }

        static string Text(string url) { return Encoding.UTF8.GetString(Bytes(url)); }

        static byte[] Bytes(string url)
        {
            Thread.Sleep(GapMs);
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } // TLS 1.2
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "yetba-build-alimi";
            rq.Timeout = rq.ReadWriteTimeout = 15000;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            rq.AllowAutoRedirect = false;
            using (var rs = (HttpWebResponse)rq.GetResponse())
            {
                if (rs.StatusCode != HttpStatusCode.OK) throw new Exception("다른 주소로 넘김 (" + (int)rs.StatusCode + ")");
                using (Stream s = rs.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[32768]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > MaxBytes) throw new Exception("파일이 너무 큼"); }
                    return ms.ToArray();
                }
            }
        }
    }
}
