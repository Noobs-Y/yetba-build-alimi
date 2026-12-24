using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using BuildAlimi;

// 차원의조각 테스트: 개수 계산 + 채팅 줄 읽기 + 사냥기록 형식
// 사용법: ShardTest.exe [채팅_차원의조각57.png] [크기 %,크기 %...]  뒤 인자가 있으면 그 크기의 숫자 섞기 시험만 (나눠서 동시에 돌리기용)
//   (채팅 그림은 다른 사람 캐릭 이름이 있어 저장소엔 없음 → 없으면 읽기 시험은 건너뜀)
class ShardTest
{
    static int fails = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static DateTime now = new DateTime(2026, 12, 24, 20, 0, 0);
    static void See(ShardTracker t, params int[] vs) { foreach (int v in vs) { now = now.AddMilliseconds(600); t.Feed(v, now); } }
    static void Start(ShardTracker t) { now = now.AddMilliseconds(100); t.Begin(now); }

    static void Counting()
    {
        Console.WriteLine("[개수 계산]");
        var t = new ShardTracker();
        Start(t);
        Check("아직 안 떴으면 -", t.Text == "차원의조각 -" && t.RecordText == "", t.Text);
        See(t, -1, 57); Check("한 번만 읽히면 인정 안 함", t.Have == -1, t.Text);
        See(t, 57); Check("57 → +1", t.Gained == 1 && t.Have == 57, t.Text);
        See(t, 57, 57, 57, -1, 57, 57); Check("같은 줄이 남아 있거나 다시 보여도 +1", t.Gained == 1, t.Text);
        See(t, 58, 58); Check("58 → +2", t.Gained == 2, t.Text);
        See(t, 60, 60); Check("60 → +4", t.Gained == 4 && t.Text == "차원의조각 +4개 (현재 60개)", t.Text);
        See(t, 90, 60, 90, 60); Check("번갈아 읽히면(연속 아님) 무시", t.Gained == 4 && t.Have == 60, t.Text);
        See(t, 90, -1, 90, -1); Check("중간에 못 읽으면 연속 아님", t.Gained == 4 && t.Have == 60, t.Text);
        See(t, 41, 41); Check("60 → 41: 모은 개수 유지, 얻은 1개 +1", t.Gained == 5 && t.Have == 41, t.Text);
        See(t, 43, 43); Check("41 → 43: +2", t.Gained == 7, t.Text);
        Check("사냥기록 칸", t.RecordText == " | 차원의조각 +7개", t.RecordText);
        t.End(); See(t, 50, 50);
        Check("종료 후 뜬 줄은 안 셈", t.Gained == 7 && t.Have == 43, t.Text);

        Start(t); Check("시작할 때 떠 있던 줄(50) = 시작값, +0", t.Gained == 0 && t.Have == 50, t.Text);
        See(t, 50, 50); Check("그 줄이 남아 있어도 +0", t.Gained == 0, t.Text);
        See(t, 51, 51); Check("새 줄 51 → +1", t.Gained == 1, t.Text);
        t.End(); See(t, -1, -1);
        Start(t); Check("지난 사냥 개수 안 이어 씀", t.Gained == 0 && t.Have == -1, t.Text);
        See(t, 60, 60); Check("지난 사냥 51 → 이번 첫 줄 60 은 +1 (차이 9 아님)", t.Gained == 1, t.Text);

        t = new ShardTracker(); See(t, 57); Start(t); See(t, 57, 57);
        Check("시작 직전에 한 번만 읽힌 줄도 시작값", t.Gained == 0 && t.Have == 57, t.Text);
        t = new ShardTracker(); See(t, 57, 57, -1); Start(t); See(t, 57, 57);
        Check("시작 순간 마우스에 가려졌던 옛 줄도 안 셈", t.Gained == 0 && t.Have == 57, t.Text);
        t = new ShardTracker(); DateTime shot = now; now = now.AddSeconds(1); t.Begin(now); t.Feed(57, shot); See(t, 57, 57);
        Check("시작 전에 찍힌 화면이 늦게 와도 시작값", t.Gained == 0 && t.Have == 57, t.Text);
        See(t, 58, 58); t.Begin(now); Check("다시 시작하면 0부터", t.Gained == 0 && t.Have == 58, t.Text);
    }

    static void Record()
    {
        Console.WriteLine("[사냥기록 형식]");
        string path = Path.Combine(Path.GetTempPath(), "사냥기록_조각test.txt");
        string line = "2026-12-24 20:00:00 ~ 20:10:00 | 0:10:00 | 획득 1억 (100000000) | 시간당 6억 | 시작 1000 → 종료 100001000 | 빌드 제단-태성빌드 | 바퀴 2";
        string det = "\r\n    굴 | 1굴 | 2번 | 0:05:00 | 획득 5000만 (50000000) | 시간당 6억\r\n    바퀴 | 1바퀴 | 0:05:00 | 획득 5000만 (50000000) | 시간당 6억\r\n";
        var t = new ShardTracker(); Start(t); See(t, 57, 57, 60, 60);
        File.WriteAllText(path, line + det + line + t.RecordText + det, new UTF8Encoding(true));
        List<HuntRecord> r = HuntFile.Load(path);
        File.Delete(path);
        Check("옛 줄·새 줄 둘 다 읽힘", r.Count == 2, r.Count.ToString());
        if (r.Count != 2) return;
        Check("조각 칸이 있어도 나머지 값이 같음", r[0].Gain == r[1].Gain && r[0].Build == r[1].Build && r[0].Laps == r[1].Laps && r[0].ExpStart == r[1].ExpStart && r[0].ExpEnd == r[1].ExpEnd && !r[1].Broken,
            r[1].Gain + " " + r[1].Build + " " + r[1].Laps + "바퀴");
        Check("굴·바퀴 줄도 그대로", r[1].Stages.Count == 1 && r[1].LapList.Count == 1, "");
    }

    // ── 실제 채팅 그림에서 오려낸 글자로 다른 숫자 만들기 ──
    // 숫자 자리 (x, 줄 윗선 y, 흰 글자인지)
    static readonly int[][] Src = {
        new[] { 1244, 113, 1 }, new[] { 48, 47, 0 }, new[] { 636, 113, 1 }, new[] { 894, 113, 1 }, new[] { 773, 113, 1 },
        new[] { 200, 146, 0 }, new[] { 377, 113, 1 }, new[] { 215, 146, 0 }, new[] { 514, 113, 1 }, new[] { 651, 113, 1 } };

    static float InkOf(Color c, bool white) { return white ? Math.Max(0, Math.Min(1, (c.R - 140) / 100f)) : c.B > 100 && c.B > c.R - 20 ? Math.Max(0, (200 - c.R) / 200f) : 0; }

    static Bitmap WithNumber(Bitmap chat, string num)
    {
        var b = new Bitmap(chat.Width, chat.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.DrawImage(chat, 0, 0, chat.Width, chat.Height);
            g.DrawImage(chat, new Rectangle(196, 144, 160, 32), new Rectangle(500, 144, 160, 32), GraphicsUnit.Pixel);
        }
        double x = 200;
        foreach (char ch in num) { int[] s = Src[ch - '0']; Paste(chat, b, s[0], s[1], 14, (int)Math.Round(x), s[2] == 1); x += 15.23; }
        Paste(chat, b, 230, 146, 24, (int)Math.Round(x), false);
        return b;
    }

    static void Paste(Bitmap chat, Bitmap b, int sx, int sy, int w, int dx, bool white)
    {
        for (int y = 0; y < 28; y++)
            for (int x = 0; x < w; x++)
            {
                float k = InkOf(chat.GetPixel(sx + x, sy + y), white); if (k <= 0) continue;
                Color p = b.GetPixel(dx + x, 146 + y);
                b.SetPixel(dx + x, 146 + y, Color.FromArgb((int)(p.R * (1 - k)), (int)(p.G * (1 - k)), (int)(p.B + (173 - p.B) * k)));
            }
    }

    static Bitmap Scale(Bitmap b0, double p, InterpolationMode m)
    {
        int w = (int)(b0.Width * p), h = (int)(b0.Height * p);
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = m; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(b0, 0, 0, w, h); }
        return b;
    }

    static void Sizes(Bitmap full, string sizes)
    {
        Console.WriteLine("[여러 숫자 읽기]");
        Bitmap chat = full;

        var nums = new List<string>();
        for (int i = 0; i < 100; i++) nums.Add(i.ToString());
        nums.AddRange(new[] { "100", "101", "118", "356", "565", "689", "808", "999", "1234", "5678", "9056", "11111", "65536" });
        var modes = new[] { InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear, InterpolationMode.HighQualityBicubic };
        foreach (string ps in sizes.Split(',')) 
        {
            double p = int.Parse(ps) / 100.0;
            int ok = 0, none = 0, all = 0; var wrong = new List<string>(); var miss = new List<string>();
            foreach (string n in nums)
                using (Bitmap b0 = WithNumber(chat, n))
                using (Bitmap b1 = b0.Clone(new Rectangle(0, 110, 760, 100), PixelFormat.Format32bppArgb)) // 조각 줄 둘레만 (빠르게)
                    foreach (InterpolationMode m in modes)
                        using (Bitmap b = Scale(b1, p, m))
                        {
                            all++; int r = ShardOcr.Read(b, null);
                            if (r == int.Parse(n)) ok++; else if (r < 0) { none++; if (miss.Count < 12) miss.Add(n); } else wrong.Add(n + "→" + r);
                        }
            // 작은 화면에서 못 읽는 건 괜찮지만 틀리게 읽으면 안 됨. 70% 이상은 거의 다 읽어야 함
            Check("크기 " + (int)(p * 100 + .5) + "%", wrong.Count == 0 && (p < 0.7 || ok >= all * 95 / 100), "맞음 " + ok + "/" + all + ", 못 읽음 " + none + " " + string.Join(",", miss.ToArray()) + ", 틀림 " + wrong.Count + " " + string.Join(" ", wrong.ToArray()));
        }

    }

    static void Reading(Bitmap chat)
    {
        Console.WriteLine("[채팅 읽기]");
        var log = new StringBuilder();
        int v = ShardOcr.Read(chat, log);
        Check("실제 화면 57개", v == 57, v + "  " + log);

        // 여러 줄: 맨 아래(가장 새) 것만
        using (Bitmap b = WithNumber(chat, "58"))
        {
            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(chat, new Rectangle(12, 45, 1524, 32), new Rectangle(12, 144, 1524, 32), GraphicsUnit.Pixel);
            v = ShardOcr.Read(b, null); Check("위 57개, 아래 58개 → 58", v == 58, v.ToString());
        }
        // 조각 줄 지우기 (빈 줄로 덮음)
        using (Bitmap b = Scale(chat, 1, InterpolationMode.NearestNeighbor))
        {
            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(chat, new Rectangle(14, 144, 400, 32), new Rectangle(500, 144, 400, 32), GraphicsUnit.Pixel);
            log = new StringBuilder(); v = ShardOcr.Read(b, log); Check("다른 채팅만 있으면 안 읽음", v == -1, v + "  " + log);

            // 외치기(남색 바탕·흰 글자)에 "차원의조각: 57개"가 섞인 경우
            using (Bitmap c = Scale(b, 1, InterpolationMode.NearestNeighbor))
            {
                foreach (int at in new[] { 17, 206 })
                {
                    using (Graphics g = Graphics.FromImage(c)) g.DrawImage(chat, new Rectangle(14, 176, 700, 32), new Rectangle(1300, 77, 230, 32), GraphicsUnit.Pixel);
                    for (int y = 0; y < 28; y++) for (int x = 0; x < 240; x++)
                    { float k = InkOf(chat.GetPixel(17 + x, 146 + y), false); if (k > .3f) c.SetPixel(at + x, 179 + y, Color.White); }
                    v = ShardOcr.Read(c, null); Check("외치기에 섞인 글자 무시 (x " + at + ")", v == -1, v.ToString());
                }
            }
            // 파란 글자 줄이라도 맨 앞이 아니면 무시
            using (Bitmap c = Scale(b, 1, InterpolationMode.NearestNeighbor))
            {
                using (Graphics g = Graphics.FromImage(c)) { g.DrawImage(chat, new Rectangle(200, 144, 246, 32), new Rectangle(14, 144, 246, 32), GraphicsUnit.Pixel); g.DrawImage(chat, new Rectangle(14, 143, 186, 32), new Rectangle(14, 44, 186, 32), GraphicsUnit.Pixel); }
                v = ShardOcr.Read(c, null); Check("줄 중간의 \"차원의조각:\" 무시", v == -1, v.ToString());
            }
        }
        // 숫자 가림 (마우스 등)
        foreach (int[] r in new[] { new[] { 198, 16 }, new[] { 213, 16 }, new[] { 228, 26 }, new[] { 205, 30 }, new[] { 60, 40 } })
            using (Bitmap c = Scale(chat, 1, InterpolationMode.NearestNeighbor))
            {
                using (Graphics g = Graphics.FromImage(c)) g.DrawImage(chat, new Rectangle(r[0], 144, r[1], 32), new Rectangle(600, 144, r[1], 32), GraphicsUnit.Pixel);
                v = ShardOcr.Read(c, null); Check("글자 일부 가림 (x " + r[0] + "~" + (r[0] + r[1]) + ") → 못 읽음", v == -1, v.ToString());
            }
        // 화면 크기만 한 그림에서 걸리는 시간
        using (Bitmap big = new Bitmap(2560, 720, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(big)) { g.Clear(Color.FromArgb(90, 120, 60)); g.DrawImage(chat, 0, 420, chat.Width, chat.Height); }
            var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 20; i++) v = ShardOcr.Read(big, null);
            Check("2560×720 화면에서 57", v == 57, v + ", 한 번 " + sw.ElapsedMilliseconds / 20 + "ms");
        }
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length > 1) { using (var chat = new Bitmap(args[0])) Sizes(chat, args[1]); Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL"); return fails; }
        Counting();
        Record();
        if (args.Length > 0 && File.Exists(args[0])) using (var chat = new Bitmap(args[0])) Reading(chat);
        else Console.WriteLine("[채팅 읽기] 그림이 없어 건너뜀");
        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
