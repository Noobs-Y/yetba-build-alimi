using System;
using System.IO;
using System.Text;

namespace BuildAlimi
{
    // 인식실패 폴더: 기록.txt 는 2MB 를 넘으면 최근 1MB 만, 그림은 최근 200장만 남김
    static class FailLog
    {
        public const int Max = 2 * 1024 * 1024, Keep = 1024 * 1024, Pics = 200;
        static readonly object gate = new object();

        public static void Add(string dir, string text)
        {
            lock (gate)
            {
                string f = Path.Combine(dir, "기록.txt");
                File.AppendAllText(f, text, new UTF8Encoding(true));
                try { Trim(f); } catch { }
                try { TrimPics(dir); } catch { }
            }
        }

        static void Trim(string f)
        {
            long len = new FileInfo(f).Length;
            if (len <= Max) return;
            byte[] b = new byte[Keep]; int n = 0;
            using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                s.Seek(len - Keep, SeekOrigin.Begin);
                int r; while (n < Keep && (r = s.Read(b, n, Keep - n)) > 0) n += r;
            }
            int at = Array.IndexOf(b, (byte)10, 0, n) + 1;     // 글자나 줄 중간에서 자르지 않게 다음 줄부터
            string tmp = f + ".tmp";
            using (var o = new FileStream(tmp, FileMode.Create)) { o.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3); o.Write(b, at, n - at); }
            File.Replace(tmp, f, null);                        // 다 쓴 뒤에 바꿈 (도중에 꺼져도 기록이 안 깨짐)
        }

        // 오래된 순으로 지움 (이름순이면 "좌표_"·"경험치_" 가 뒤라 맵 이름 그림만 지워짐)
        static void TrimPics(string dir)
        {
            FileInfo[] files = new DirectoryInfo(dir).GetFiles("*.png");
            if (files.Length <= Pics) return;
            Array.Sort(files, delegate(FileInfo x, FileInfo y) { return x.LastWriteTime.CompareTo(y.LastWriteTime); });
            for (int i = 0; i < files.Length - Pics; i++) files[i].Delete();
        }
    }
}