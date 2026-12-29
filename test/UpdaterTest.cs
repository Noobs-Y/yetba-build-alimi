using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using BuildAlimi;

// 가짜 GitHub(내 컴퓨터 안의 작은 서버)로 자동 업데이트 전체 흐름 시험
// 사용: UpdaterTest.exe <새exe> <gulgrim.zip> <작업폴더> <결과.txt>
class UpdaterTest
{
    static int fail = 0; static StringBuilder log = new StringBuilder();
    static void Ok(string name, bool ok, string extra) { if (!ok) fail++; log.AppendLine((ok ? "OK   " : "FAIL ") + name + (extra != null ? "  " + extra : "")); }

    static byte[] exeBytes, picsBytes; static string json; static int port;

    static void Serve(TcpListener l)
    {
        while (true)
        {
            TcpClient c;
            try { c = l.AcceptTcpClient(); } catch { return; }
            using (c)
            using (NetworkStream s = c.GetStream())
            {
                var sr = new StreamReader(s, Encoding.ASCII);
                string first = sr.ReadLine() ?? "";
                string line; while (!string.IsNullOrEmpty(line = sr.ReadLine())) { }
                string path = first.Split(' ').Length > 1 ? first.Split(' ')[1] : "/";
                byte[] body; string type = "application/octet-stream";
                if (path.EndsWith("/latest")) { body = Encoding.UTF8.GetBytes(json); type = "application/json"; }
                else if (path.EndsWith("/YetbaBuildAlimi.exe")) body = exeBytes;
                else if (path.EndsWith("/gulgrim.zip")) body = picsBytes;
                else body = null;
                string head = body == null ? "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 200 OK\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(head);
                s.Write(hb, 0, hb.Length);
                if (body != null) s.Write(body, 0, body.Length);
            }
        }
    }

    static int Main(string[] a)
    {
        exeBytes = File.ReadAllBytes(a[0]); picsBytes = File.ReadAllBytes(a[1]);
        string work = a[2];
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port;
        new Thread(delegate() { Serve(l); }) { IsBackground = true }.Start();
        string baseUrl = "http://127.0.0.1:" + port;
        Updater.ApiUrl = baseUrl + "/repos/x/releases/latest";
        Updater.AllowedPrefix = baseUrl + "/dl/";
        Ok("지금 버전", Updater.CurrentText == Updater.Short(typeof(Updater).Assembly.GetName().Version) && Updater.Current.Major >= 2, Updater.CurrentText);

        // 1) 새 버전 있음
        json = "{\"tag_name\":\"v99.0.1\",\"body\":\"- 20굴 오인식 수정\\r\\n- 굴 그림 추가\",\"assets\":[" +
               "{\"browser_download_url\":\"" + baseUrl + "/dl/v99.0.1/YetbaBuildAlimi.exe\"}," +
               "{\"browser_download_url\":\"" + baseUrl + "/dl/v99.0.1/gulgrim.zip\"}," +
               "{\"browser_download_url\":\"https://evil.example/dl/YetbaBuildAlimi.exe\"}]}";
        string err;
        UpdateInfo u = Updater.Check(out err);
        Ok("새 버전 찾음", u != null && Updater.Short(u.Version) == "99.0.1", err);
        Ok("설명 읽음", u != null && u.Notes.Contains("20굴"), u != null ? u.Notes.Replace("\r\n", " / ") : null);
        Ok("우리 저장소 주소만 씀", u != null && u.ExeUrl == baseUrl + "/dl/v99.0.1/YetbaBuildAlimi.exe", u != null ? u.ExeUrl : null);

        // 2) 같은 버전 / 옛 버전이면 안내 안 함
        json = "{\"tag_name\":\"v" + Updater.CurrentText + "\",\"assets\":[{\"browser_download_url\":\"" + baseUrl + "/dl/v1.0.0/YetbaBuildAlimi.exe\"}]}";
        Ok("같은 버전이면 없음", Updater.Check(out err) == null, err);
        json = "{\"tag_name\":\"v0.9.5\",\"assets\":[]}";
        Ok("옛 버전이면 없음", Updater.Check(out err) == null, err);
        // 3) 서버가 안 되면 조용히 실패
        string saved = Updater.ApiUrl; Updater.ApiUrl = "http://127.0.0.1:1/none";
        Ok("인터넷 안 되면 그냥 넘어감", Updater.Check(out err) == null && err != null, err);
        Updater.ApiUrl = saved;

        // 4) 실제 교체 (재실행 없이): 옛 exe → .old, 새 exe 자리에
        string dir = Path.Combine(work, "앱폴더");
        Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, "옛바빌드알리미.exe");
        File.WriteAllBytes(exe, new byte[200 * 1024]);   // 옛 버전 대신
        File.WriteAllText(Path.Combine(dir, "빌드알리미설정.ini"), "Ground=제단", Encoding.UTF8);
        Directory.CreateDirectory(Path.Combine(dir, "굴그림", "제단"));
        File.WriteAllText(Path.Combine(dir, "굴그림", "제단", "1굴.png"), "내가 바꾼 그림");
        u = new UpdateInfo { Version = new Version(1, 0, 1), ExeUrl = baseUrl + "/dl/v99.0.1/YetbaBuildAlimi.exe", PicsUrl = baseUrl + "/dl/v99.0.1/gulgrim.zip" };
        bool ok = Updater.Apply(u, exe, false, out err);
        Ok("교체 성공", ok, err);
        Ok("새 exe로 바뀜", File.Exists(exe) && File.ReadAllBytes(exe).Length == exeBytes.Length, null);
        Ok("옛 exe는 .old로", File.Exists(exe + ".old"), null);
        Ok("설정 파일 그대로", File.ReadAllText(Path.Combine(dir, "빌드알리미설정.ini")) == "Ground=제단", null);
        Ok("굴 그림 추가 (2굴)", File.Exists(Path.Combine(dir, "굴그림", "제단", "2굴.png")), null);
        Ok("내가 바꾼 그림은 안 덮어씀 (1굴)", File.ReadAllText(Path.Combine(dir, "굴그림", "제단", "1굴.png")) == "내가 바꾼 그림", null);
        Ok(".new 임시파일 없음", !File.Exists(exe + ".new"), null);

        // 5) 받은 파일이 프로그램이 아니면 교체 안 함
        string exe2 = Path.Combine(work, "앱2", "옛바빌드알리미.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe2));
        File.WriteAllBytes(exe2, new byte[] { 1, 2, 3 });
        byte[] keep = exeBytes; exeBytes = Encoding.UTF8.GetBytes("<html>error</html>");
        ok = Updater.Apply(new UpdateInfo { Version = new Version(1, 0, 1), ExeUrl = baseUrl + "/dl/x/YetbaBuildAlimi.exe" }, exe2, false, out err);
        Ok("이상한 파일이면 교체 안 함", !ok && File.ReadAllBytes(exe2).Length == 3, err);
        exeBytes = keep;

        // 6) 진짜 재실행 흐름: 옛 프로그램(이 시험 프로그램이 대신)이 실행 중일 때 새 프로그램이 기다렸다가 켜지는지
        string exe3 = Path.Combine(work, "앱3", "옛바빌드알리미.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe3));
        File.WriteAllBytes(exe3, exeBytes);
        Process np = null;
        using (var m = new Mutex(true, "YetbaHyungnoBuildAlimi"))
        {
            ok = Updater.Apply(u, exe3, true, out err);
            Ok("재실행 요청", ok, err);
            Thread.Sleep(1500);
            foreach (Process p in Process.GetProcessesByName("옛바빌드알리미"))
                try { if (string.Equals(p.MainModule.FileName, exe3, StringComparison.OrdinalIgnoreCase)) np = p; } catch { }
            Ok("새 프로그램이 옛 프로그램 꺼지길 기다리는 중", np != null && !np.HasExited, null);
            m.ReleaseMutex();
        }
        Thread.Sleep(4000);
        bool alive = np != null && !np.HasExited;
        bool window = false;
        if (alive) { np.Refresh(); window = np.MainWindowHandle != IntPtr.Zero; }
        Ok("옛 프로그램이 꺼지자 새 프로그램이 켜짐", alive && window, alive ? "창=" + window : "꺼짐");
        Ok("옛 exe(.old) 지워짐", !File.Exists(exe3 + ".old"), null);
        if (np != null && !np.HasExited) { np.Kill(); np.WaitForExit(3000); }

        l.Stop();
        log.AppendLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
        File.WriteAllText(a[3], log.ToString(), new UTF8Encoding(true));
        return fail;
    }
}
