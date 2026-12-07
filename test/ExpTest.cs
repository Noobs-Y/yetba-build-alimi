using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using BuildAlimi;
using Windows.Graphics.Imaging;

class ExpTest
{
    // 사용법: ExpTest.exe <이미지> x y w h <결과txt>
    static int Main(string[] args)
    {
        string err;
        if (!MapOcr.Init(out err)) { Console.WriteLine("INIT FAIL " + err); return 1; }
        var sb = new System.Text.StringBuilder();
        using (Bitmap full = Load(args[0]))
        using (Bitmap crop = full.Clone(new Rectangle(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4])), full.PixelFormat))
        {
            crop.Save(args[5] + ".crop.png", ImageFormat.Png);
            for (int m = 0; m < 2; m++) using (Bitmap pp = ExpOcr.Preprocess(crop, m, 3, false)) pp.Save(args[5] + ".pp" + m + ".png", ImageFormat.Png);
            ExpOcr.Read(crop);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ExpReadInfo r = ExpOcr.Read(crop);
            sw.Stop();
            sb.AppendLine("VALUE=" + r.Value + "  (" + ExpOcr.Korean(r.Value) + ")  TIME=" + sw.ElapsedMilliseconds + "ms");
            foreach (string l in r.Lines) sb.AppendLine("  " + l);
        }
        File.WriteAllText(args[5], sb.ToString(), new System.Text.UTF8Encoding(true));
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
