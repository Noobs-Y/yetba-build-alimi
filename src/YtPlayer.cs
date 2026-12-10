using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BuildAlimi
{
    // WebView2 dll은 exe 안에 압축해서 넣어 둠 → 처음 쓸 때 메모리에서 읽음 (exe 한 파일 그대로)
    //   네이티브 WebView2Loader.dll 만 exe 옆 "유튜브" 폴더에 풀어 놓음
    static class YtEmbed
    {
        static bool hooked;
        static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>();

        public static string Folder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "유튜브"); } }

        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
            {
                string n = new AssemblyName(e.Name).Name;
                if (n != "Microsoft.Web.WebView2.Core" && n != "Microsoft.Web.WebView2.WinForms") return null;
                lock (loaded)
                {
                    Assembly a;
                    if (loaded.TryGetValue(n, out a)) return a;
                    byte[] b = Res(n + ".dll.gz");
                    if (b == null) return null;
                    a = Assembly.Load(b);
                    loaded[n] = a;
                    return a;
                }
            };
        }

        public static byte[] Res(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (var gz = new GZipStream(s, CompressionMode.Decompress))
                using (var ms = new MemoryStream())
                {
                    gz.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        // WebView2Loader.dll 을 유튜브 폴더에 풀어 둠 (없거나 크기가 다르면)
        public static string LoaderDir()
        {
            string dir = Folder;
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, "WebView2Loader.dll");
            byte[] b = Res("WebView2Loader.dll.gz");
            if (b != null && (!File.Exists(p) || new FileInfo(p).Length != b.Length))
                try { File.WriteAllBytes(p, b); } catch { }
            return dir;
        }
    }

    // 유튜브를 틀어 주는 창 (영상 창). 소리만 들을 땐 화면 밖으로 치움
    //   위 막대: ⏮ ⏯ ⏭ 제목 소리만▾ ✕  /  가장자리를 끌면 크기 조절, 막대를 끌면 이동
    class YtVideoForm : Form
    {
        static bool loaderSet;
        public event Action<string> Message;          // 페이지가 보낸 글 (ready / tick|… / state|… / error|…)
        public event Action<string> BarClick;         // prev / toggle / next / audio / close
        public event Action Moved;
        WebView2 wv;
        bool ready, onPlayerPage;
        string pendingLoad;
        public string Title = "";
        public bool Playing;
        public bool ClickThrough;
        public bool OffScreen;
        readonly Timer ctrlTimer = new Timer { Interval = 120 };
        int hoverBtn = -1;
        static int BarH { get { return Theme.S(30); } }
        static int Edge { get { return Theme.S(5); } }

        const string Host = "alimi.local";
        const string PlayerHtml = @"<!doctype html><html><head><meta charset=utf-8>
<style>html,body{margin:0;height:100%;background:#000;overflow:hidden}#p{position:fixed;left:0;top:0;width:100%;height:100%}</style></head>
<body><div id=p></div>
<script src='https://www.youtube.com/iframe_api'></script>
<script>
var player,ready=false;
function post(s){try{window.chrome.webview.postMessage(s)}catch(e){}}
function onYouTubeIframeAPIReady(){
 player=new YT.Player('p',{width:'100%',height:'100%',
  playerVars:{autoplay:1,playsinline:1,rel:0,iv_load_policy:3,origin:location.origin},
  events:{onReady:function(){ready=true;post('ready');},
          onStateChange:function(e){post('state|'+e.data);},
          onError:function(e){post('error|'+e.data);}}});
}
window.chrome.webview.addEventListener('message',function(e){
 if(!ready)return; var a=String(e.data).split('|');
 if(a[0]=='load')player.loadVideoById({videoId:a[1],startSeconds:+(a[2]||0)});
 else if(a[0]=='play')player.playVideo();
 else if(a[0]=='pause')player.pauseVideo();
 else if(a[0]=='vol')player.setVolume(+a[1]);
 else if(a[0]=='seek')player.seekTo(+a[1],true);
});
setInterval(function(){ if(!ready)return; var d=player.getVideoData();
 post('tick|'+(player.getCurrentTime()||0).toFixed(1)+'|'+(player.getDuration()||0)+'|'+player.getPlayerState()+'|'+((d&&d.title)||''));},1000);
</script></body></html>";

        // 퍼가기가 막힌 영상은 유튜브 영상 페이지로 직접 틂 → 거기서도 시간·끝남을 알려 주는 스크립트
        const string WatchScript = @"(function(){ if(location.hostname.indexOf('youtube.com')<0) return;
 function post(s){try{window.chrome.webview.postMessage(s)}catch(e){}}
 var ended=false;
 setInterval(function(){var v=document.querySelector('video'); if(!v)return;
  post('tick|'+v.currentTime.toFixed(1)+'|'+(v.duration||0)+'|'+(v.ended?0:(v.paused?2:1))+'|'+document.title.replace(/ - YouTube$/,''));
  if(v.ended&&!ended)post('state|0'); ended=v.ended;},1000);
 window.chrome.webview.addEventListener('message',function(e){var v=document.querySelector('video'); if(!v)return; var a=String(e.data).split('|');
  if(a[0]=='play')v.play(); else if(a[0]=='pause')v.pause(); else if(a[0]=='vol')v.volume=(+a[1])/100; else if(a[0]=='seek')v.currentTime=+a[1];});
})();";

        public YtVideoForm()
        {
            Text = MainForm.AppTitle + " 유튜브";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Hex(0x101218);
            Padding = new Padding(Edge, BarH, Edge, Edge);
            MinimumSize = new Size(Theme.S(200), Theme.S(140));
            DoubleBuffered = true;
            Opacity = 0.99; // 투명 창(layered)이어야 클릭 통과가 됨
            ctrlTimer.Tick += delegate { ApplyClickThrough(); if (hoverBtn >= 0 && !ClientRectangle.Contains(PointToClient(Cursor.Position))) { hoverBtn = -1; Invalidate(); } };
            ctrlTimer.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // 캡처·녹화에 보일지 (출력창 설정과 같게)
        bool captureVisible;
        public void CaptureVisible(bool v)
        {
            captureVisible = v;
            if (IsHandleCreated) try { Native.SetWindowDisplayAffinity(Handle, v ? 0u : 0x11u); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            CaptureVisible(captureVisible);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x8000000; // TOOLWINDOW | NOACTIVATE
                return cp;
            }
        }

        // 클릭 통과: 켜 두면 영상 창을 눌러도 게임으로 감 (Ctrl 누르고 있을 땐 조작 가능)
        void ApplyClickThrough()
        {
            if (!IsHandleCreated) return;
            bool through = ClickThrough && (ModifierKeys & Keys.Control) == 0;
            int ex = Native.GetWindowLong(Handle, -20);
            int want = through ? (ex | 0x20 | 0x80000) : (ex & ~0x20);
            if (want != ex) Native.SetWindowLong(Handle, -20, want);
        }

        public async void Start()
        {
            try
            {
                // 프로그램이 켜진 동안 딱 한 번만 부를 수 있음 (⏹ 뒤 다시 재생하면 두 번째라 오류)
                if (!loaderSet) { CoreWebView2Environment.SetLoaderDllFolderPath(YtEmbed.LoaderDir()); loaderSet = true; }
                string web = Path.Combine(YtEmbed.Folder, "web");
                Directory.CreateDirectory(web);
                File.WriteAllText(Path.Combine(web, "player.html"), PlayerHtml, new System.Text.UTF8Encoding(false));
                var opt = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(YtEmbed.Folder, "데이터"), opt);
                wv = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
                Controls.Add(wv);
                await wv.EnsureCoreWebView2Async(env);
                CoreWebView2 c = wv.CoreWebView2;
                c.Settings.AreDefaultContextMenusEnabled = false;
                c.Settings.AreDevToolsEnabled = false;
                c.Settings.IsStatusBarEnabled = false;
                c.SetVirtualHostNameToFolderMapping(Host, web, CoreWebView2HostResourceAccessKind.Allow);
                await c.AddScriptToExecuteOnDocumentCreatedAsync(WatchScript);
                c.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e)
                {
                    string m;
                    try { m = e.TryGetWebMessageAsString(); } catch { return; }
                    if (m == "ready") { ready = true; if (pendingLoad != null) { Send(pendingLoad); pendingLoad = null; } }
                    if (m.StartsWith("tick|"))
                    {
                        string[] a = m.Split(new[] { '|' }, 5);
                        if (a.Length >= 5 && a[4].Length > 0 && a[4] != Title) { Title = a[4]; Invalidate(); }
                        bool p = a.Length >= 4 && a[3] == "1";
                        if (p != Playing) { Playing = p; Invalidate(); }
                    }
                    if (Message != null) Message(m);
                };
                c.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; }; // 새 창 안 띄움
                GoPlayer();
            }
            catch (Exception ex)
            {
                if (Message != null) Message("fail|" + ex.Message);
            }
        }

        void GoPlayer()
        {
            ready = false; onPlayerPage = true;
            wv.CoreWebView2.Navigate("https://" + Host + "/player.html");
        }

        void Send(string s)
        {
            try { if (wv != null && wv.CoreWebView2 != null) wv.CoreWebView2.PostWebMessageAsString(s); } catch { }
        }

        public void LoadVideo(string id, double start)
        {
            string cmd = "load|" + id + "|" + start.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Title = "";
            if (wv == null || wv.CoreWebView2 == null) { pendingLoad = cmd; return; }
            if (!onPlayerPage) { pendingLoad = cmd; GoPlayer(); return; }
            if (!ready) { pendingLoad = cmd; return; }
            Send(cmd);
        }

        // 퍼가기가 막힌 영상 → 유튜브 페이지로 직접
        public void LoadWatchPage(string id)
        {
            if (wv == null || wv.CoreWebView2 == null) return;
            onPlayerPage = false; ready = false;
            wv.CoreWebView2.Navigate("https://www.youtube.com/watch?v=" + id);
        }

        public void Play() { Send("play"); }
        public void Pause() { Send("pause"); }
        public void Volume(int v) { Send("vol|" + v); }

        // ── 위 막대 ──
        static readonly string[] Btns = { "⏮", "⏯", "⏭" };
        Rectangle BtnRect(int i)
        {
            int b = Theme.S(28);
            if (i < 3) return new Rectangle(Edge + i * b, 1, b, BarH - 2);
            if (i == 3) return new Rectangle(Width - Edge - b - Theme.S(66), 1, Theme.S(64), BarH - 2); // 소리만
            return new Rectangle(Width - Edge - b, 1, b, BarH - 2); // ✕
        }

        int BtnAt(Point p) { for (int i = 0; i < 5; i++) if (BtnRect(i).Contains(p)) return i; return -1; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, 0, 0, Width, BarH);
            using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            for (int i = 0; i < 5; i++)
            {
                Rectangle r = BtnRect(i);
                if (i == hoverBtn) using (var b = new SolidBrush(Theme.Panel2)) Theme.FillRound(g, r, Theme.S(6), b);
                string t = i < 3 ? (i == 1 ? (Playing ? "⏸" : "▶") : Btns[i]) : i == 3 ? "소리만 ▾" : "✕";
                Theme.DrawText(g, t, Theme.F(i == 3 ? 8.5f : 10f, FontStyle.Bold), i == hoverBtn ? Theme.Gold : Theme.Text, r, StringAlignment.Center, StringAlignment.Center);
            }
            Rectangle tr = Rectangle.FromLTRB(BtnRect(2).Right + Theme.S(6), 0, BtnRect(3).Left - Theme.S(6), BarH);
            Theme.DrawText(g, Title.Length > 0 ? Title : "불러오는 중…", Theme.F(9f, FontStyle.Bold), Theme.Dim, tr, StringAlignment.Near, StringAlignment.Center);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = e.Y < BarH ? BtnAt(e.Location) : -1;
            if (h != hoverBtn) { hoverBtn = h; Invalidate(new Rectangle(0, 0, Width, BarH)); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = BtnAt(e.Location);
            if (i >= 0)
            {
                if (BarClick != null) BarClick(i == 0 ? "prev" : i == 1 ? "toggle" : i == 2 ? "next" : i == 3 ? "audio" : "close");
                return;
            }
            // 막대를 끌어 옮기기
            Native.ReleaseCapture();
            Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            if (Moved != null) Moved();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int e = Edge + Theme.S(2);
                bool l = p.X < e, r = p.X >= Width - e, t = p.Y < Theme.S(3), b = p.Y >= Height - e;
                if (r && b) m.Result = (IntPtr)17; else if (l && b) m.Result = (IntPtr)16;
                else if (r) m.Result = (IntPtr)11; else if (l) m.Result = (IntPtr)10;
                else if (b) m.Result = (IntPtr)15; else if (t) m.Result = (IntPtr)12;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); if (Moved != null) Moved(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ctrlTimer.Stop();
            try { if (wv != null) wv.Dispose(); } catch { }
            base.OnFormClosed(e);
        }
    }
}
