using System;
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
        static readonly Color CA = Theme.Hex(0x3DDC97), CB = Theme.Hex(0x38D6FF);

        public ExpOverlayForm()
        {
            Text = MainForm.AppTitle + " 사냥 기록";
            ShowClock = true; // 1초마다 다시 그림 (타이머)
        }

        public static string Clock(TimeSpan t)
        {
            return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        static string Short(TimeSpan t)
        {
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : t.Minutes + ":" + t.Seconds.ToString("00");
        }

        // 지금 굴·바퀴 한 줄 (빌드를 고른 상태에서 사냥 중일 때)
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

        protected override void RenderCore()
        {
            int W = Math.Max(MinimumSize.Width, Width);
            float em = MainFont.SizeInPoints * Theme.Dpi / 72f;
            float pad = em * 0.7f;
            float smallPx = Math.Max(10f, em * 0.5f);
            ExpTracker t = T ?? new ExpTracker();

            string status; Color stColor;
            if (t.Hunting && t.Start < 0) { status = "시작 경험치 읽는 중"; stColor = Theme.Gold; }
            else if (t.Hunting) { status = "● 사냥중"; stColor = Theme.Bad; }
            else if (t.Finished) { status = "■ 종료"; stColor = Theme.Dim; }
            else { status = "대기"; stColor = Theme.Dim; }
            string timer = Clock(t.Elapsed);

            string main; bool active = t.Hunting || t.Finished;
            float mainEm = em;
            if (!HasRegion) { main = "신수 ~ 좌표 위치를 설정하세요"; mainEm = em * 0.72f; active = false; }
            else if (active) main = "+" + ExpOcr.Korean(t.Gained);
            else { main = KeyStart + " 사냥 시작"; mainEm = em * 0.8f; }
            string rate = null;
            if (active) { long ph = t.PerHour; rate = ph >= 0 ? "시간당 " + ExpOcr.Korean(ph) : "계산 중…"; }
            string shardLine = active && Shards != null ? Shards.Text : null;
            string stageLine = StageText(S, t);
            string cur = t.Current >= 0 ? "현재 " + ExpOcr.Korean(t.Current) : (HasRegion ? "경험치 읽는 중…" : "");
            if (!t.Hunting && t.Finished) cur = KeyStart + " 새로 시작" + (cur.Length > 0 ? "  ·  " + cur : "");
            else if (t.Hunting) cur = KeyEnd + " 종료" + (cur.Length > 0 ? "  ·  " + cur : "");

            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var measureBmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(measureBmp))
            using (var smallFont = new Font(MainFont.FontFamily, smallPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var mainFont = new Font(MainFont.FontFamily, mainEm, MainFont.Style, GraphicsUnit.Pixel))
            using (var rateFont = new Font(MainFont.FontFamily, em * 0.62f, MainFont.Style, GraphicsUnit.Pixel))
            {
                float innerW = W - pad * 2;
                float hdrH = smallPx * 1.75f;
                float y = pad, yHdr = y;
                y += hdrH + em * 0.4f;
                SizeF mainSz = mg.MeasureString(main, mainFont, (int)innerW, sf);
                float yMain = y; y += mainSz.Height + em * 0.2f;
                float tagW = mg.MeasureString("EXP/h", smallFont, 1000, sf).Width + smallPx * 1.0f;
                float yRate = 0, rateH = 0;
                if (rate != null) { rateH = Math.Max(em * 0.62f * 1.2f, smallPx * 1.5f); yRate = y + em * 0.1f; y = yRate + rateH + em * 0.1f; }
                float yShard = 0;
                if (shardLine != null) { yShard = y + em * 0.1f; y = yShard + smallPx * 1.35f; }
                float yStage = 0;
                if (stageLine != null) { yStage = y + em * 0.1f; y = yStage + smallPx * 1.35f; }
                float yCur = 0;
                if (cur.Length > 0) { yCur = y + em * 0.15f; y = yCur + smallPx * 1.3f; }
                y += pad;
                int H = (int)Math.Ceiling(y);

                using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.Clear(Color.Transparent);

                        RectangleF panel = new RectangleF(1, 1, W - 2.5f, H - 2.5f);
                        float rad = em * 0.6f;
                        int a = (int)(BgAlpha * 2.55f);
                        if (!locked) a = Math.Max(a, 40);
                        if (a > 0)
                        {
                            using (var b = Theme.Grad(panel, Color.FromArgb(a, Theme.Mix(BgColor, Color.White, 0.07f)), Color.FromArgb(a, BgColor), 90f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(CA, a * 40 / 255), Color.FromArgb(0, CB), 25f))
                                Theme.FillRound(g, panel, rad, b);
                            using (var b = Theme.Grad(panel, Theme.A(CA, Math.Min(220, a + 60)), Theme.A(CB, Math.Min(220, a + 60)), 0f))
                            using (var p = new Pen(b, Math.Max(1.2f, em * 0.06f))) Theme.StrokeRound(g, panel, rad, p);
                        }

                        // 시작/종료 플래시
                        double ft = (DateTime.Now - flashStart).TotalSeconds / FlashSec;
                        if (ft >= 0 && ft < 1)
                        {
                            float k = (float)(1 - ft); k = k * k;
                            using (var b = Theme.Grad(panel, Theme.A(CA, (int)(90 * k)), Theme.A(CB, 0), 90f)) Theme.FillRound(g, panel, rad, b);
                            using (var p = new Pen(Theme.A(Theme.Mix(CA, Color.White, 0.3f), (int)(255 * k)), em * 0.07f)) Theme.StrokeRound(g, panel, rad, p);
                        }

                        // ── 헤더: [사냥 기록] 상태 ....... 01:23:45 ──
                        string badge = "사냥 기록";
                        float bw = mg.MeasureString(badge, smallFont, 1000, sf).Width + smallPx * 1.3f;
                        RectangleF pill = new RectangleF(pad, yHdr, bw, hdrH);
                        using (var b = Theme.Grad(pill, CA, CB, 0f)) Theme.FillRound(g, pill, hdrH / 2, b);
                        using (var p = TextPath(badge, smallFont, smallPx, new RectangleF(pill.X + smallPx * 0.65f, pill.Y + (hdrH - smallPx * 1.15f) / 2 + smallPx * 0.08f, bw, hdrH), sf))
                        {
                            using (var sp = new Pen(Color.FromArgb(90, 0, 0, 0), smallPx * 0.18f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                            g.FillPath(Brushes.White, p);
                        }
                        float hx = pill.Right + smallPx * 0.6f;
                        Color stc = stColor;
                        if (t.Hunting && t.Start >= 0 && DateTime.Now.Second % 2 == 1) stc = Theme.Mix(stColor, Color.Black, 0.35f); // 1초마다 깜빡
                        using (var p = TextPath(status, smallFont, smallPx, new RectangleF(hx, yHdr + (hdrH - smallPx * 1.15f) / 2, 1000, hdrH), sf))
                        {
                            using (var sp = new Pen(Color.FromArgb(200, 0, 0, 0), smallPx * 0.2f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                            using (var b = new SolidBrush(stc)) g.FillPath(b, p);
                        }
                        float tPx = smallPx * 1.25f;
                        using (var tf = new Font(MainFont.FontFamily, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            float tw = mg.MeasureString(timer, tf, 1000, sf).Width;
                            RectangleF tr = new RectangleF(W - pad - tw - 2, yHdr + (hdrH - tPx * 1.15f) / 2, tw + 10, hdrH * 2);
                            using (var p = TextPath(timer, tf, tPx, tr, sf))
                            {
                                Color c = active ? Theme.Mix(TextColor, Color.White, 0.3f) : Theme.Mix(TextColor, Color.Gray, 0.5f);
                                DrawFancyText(g, p, tPx, c, Theme.Mix(c, Color.Gray, 0.2f), Color.Empty, new RectangleF(tr.X, yHdr, tw, hdrH));
                            }
                        }

                        // ── 획득량 ──
                        RectangleF mr = new RectangleF(pad, yMain, innerW, mainSz.Height + 4);
                        using (var p = TextPath(main, mainFont, mainEm, mr, sf))
                        {
                            Color top, bot, glow;
                            if (active) { top = Theme.Mix(TextColor, Color.White, 0.45f); bot = TextColor; glow = Theme.A(CA, 70); }
                            else { top = Theme.Mix(TextColor, Color.Gray, 0.35f); bot = Theme.Mix(TextColor, Color.Gray, 0.55f); glow = Color.Empty; }
                            DrawFancyText(g, p, mainEm, top, bot, glow, mr);
                        }

                        // ── EXP/h ──
                        if (rate != null)
                        {
                            RectangleF tag = new RectangleF(pad, yRate + (rateH - smallPx * 1.5f) / 2, tagW, smallPx * 1.5f);
                            using (var b = new SolidBrush(Theme.A(CB, 50))) Theme.FillRound(g, tag, tag.Height / 2, b);
                            using (var pn = new Pen(Theme.A(CB, 200), 1.2f)) Theme.StrokeRound(g, tag, tag.Height / 2, pn);
                            using (var p = TextPath("EXP/h", smallFont, smallPx * 0.85f, new RectangleF(tag.X + smallPx * 0.5f, tag.Y + smallPx * 0.25f, tagW, tag.Height), sf))
                            using (var b = new SolidBrush(Theme.Mix(CB, Color.White, 0.5f))) g.FillPath(b, p);
                            float nx = tag.Right + em * 0.35f;
                            // 칸 높이는 글씨 크기에 비례해 넉넉히 (한 줄이 칸보다 크면 줄이 통째로 안 그려짐. 예전 +4px 고정은 큰 글씨에서 숫자가 사라졌음)
                            RectangleF nr = new RectangleF(nx, yRate + (rateH - em * 0.62f * 1.15f) / 2, W - pad - nx, rateH + Math.Max(4, em * 0.3f));
                            using (var p = TextPath(rate, rateFont, em * 0.62f, nr, sf))
                            {
                                Color c = Theme.Mix(TextColor, Color.FromArgb(190, 230, 235), 0.5f);
                                DrawFancyText(g, p, em * 0.62f, c, Theme.Mix(c, Color.Gray, 0.2f), Color.Empty, nr);
                            }
                        }

                        // ── 차원의조각 ──
                        if (shardLine != null)
                            using (var p = TextPath(shardLine, smallFont, smallPx * 0.95f, new RectangleF(pad, yShard, innerW, smallPx * 1.5f), sf))
                            {
                                using (var sp = new Pen(Color.FromArgb(190, 0, 0, 0), smallPx * 0.2f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                                using (var b = new SolidBrush(Theme.Mix(Theme.Gold, Color.White, 0.25f))) g.FillPath(b, p);
                            }

                        // ── 지금 굴 · 바퀴 ──
                        if (stageLine != null)
                            using (var p = TextPath(stageLine, smallFont, smallPx * 0.95f, new RectangleF(pad, yStage, innerW, smallPx * 1.5f), sf))
                            {
                                using (var sp = new Pen(Color.FromArgb(190, 0, 0, 0), smallPx * 0.2f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                                using (var b = new SolidBrush(Theme.Mix(CB, Color.White, 0.35f))) g.FillPath(b, p);
                            }

                        // ── 현재 경험치 / 안내 ──
                        if (cur.Length > 0)
                            using (var p = TextPath(cur, smallFont, smallPx * 0.9f, new RectangleF(pad, yCur, innerW, smallPx * 1.5f), sf))
                            {
                                using (var sp = new Pen(Color.FromArgb(180, 0, 0, 0), smallPx * 0.18f) { LineJoin = LineJoin.Round }) g.DrawPath(sp, p);
                                using (var b = new SolidBrush(Theme.Mix(TextColor, Color.FromArgb(160, 165, 185), 0.7f))) g.FillPath(b, p);
                            }

                        if (!locked)
                        {
                            using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash })
                                Theme.StrokeRound(g, RectangleF.Inflate(panel, -3, -3), rad, p);
                            float gx = W - Theme.S(7), gy = H / 2f;
                            using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                                for (int i = -1; i <= 1; i++) g.FillEllipse(b, gx - 2, gy + i * Theme.S(6) - 2, 4, 4);
                        }
                    }
                    if (DebugSavePath != null) { bmp.Save(DebugSavePath, ImageFormat.Png); DebugSavePath = null; }
                    Push(bmp);
                }
            }
        }
    }
}
