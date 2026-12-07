using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BuildAlimi
{
    // 자동 업데이트: GitHub 저장소의 최신 릴리스(Releases)를 확인해서 새 exe로 바꿈
    //   릴리스 태그 = 버전 (예: v1.0.1)
    //   첨부 파일 YetbaBuildAlimi.exe  = 새 프로그램 (필수)
    //   첨부 파일 gulgrim.zip          = 굴 그림 (선택, 없는 그림만 추가)
    public class UpdateInfo
    {
        public Version Version;
        public string Tag = "", Notes = "", ExeUrl, PicsUrl;
    }

    public static class Updater
    {
        public const string Repo = "Noobs-Y/yetba-build-alimi";
        public const string ExeAsset = "YetbaBuildAlimi.exe";
        public const string PicsAsset = "gulgrim.zip";
        public static string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest"; // 테스트에서 바꿈
        public static string AllowedPrefix = "https://github.com/" + Repo + "/releases/download/";

        public static Version Current
        {
            get { return typeof(Updater).Assembly.GetName().Version; }
        }

        public static string CurrentText { get { return Short(Current); } }

        public static string Short(Version v)
        {
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } // TLS 1.2
            var wc = new WebClient { Encoding = Encoding.UTF8 };
            wc.Headers[HttpRequestHeader.UserAgent] = "yetba-build-alimi-updater";
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return wc;
        }

        // 최신 릴리스 확인. 새 버전이 없거나 실패하면 null
        public static UpdateInfo Check(out string error)
        {
            error = null;
            try
            {
                string json;
                using (WebClient wc = Client()) json = wc.DownloadString(ApiUrl);
                UpdateInfo u = Parse(json);
                if (u == null) { error = "릴리스 정보를 읽을 수 없음"; return null; }
                if (u.ExeUrl == null) { error = "릴리스에 " + ExeAsset + " 파일이 없음"; return null; }
                return u.Version > Current ? u : null;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        static string Unescape(string s)
        {
            return Regex.Unescape(s);
        }

        public static UpdateInfo Parse(string json)
        {
            Match t = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]*)\"");
            if (!t.Success) return null;
            Match vm = Regex.Match(t.Groups[1].Value, @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!vm.Success) return null;
            var u = new UpdateInfo
            {
                Tag = t.Groups[1].Value,
                Version = new Version(int.Parse(vm.Groups[1].Value), int.Parse(vm.Groups[2].Value), vm.Groups[3].Success ? int.Parse(vm.Groups[3].Value) : 0)
            };
            Match b = Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (b.Success) { try { u.Notes = Unescape(b.Groups[1].Value).Trim(); } catch { } }
            foreach (Match m in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*)\""))
            {
                string url = m.Groups[1].Value;
                if (!url.StartsWith(AllowedPrefix, StringComparison.OrdinalIgnoreCase)) continue; // 우리 저장소 파일만
                if (url.EndsWith("/" + ExeAsset, StringComparison.OrdinalIgnoreCase)) u.ExeUrl = url;
                else if (url.EndsWith("/" + PicsAsset, StringComparison.OrdinalIgnoreCase)) u.PicsUrl = url;
            }
            return u;
        }

        static string ExePath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        // 지난 업데이트에서 남은 옛 exe 지우기 (옛 프로그램이 완전히 꺼질 때까지 몇 번 시도)
        public static void Cleanup()
        {
            string old;
            try { old = ExePath + ".old"; } catch { return; }
            if (!File.Exists(old)) return;
            new System.Threading.Thread(delegate()
            {
                for (int i = 0; i < 20; i++)
                {
                    try { if (!File.Exists(old)) return; File.Delete(old); return; }
                    catch { System.Threading.Thread.Sleep(500); }
                }
            }) { IsBackground = true }.Start();
        }

        // 새 exe 받아서 바꾸고 다시 실행. 성공하면 true (호출한 쪽은 바로 종료해야 함)
        public static bool Apply(UpdateInfo u, out string error) { return Apply(u, ExePath, true, out error); }

        public static bool Apply(UpdateInfo u, string exe, bool restart, out string error)
        {
            error = null;
            string dir = Path.GetDirectoryName(exe);
            string tmp = exe + ".new", old = exe + ".old";
            try
            {
                // 굴 그림 (실패해도 프로그램 업데이트는 계속)
                if (u.PicsUrl != null) { try { AddPics(u.PicsUrl, dir); } catch { } }

                byte[] data;
                using (WebClient wc = Client()) data = wc.DownloadData(u.ExeUrl);
                if (data.Length < 100 * 1024 || data[0] != 'M' || data[1] != 'Z') { error = "받은 파일이 프로그램이 아님"; return false; }
                File.WriteAllBytes(tmp, data);
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);        // 실행 중인 exe도 이름은 바꿀 수 있음
                try { File.Move(tmp, exe); }
                catch { File.Move(old, exe); throw; } // 실패하면 원래대로
                if (restart) Process.Start(new ProcessStartInfo(exe, "--updated") { WorkingDirectory = dir, UseShellExecute = false });
                return true;
            }
            catch (UnauthorizedAccessException) { error = "이 폴더에 파일을 쓸 수 없어요 (Program Files 같은 폴더면 바탕화면 등으로 옮겨주세요)"; }
            catch (Exception ex) { error = ex.Message; }
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            return false;
        }

        // 굴그림 zip에서 아직 없는 그림만 추가 (사용자가 바꾼 그림은 건드리지 않음)
        public static int AddPics(string url, string dir)
        {
            byte[] data;
            using (WebClient wc = Client()) data = wc.DownloadData(url);
            return AddPicsFromZip(data, Path.Combine(dir, "굴그림"));
        }

        public static int AddPicsFromZip(byte[] zip, string root)
        {
            int added = 0;
            string full = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            using (var ms = new MemoryStream(zip))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    string name = e.FullName.Replace('/', '\\');
                    if (name.StartsWith("굴그림\\")) name = name.Substring(4);
                    if (name.Length == 0 || name.EndsWith("\\")) continue;
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    if (Array.IndexOf(StagePics.Exts, ext) < 0) continue;   // 그림 파일만
                    string dst = Path.GetFullPath(Path.Combine(root, name));
                    if (!dst.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue; // 폴더 밖으로 못 나가게
                    if (File.Exists(dst)) continue;
                    // 같은 굴 그림이 다른 확장자로 이미 있으면(내 1굴.png ↔ 받은 1굴.jpg) 두 벌 만들지 않음
                    bool same = false;
                    foreach (string x in StagePics.Exts) if (File.Exists(Path.ChangeExtension(dst, x))) { same = true; break; }
                    if (same) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    using (Stream s = e.Open())
                    using (FileStream f = File.Create(dst)) s.CopyTo(f);
                    added++;
                }
            return added;
        }
    }
}
