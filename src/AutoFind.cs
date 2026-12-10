using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BuildAlimi
{
    // 화면 인식 영역 자동 찾기: 게임 화면을 한 장 찍어 맵 이름 글자와 프로필 창(경험치 아이콘)을 찾음
    static class AutoFind
    {
        public static Action<string> Debug;

        public class Result
        {
            public Rectangle Map = Rectangle.Empty, Profile = Rectangle.Empty; // 화면 좌표
            public double IconScore = -1;
            public int MapStage = -1, MapNameChars = -1;
        }

        // shot = 게임 창 안쪽(client)을 찍은 그림, client = 그 그림의 화면 위치
        public static Result Find(Bitmap shot, Rectangle client)
        {
            var r = new Result();
            Rectangle all = new Rectangle(Point.Empty, shot.Size);
            try
            {
                Rectangle m = FindMapName(shot, all);
                if (!m.IsEmpty)
                {
                    using (Bitmap crop = shot.Clone(m, PixelFormat.Format32bppArgb))
                    {
                        OcrResultInfo res = MapOcr.Recognize(crop, -1, -1, null);
                        r.MapStage = res.Stage; r.MapNameChars = res.NameChars;
                    }
                    m.Offset(client.Location);
                    r.Map = m;
                }
            }
            catch { }
            try
            {
                Rectangle p = FindProfile(shot, all, out r.IconScore);
                if (!p.IsEmpty) { p.Offset(client.Location); r.Profile = p; }
            }
            catch { }
            return r;
        }

        // ── 프로필 창: 경험치 아이콘(모래더미)을 찾고 그 둘레 (신수 ~ 좌표) ──
        //   예시 그림(504×254, 영역 전체)에서 아이콘은 (148,146) 폭 92 → 아이콘 폭 기준 비율로 영역을 잡음
        public static Rectangle FindProfile(Bitmap shot, Rectangle all, out double score)
        {
            // 이 게임은 프로필 창이 오른쪽 아래에 있음 → 거기부터 보고, 없으면 전체
            Rectangle likely = new Rectangle(all.X + all.Width * 55 / 100, all.Y + all.Height * 50 / 100, all.Width * 45 / 100, all.Height * 50 / 100);
            Rectangle ic = ExpOcr.FindIconAnywhere(shot, likely, out score);
            if (ic.IsEmpty || score < 0.8)
            {
                double s2;
                Rectangle ic2 = ExpOcr.FindIconAnywhere(shot, all, out s2);
                if (s2 > score) { ic = ic2; score = s2; }
            }
            if (ic.IsEmpty) return Rectangle.Empty;
            double w = ic.Width;
            Rectangle reg = new Rectangle((int)Math.Round(ic.X - 1.65 * w), (int)Math.Round(ic.Y - 1.62 * w), (int)Math.Round(5.56 * w), (int)Math.Round(2.9 * w));
            reg.Intersect(all);
            return reg;
        }

        // ── 맵 이름: 게임 화면 맨 위 가운데쯤의 흰 글자 줄 ──
        public static Rectangle FindMapName(Bitmap shot, Rectangle all)
        {
            // 찾을 띠: 게임 그림판 맨 위, 내 캐릭이 서는 가운데(1920 기준 x 735) 둘레
            //   (왼쪽 위 버프 시간 같은 다른 흰 글자는 빼려고 좁게)
            double k, ox, oy;
            CamModel.View(all, out k, out ox, out oy);
            Rectangle band = Rectangle.FromLTRB((int)(ox + (CamModel.V1920X - 340) * k), all.Y, (int)(ox + (CamModel.V1920X + 340) * k), (int)(oy + 72 * k));
            band.Intersect(all);
            if (band.Width < 20 || band.Height < 10) return Rectangle.Empty;
            int W = band.Width, H = band.Height;
            bool[,] on = new bool[W, H];
            BitmapData bd = shot.LockBits(band, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] px = new byte[bd.Stride * H];
            Marshal.Copy(bd.Scan0, px, 0, px.Length);
            shot.UnlockBits(bd);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * bd.Stride + x * 4;
                    int b = px[i], g = px[i + 1], rr = px[i + 2];
                    int mn = Math.Min(rr, Math.Min(g, b)), mx = Math.Max(rr, Math.Max(g, b));
                    on[x, y] = mn >= 185 && mx - mn <= 45; // 흰색·밝은 회색 글자
                }
            // 거의 다 밝은 줄(흰 창 테두리·제목줄)은 지움: 글자에 붙으면 글자까지 한 덩어리가 됨
            for (int y = 0; y < H; y++)
            {
                int n = 0;
                for (int x = 0; x < W; x++) if (on[x, y]) n++;
                if (n > W * 6 / 10) for (int x = 0; x < W; x++) on[x, y] = false;
            }
            // 이어진 덩어리
            var boxes = new List<Rectangle>(); var counts = new List<int>();
            bool[,] seen = new bool[W, H];
            var st = new Stack<Point>();
            for (int y0 = 0; y0 < H; y0++)
                for (int x0 = 0; x0 < W; x0++)
                {
                    if (!on[x0, y0] || seen[x0, y0]) continue;
                    int l = x0, t = y0, rgt = x0, btm = y0, n = 0;
                    st.Push(new Point(x0, y0)); seen[x0, y0] = true;
                    while (st.Count > 0)
                    {
                        Point p = st.Pop(); n++;
                        if (p.X < l) l = p.X; if (p.X > rgt) rgt = p.X; if (p.Y < t) t = p.Y; if (p.Y > btm) btm = p.Y;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = p.X + dx, ny = p.Y + dy;
                                if (nx < 0 || ny < 0 || nx >= W || ny >= H || seen[nx, ny] || !on[nx, ny]) continue;
                                seen[nx, ny] = true; st.Push(new Point(nx, ny));
                            }
                    }
                    if (n >= 6) { boxes.Add(Rectangle.FromLTRB(l, t, rgt + 1, btm + 1)); counts.Add(n); }
                }
            if (boxes.Count == 0) return Rectangle.Empty;
            // 가장 큰 덩어리가 있는 줄을 글자 줄로 보고, 같은 줄에 가까이 붙은 덩어리를 묶음
            //   (띠 가운데 60% 안에 가운데가 있는 덩어리 중에서)
            int bi = -1;
            for (int i = 0; i < boxes.Count; i++)
            {
                int c = boxes[i].X + boxes[i].Width / 2;
                if (c < W / 5 || c > W * 4 / 5) continue;
                if (boxes[i].Height < 6 || boxes[i].Width > boxes[i].Height * 12) continue; // 가로로 긴 선(창 테두리 등)은 글자가 아님
                if (bi < 0 || counts[i] > counts[bi]) bi = i;
            }
            if (bi < 0) return Rectangle.Empty;
            Rectangle line = boxes[bi];
            int h0 = Math.Max(6, line.Height);
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int i = 0; i < boxes.Count; i++)
                {
                    Rectangle b = boxes[i];
                    if (line.Contains(b) || b.Height > h0 * 2) continue;
                    // 한글은 한 글자가 위아래 조각(ㅎ·ㅠ·ㅇ)으로 나뉨 → 가로로도 세로로도 가까우면 묶음
                    Rectangle near = Rectangle.Inflate(line, (int)(h0 * 1.2), (int)(h0 * 0.6));
                    if (!near.IntersectsWith(b)) continue;
                    Rectangle u = Rectangle.Union(line, b);
                    if (u.Height > h0 * 2.4 + 4) continue;
                    line = u; grew = true;
                }
            }
            // 2단계: 한 글자 높이를 알았으니 그 높이로 옆 글자들을 이어 붙임
            int hl = line.Height;
            grew = true;
            while (grew)
            {
                grew = false;
                for (int i = 0; i < boxes.Count; i++)
                {
                    Rectangle b = boxes[i];
                    if (line.Contains(b) || b.Height > hl * 1.3) continue;
                    Rectangle near = Rectangle.Inflate(line, hl, Math.Max(2, hl / 4));
                    if (!near.IntersectsWith(b)) continue;
                    Rectangle u = Rectangle.Union(line, b);
                    if (u.Height > hl * 1.35 + 2) continue;
                    line = u; grew = true;
                }
            }
            if (Debug != null) Debug("band=" + band + " line=" + line + " h0=" + h0 + " blobs=" + boxes.Count);
            if (line.Height < 6 || line.Width < line.Height) return Rectangle.Empty;
            // 맵마다 이름 길이가 달라서 넉넉하게: 폭은 글자 줄 + 양쪽 2글자, 최소 게임 화면 폭의 18%
            int th = line.Height;
            int cx = band.X + line.X + line.Width / 2, cy = band.Y + line.Y + line.Height / 2;
            int rw = Math.Max(line.Width + th * 4, all.Width * 18 / 100);
            int rh = (int)Math.Round(th * 1.9);
            Rectangle reg = new Rectangle(cx - rw / 2, cy - rh / 2, rw, rh);
            reg.Intersect(all);
            return reg;
        }
    }
}
