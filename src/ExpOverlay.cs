using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace BuildAlimi
{
    // 사냥 기록 창 (빌드 출력창과 따로 움직이는 두 번째 오버레이)
    // 글꼴·글자색·배경·불투명도·고정·캡처 설정은 빌드 출력창과 같이 씀
    class ExpOverlayForm : OverlayForm
    {
        public ExpTracker T;
        public HuntSession S;
        public ShardTracker Shards;
        public bool HasRegion;
        public string KeyStart = "F1", KeyEnd = "F2"; // 사냥 시작·종료 단축키 이름
        readonly System.Windows.Forms.Timer upTimer = new System.Windows.Forms.Timer { Interval = 40 };
        const double UpSec = 1.0;       // 늘어난 만큼 "+120만"이 떠오르는 시간
        DateTime upAt = DateTime.MinValue, lastStart;
        string upText; long lastGained = -1;

        public ExpOverlayForm()
        {
            Text = MainForm.AppTitle + " 사냥 기록";
            ShowClock = true; // 1초마다 다시 그림 (타이머)
            upTimer.Tick += delegate { if ((DateTime.Now - upAt).TotalSeconds >= UpSec) upTimer.Stop(); Render(); };
        }

        public static string Clock(TimeSpan t)
        {
            return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        static string Short(TimeSpan t)
        {
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : t.Minutes + ":" + t.Seconds.ToString("00");
        }

        // 지금 굴·바퀴 한 줄 (메인 창 대시보드용)
        public static string StageText(HuntSession s, ExpTracker t)
        {
            if (s == null || t == null || !s.Active || s.Build.Length == 0 || !(t.Hunting || t.Finished)) return null;
            if (t.Finished)
                return s.Laps.Count > 0 ? "완주 " + s.LapsDone + "바퀴 · 굴별 기록은 통계에서" : "굴별 기록은 통계에서";
            DateTime now = DateTime.Now;
            StageSeg g = s.Current;
            string txt = (g.Stage >= 0 ? "지금 " + StageCode.Title(g.Stage) + " " : "이동 중 ") + Short(now - g.Start);
            long gain = HuntSession.Gain(g.ExpStart, t.Current);
            if (g.Stage >= 0 && gain > 0) txt += " +" + ExpOcr.Korean(gain);
            LapInfo l = s.CurrentLap;
            if (l != null) txt += "  ·  " + l.No + "바퀴째 " + Short(now - l.Start);
            return txt;
        }

        // 맨 아랫줄 칸들: 지금 굴 · 바퀴 · 차원의조각 (끝난 뒤엔 완주 · 차원의조각 · 다시 시작 키)
        public class Cell { public string Name, Value; public bool Gold; }
        public static List<Cell> Cells(HuntSession s, ExpTracker t, ShardTracker shards, string keyStart, DateTime now)
        {
            var l = new List<Cell>();
            if (t == null || !(t.Hunting || t.Finished)) return l;
            bool build = s != null && s.Active && s.Build.Length > 0;
            if (t.Hunting && build)
            {
                StageSeg g = s.Current;
                if (g != null) l.Add(new Cell { Name = g.Stage >= 0 ? "지금 굴" : "이동 중", Value = Short(now - g.Start) });
                LapInfo lap = s.CurrentLap;
                if (lap != null) l.Add(new Cell { Name = lap.No + "바퀴째", Value = Short(now - lap.Start) });
            }
            if (t.Finished && build && s.Laps.Count > 0) l.Add(new Cell { Name = "완주", Value = s.LapsDone + "바퀴" });
            if (shards != null) l.Add(new Cell { Name = "차원의조각", Value = shards.Have < 0 ? "-" : "+" + shards.Gained.ToString("#,0"), Gold = true });
            if (t.Finished) l.Add(new Cell { Name = "새로 시작", Value = keyStart, Gold = true });
            return l;
        }

        // 사냥 중 획득량이 늘면 떠오를 글자 준비
        void WatchGain(ExpTracker t)
        {
            if (!t.Hunting || t.Start < 0) { lastGained = -1; return; }
            long got = t.Gained;
            if (lastGained >= 0 && t.StartTime == lastStart && got > lastGained)
            {
                upText = "+" + ExpOcr.Korean(got - lastGained); upAt = DateTime.Now;
                upTimer.Start();
            }
            lastGained = got; lastStart = t.StartTime;
        }

        protected override void RenderCore()
        {
            int W = Math.Max(MinimumSize.Width, Width);
            float u = Deco.Unit(MainFont, W, 230), w = W / u, L = 10, R = w - 10, avail = R - L;
            FontFamily ff = MainFont.FontFamily;
            ExpTracker t = T ?? new ExpTracker();
            WatchGain(t);
            bool active = HasRegion && (t.Hunting || t.Finished), reading = t.Hunting && t.Start < 0;
            List<Cell> cells = active ? Cells(S, t, Shards, KeyStart, DateTime.Now) : new List<Cell>();
            float hh = !HasRegion ? 62 : !active ? 74 : cells.Count > 0 ? 160 : 102;
            int H = (int)Math.Ceiling(hh * u);

            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    Deco.Begin(g);
                    DrawBack(g, W, H, !locked, 0, true);
                    g.ScaleTransform(u, u);
                    float q;
                    if (!HasRegion)
                    {
                        Deco.Text(g, ff, "사냥 기록", L, 22, 14, Deco.Label, 0);
                        const string s = "신수 ~ 좌표 위치를 설정하세요";
                        Deco.Text(g, ff, s, L, 48, Deco.Fit(ff, s, 20, 11, avail), MainColor, 0);
                    }
                    else if (!active)
                    {
                        q = Deco.Text(g, ff, KeyStart, L, 34, 24, Deco.Gold, 0);
                        Deco.Text(g, ff, "사냥 시작", L + q + 9, 34, 24, MainColor, 0);
                        if (t.Current < 0) Deco.Text(g, ff, "경험치 읽는 중…", L, 62, 14, Deco.Label, 0);
                        else Pair(g, ff, "현재", ExpOcr.Korean(t.Current), L, 62, avail);
                    }
                    else
                    {
                        // 시작·종료 순간 잠깐 환해짐
                        double ft = (DateTime.Now - flashStart).TotalSeconds / FlashSec;
                        float k = ft >= 0 && ft < 1 ? (float)((1 - ft) * (1 - ft)) : 0;

                        q = Deco.Text(g, ff, t.Hunting ? "사냥중" : "사냥 끝", L, 22, 14, t.Hunting ? Deco.Hunt : Deco.Label, 0);
                        Deco.Text(g, ff, Short(t.Elapsed), L + q + 8, 22, 15, Deco.Cream, 0);

                        string main = reading ? "시작 경험치 읽는 중" : "+" + ExpOcr.Korean(t.Gained);
                        float px = Deco.Fit(ff, main, reading ? 22 : 34, 12, avail);
                        Color mc = t.Hunting && !reading ? Deco.Gold : MainColor;
                        Deco.Text(g, ff, main, L, 59 - (34 - px) * 0.25f, px, Theme.Mix(mc, Color.White, k), 0);
                        long ph = t.PerHour;
                        Pair(g, ff, "시간당", ph >= 0 ? ExpOcr.Korean(ph) : "계산 중…", L, 87, avail);

                        for (int i = 0; i < cells.Count; i++)
                        {
                            float cw = avail / cells.Count, cx = L + cw * (i + 0.5f);
                            Deco.Text(g, ff, cells[i].Name, cx, 124, Deco.Fit(ff, cells[i].Name, 14, 8, cw - 8), Deco.Label, 1);
                            Deco.Text(g, ff, cells[i].Value, cx, 145, Deco.Fit(ff, cells[i].Value, 18, 9, cw - 8), cells[i].Gold ? Deco.Gold : Deco.White, 1);
                            if (i > 0) Deco.VLine(g, L + cw * i, 111, 36);
                        }

                        double ut = (DateTime.Now - upAt).TotalSeconds / UpSec;
                        if (upText != null && ut >= 0 && ut < 1) DrawUp(g, ff, R, 52 - (float)ut * 14, (float)Math.Min(1, (1 - ut) * 2.2), u);
                    }
                }
                Finish(bmp);
            }
        }

        // [옅은 이름] [흰 값]
        static void Pair(Graphics g, FontFamily ff, string name, string value, float x, float y, float avail)
        {
            float q = Deco.Text(g, ff, name, x, y, 14, Deco.Label, 0) + 8;
            Deco.Text(g, ff, value, x + q, y, Deco.Fit(ff, value, 17, 9, avail - q), Deco.White, 0);
        }

        // 오른쪽에서 떠오르며 흐려지는 "+120만" (글자 전체를 한꺼번에 흐리게 하려고 따로 그려서 얹음)
        void DrawUp(Graphics g, FontFamily ff, float right, float y, float alpha, float u)
        {
            float w = Deco.Width(ff, upText, 19) + 20;
            using (var tmp = new Bitmap((int)Math.Ceiling(w * u), (int)Math.Ceiling(40 * u), PixelFormat.Format32bppArgb))
            {
                using (Graphics q = Graphics.FromImage(tmp)) { Deco.Begin(q); q.ScaleTransform(u, u); Deco.Text(q, ff, upText, 10, 28, 19, Deco.Up, 0); }
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
                    var st = g.Save(); g.ResetTransform();
                    g.DrawImage(tmp, new Rectangle((int)((right + 10 - w) * u), (int)((y - 28) * u), tmp.Width, tmp.Height), 0, 0, tmp.Width, tmp.Height, GraphicsUnit.Pixel, ia);
                    g.Restore(st);
                }
            }
        }
    }
}
