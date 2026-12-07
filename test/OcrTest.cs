using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using BuildAlimi;
using Windows.Graphics.Imaging;

class OcrTest
{
    // 사용법: OcrTest.exe <이미지경로> x y w h
    static int Main(string[] args)
    {
        string err;
        if (!MapOcr.Init(out err)) { Console.WriteLine("INIT FAIL " + err); return 1; }
        using (Bitmap full = Load(args[0]))
        {
            Console.WriteLine("SIZE=" + full.Width + "x" + full.Height);
            var r = new Rectangle(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]));
            using (Bitmap crop = full.Clone(r, full.PixelFormat))
            {
                crop.Save(args[0] + ".crop.png", ImageFormat.Png);
                Func<int, bool> valid = delegate(int s) { return s >= 1 && s <= 20; }; // 흉노족·동부여 기준
                MapOcr.Recognize(crop, -1, -1, valid); // 첫 실행 준비(측정 제외)
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var res = MapOcr.Recognize(crop, -1, -1, valid);
                sw.Stop();
                var sb = new System.Text.StringBuilder("TEXT=" + res.Text + "\r\nSTAGE=" + res.Stage + "\r\nTIME=" + sw.ElapsedMilliseconds + "ms (" + res.Candidates.Count + "개 방식)\r\n");
                foreach (var c in res.Candidates) sb.AppendLine("  [" + c.Variant + "] \"" + c.Text + "\" → " + c.Stage + (c.Weak ? " (글자)" : ""));
                File.WriteAllText(args[0] + ".txt", sb.ToString(), System.Text.Encoding.UTF8);
                Console.WriteLine("STAGE=" + res.Stage);
            }
        }
        return 0;
    }

    static Bitmap Load(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        {
            var ras = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var dw = new Windows.Storage.Streams.DataWriter(ras);
            dw.WriteBytes(data);
            MapOcr.Wait(dw.StoreAsync());
            ras.Seek(0);
            BitmapDecoder dec = MapOcr.Wait(BitmapDecoder.CreateAsync(ras));
            var pd = MapOcr.Wait(dec.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage));
            byte[] px = pd.DetachPixelData();
            int w = (int)dec.PixelWidth, h = (int)dec.PixelHeight;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, bd.Scan0 + y * bd.Stride, w * 4);
            bmp.UnlockBits(bd);
            return bmp;
        }
    }
}
