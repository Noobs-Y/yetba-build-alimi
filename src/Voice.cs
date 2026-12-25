using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BuildAlimi
{
    // 굴이 바뀔 때 음성 알림
    // 1순위: exe 옆 "음성" 폴더의 파일 (굴 내용과 같은 이름의 .mp3 / .wav)
    // 2순위: Windows 기본 한국어 음성(Heami)으로 읽기
    static class Voice
    {
        public static int Volume = 80; // 0~100
        static System.Speech.Synthesis.SpeechSynthesizer tts;
        const string Alias = "yetba_voice";

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string cmd, StringBuilder ret, int retLen, IntPtr hwnd);

        public static string Folder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "음성"); } }

        // 파일 이름: 굴 내용에서 파일명에 못 쓰는 문자만 _ 로
        public static string FileKey(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in text.Trim()) sb.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
            return sb.ToString();
        }

        // 읽을 문장: "(첫굴)지폭지술 / 마기+잡" → "지폭지술! 마기! 잡!"
        public static string Phrase(string text)
        {
            string s = Regex.Replace(text ?? "", @"\([^)]*\)", " ");
            var words = new List<string>();
            foreach (string w in Regex.Split(s, @"[\s/+,·]+"))
                if (w.Trim().Length > 0) words.Add(w.Trim());
            if (words.Count == 0) return "";
            return string.Join("! ", words.ToArray()) + "!";
        }

        public static string FindFile(string text)
        {
            string key = FileKey(text);
            // 1) exe 옆 "음성" 폴더 (사용자가 넣은 파일이 우선)
            foreach (string ext in new string[] { ".mp3", ".wav" })
            {
                string p = Path.Combine(Folder, key + ext);
                if (File.Exists(p)) return p;
            }
            // 2) exe 안에 내장된 음성 → 임시 폴더에 풀어서 재생
            byte[] data;
            if (Embedded().TryGetValue(key, out data))
            {
                try
                {
                    string dir = Path.Combine(Path.GetTempPath(), "YetbaBuildAlimi");
                    Directory.CreateDirectory(dir);
                    string hash;
                    using (var md5 = System.Security.Cryptography.MD5.Create())
                        hash = BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").Substring(0, 16);
                    string p = Path.Combine(dir, hash + ".mp3");
                    if (!File.Exists(p)) File.WriteAllBytes(p, data);
                    return p;
                }
                catch { }
            }
            return null;
        }

        static Dictionary<string, byte[]> embedded;
        // voices.bin 형식: [개수] ([이름길이][이름 UTF8][데이터길이][데이터]) 반복
        static Dictionary<string, byte[]> Embedded()
        {
            if (embedded != null) return embedded;
            embedded = new Dictionary<string, byte[]>();
            try
            {
                using (Stream s = typeof(Voice).Assembly.GetManifestResourceStream("voices.bin"))
                {
                    if (s == null) return embedded;
                    var r = new BinaryReader(s);
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                        byte[] data = r.ReadBytes(r.ReadInt32());
                        embedded[name] = data;
                    }
                }
            }
            catch { }
            return embedded;
        }

        // 지금 말하는 중인지 (Speak 를 부르는 화면 스레드에서만)
        public static bool Busy
        {
            get
            {
                try
                {
                    var sb = new StringBuilder(64);
                    if (mciSendString("status " + Alias + " mode", sb, 64, IntPtr.Zero) == 0 && sb.ToString() == "playing") return true;
                    return tts != null && tts.State == System.Speech.Synthesis.SynthesizerState.Speaking;
                }
                catch { return false; }
            }
        }

        public static void Stop()
        {
            try { mciSendString("close " + Alias, null, 0, IntPtr.Zero); } catch { }
            try { if (tts != null) tts.SpeakAsyncCancelAll(); } catch { }
        }

        public static void Speak(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Stop();
            string file = FindFile(text);
            if (file != null)
            {
                try
                {
                    string type = file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
                    if (mciSendString("open \"" + file + "\" type " + type + " alias " + Alias, null, 0, IntPtr.Zero) == 0)
                    {
                        if (type == "mpegvideo")
                            mciSendString("setaudio " + Alias + " volume to " + (Volume * 10), null, 0, IntPtr.Zero);
                        mciSendString("play " + Alias, null, 0, IntPtr.Zero);
                        return;
                    }
                }
                catch { }
            }
            try
            {
                if (tts == null)
                {
                    tts = new System.Speech.Synthesis.SpeechSynthesizer();
                    foreach (var v in tts.GetInstalledVoices())
                        if (v.VoiceInfo.Culture.Name == "ko-KR") { tts.SelectVoice(v.VoiceInfo.Name); break; }
                    tts.Rate = 3;
                }
                tts.Volume = Math.Max(0, Math.Min(100, Volume));
                tts.SpeakAsync(Phrase(text));
            }
            catch { }
        }
    }
}
