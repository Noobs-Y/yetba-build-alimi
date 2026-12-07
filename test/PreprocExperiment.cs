using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BuildAlimi;
using Windows.Media.Ocr;

// 전처리 방식별로 같은 이미지를 OCR 해서 비교하는 실험
// 사용법: PreprocExperiment.exe <결과.txt> <이미지> x y w h [<이미지> x y w h ...]
class PreprocExperiment
{
    static OcrEngine engine;

    static int Main(string[] args)
    {
        engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("ko"));
        var log = new StringBuilder();
        for (int i = 1; i + 4 < args.Length; i += 5)
        {
            using (Bitmap full = new Bitmap(args[i]))
            using (Bitmap crop = full.Clone(new Rectangle(int.Parse(args[i + 1]), int.Parse(args[i + 2]), int.Parse(args[i + 3]), int.Parse(args[i + 4])), PixelFormat.Format32bppArgb))
            {
                log.AppendLine("■ " + Path.GetFileName(args[i]));
                crop.Save(args[0] + "." + i + ".crop.png");
                Try(log, "A 현재(흰글씨 추출+4배 계단확대)", Prep(crop, true, 4, InterpolationMode.NearestNeighbor, 150));
                Try(log, "B 흰글씨 추출+4배 부드럽게", Prep(crop, true, 4, InterpolationMode.HighQualityBicubic, 150));
                Try(log, "C 흰글씨 추출+2배 계단", Prep(crop, true, 2, InterpolationMode.NearestNeighbor, 150));
                Try(log, "D 흰글씨 추출+2배 부드럽게", Prep(crop, true, 2, InterpolationMode.HighQualityBicubic, 150));
                Try(log, "E 흰글씨 기준 낮춤(120)+4배 부드럽게", Prep(crop, true, 4, InterpolationMode.HighQualityBicubic, 120));
                Try(log, "F 원본 색 그대로+4배 부드럽게", Prep(crop, false, 4, InterpolationMode.HighQualityBicubic, 0));
                Try(log, "G 원본 색 그대로+2배 부드럽게", Prep(crop, false, 2, InterpolationMode.HighQualityBicubic, 0));
                Try(log, "H 원본 그대로(확대 없음)", Prep(crop, false, 1, InterpolationMode.NearestNeighbor, 0));
                Try(log, "I 흰글씨 추출+3배 부드럽게", Prep(crop, true, 3, InterpolationMode.HighQualityBicubic, 150));
            }
        }
        File.WriteAllText(args[0], log.ToString(), Encoding.UTF8);
        return 0;
    }

    static void Try(StringBuilder log, string name, Bitmap b)
    {
        string t;
        try
        {
            var sb = MapOcr.ToSoftwareBitmap(b);
            var res = MapOcr.Wait(engine.RecognizeAsync(sb));
            var parts = new List<string>();
            foreach (var l in res.Lines) parts.Add(l.Text);
            t = string.Join(" / ", parts.ToArray());
        }
        catch (Exception ex) { t = "(오류 " + ex.Message + ")"; }
        string d;
        int st = MapOcr.Parse(t, out d);
        log.AppendLine("   " + name.PadRight(28) + " → \"" + t + "\"  굴=" + st);
        b.Dispose();
    }

    static Bitmap Prep(Bitmap src, bool whiteOnly, int scale, InterpolationMode mode, int thr)
    {
        Bitmap work = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(work)) g.DrawImage(src, 0, 0, src.Width, src.Height);
        if (whiteOnly)
        {
            BitmapData bd = work.LockBits(new Rectangle(0, 0, work.Width, work.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int len = bd.Stride * bd.Height;
            byte[] px = new byte[len];
            Marshal.Copy(bd.Scan0, px, 0, len);
            for (int i = 0; i < len; i += 4)
            {
                int bb = px[i], gg = px[i + 1], r = px[i + 2];
                int mn = Math.Min(r, Math.Min(gg, bb)), mx = Math.Max(r, Math.Max(gg, bb));
                byte v = (mn > thr && (mx - mn) < 70) ? (byte)0 : (byte)255;
                px[i] = v; px[i + 1] = v; px[i + 2] = v; px[i + 3] = 255;
            }
            Marshal.Copy(px, 0, bd.Scan0, len);
            work.UnlockBits(bd);
        }
        int pad = 10;
        Bitmap o = new Bitmap(src.Width * scale + pad * 2, src.Height * scale + pad * 2, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(o))
        {
            g.Clear(whiteOnly ? Color.White : Color.Black);
            g.InterpolationMode = mode;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(work, pad, pad, src.Width * scale, src.Height * scale);
        }
        work.Dispose();
        return o;
    }
}
