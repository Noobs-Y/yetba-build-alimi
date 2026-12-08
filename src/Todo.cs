using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BuildAlimi
{
    // 숙제 체크리스트 데이터
    //   목록: exe 옆 숙제목록.txt ([일일] / [주간] 아래 한 줄에 하나, 메모장으로도 고칠 수 있음)
    //   체크 상태: 설정 ini (StateText) — 일일은 매일 00:00, 주간은 월요일 00:00에 풀림
    public class TodoItem
    {
        public string Name;
        public bool Done;
    }

    public class TodoList
    {
        public const string FileName = "숙제목록.txt";
        public const string DefaultText =
            "# 숙제 체크리스트 목록 (체크리스트 창에서 바로 고쳐도 되고, 여기서 고쳐도 돼요)\r\n" +
            "# [일일]은 매일 0시, [주간]은 월요일 0시에 체크가 풀려요\r\n" +
            "\r\n[일일]\r\n응모권(캐릭명)\r\n" +
            "\r\n[주간]\r\n백호왕\r\n해골왕\r\n용왕용마\r\n";

        public readonly List<TodoItem> Daily = new List<TodoItem>();
        public readonly List<TodoItem> Weekly = new List<TodoItem>();
        string dayKey, weekKey; // 지금 체크가 어느 날·어느 주 것인지

        public List<TodoItem> Of(bool weekly) { return weekly ? Weekly : Daily; }

        public static string DayKey(DateTime t) { return t.ToString("yyyy-MM-dd"); }

        public static string WeekKey(DateTime t)
        {
            int back = ((int)t.DayOfWeek + 6) % 7; // 월=0 … 일=6
            return t.Date.AddDays(-back).ToString("yyyy-MM-dd");
        }

        public static string Clean(string s)
        {
            if (s == null) return "";
            s = s.Replace('\t', ' ').Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Trim();
        }

        public static TodoList Parse(string text)
        {
            var l = new TodoList();
            List<TodoItem> cur = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string h = line.Substring(1, line.Length - 2).Replace(" ", "");
                    cur = h == "일일" ? l.Daily : h == "주간" ? l.Weekly : null;
                    continue;
                }
                if (cur == null) continue;
                string n = Clean(line);
                if (n.Length > 0 && Find(cur, n) < 0) cur.Add(new TodoItem { Name = n });
            }
            return l;
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            string[] head = DefaultText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            sb.Append(head[0]).Append("\r\n").Append(head[1]).Append("\r\n");
            sb.Append("\r\n[일일]\r\n");
            foreach (TodoItem t in Daily) sb.Append(t.Name).Append("\r\n");
            sb.Append("\r\n[주간]\r\n");
            foreach (TodoItem t in Weekly) sb.Append(t.Name).Append("\r\n");
            return sb.ToString();
        }

        static string ReadText(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('﻿'); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(949).GetString(b); }
        }

        public static TodoList LoadOrCreate(string path)
        {
            try
            {
                if (File.Exists(path)) return Parse(ReadText(path));
                TodoList d = Parse(DefaultText);
                d.Save(path);
                return d;
            }
            catch { return Parse(DefaultText); }
        }

        public void Save(string path)
        {
            try { File.WriteAllText(path, ToText(), new UTF8Encoding(true)); } catch { }
        }

        // ── 체크 상태 ──
        static string Done(List<TodoItem> l)
        {
            var names = new List<string>();
            foreach (TodoItem t in l) if (t.Done) names.Add(t.Name);
            return string.Join("\t", names.ToArray());
        }

        public string StateText()
        {
            return (dayKey ?? "") + "|" + Done(Daily) + "\n" + (weekKey ?? "") + "|" + Done(Weekly);
        }

        static void Apply(List<TodoItem> l, string line, string key)
        {
            int i = line.IndexOf('|');
            if (i < 0 || line.Substring(0, i) != key) return;
            foreach (string n in line.Substring(i + 1).Split('\t'))
            {
                int k = Find(l, n);
                if (k >= 0) l[k].Done = true;
            }
        }

        public void ApplyState(string state, DateTime now)
        {
            dayKey = DayKey(now); weekKey = WeekKey(now);
            string[] lines = (state ?? "").Split('\n');
            if (lines.Length > 0) Apply(Daily, lines[0], dayKey);
            if (lines.Length > 1) Apply(Weekly, lines[1], weekKey);
        }

        // 날·주가 바뀌었으면 체크를 풂. 바뀐 게 있으면 true
        public bool ResetIfNeeded(DateTime now)
        {
            bool changed = false;
            string d = DayKey(now), w = WeekKey(now);
            if (dayKey != d)
            {
                if (dayKey != null) foreach (TodoItem t in Daily) t.Done = false;
                dayKey = d; changed = true;
            }
            if (weekKey != w)
            {
                if (weekKey != null) foreach (TodoItem t in Weekly) t.Done = false;
                weekKey = w; changed = true;
            }
            return changed;
        }

        // ── 편집 ──
        static int Find(List<TodoItem> l, string name)
        {
            for (int i = 0; i < l.Count; i++) if (l[i].Name == name) return i;
            return -1;
        }

        public bool Add(bool weekly, string name)
        {
            string n = Clean(name);
            List<TodoItem> l = Of(weekly);
            if (n.Length == 0 || Find(l, n) >= 0) return false;
            l.Add(new TodoItem { Name = n });
            return true;
        }

        public bool Rename(bool weekly, int i, string name)
        {
            string n = Clean(name);
            List<TodoItem> l = Of(weekly);
            if (i < 0 || i >= l.Count || n.Length == 0) return false;
            int k = Find(l, n);
            if (k >= 0 && k != i) return false;
            l[i].Name = n;
            return true;
        }

        public void Remove(bool weekly, int i)
        {
            List<TodoItem> l = Of(weekly);
            if (i >= 0 && i < l.Count) l.RemoveAt(i);
        }

        public void Move(bool weekly, int i, int delta)
        {
            List<TodoItem> l = Of(weekly);
            int j = i + delta;
            if (i < 0 || i >= l.Count || j < 0 || j >= l.Count) return;
            TodoItem t = l[i]; l[i] = l[j]; l[j] = t;
        }

        // 파일을 다시 읽었을 때: 새 목록을 쓰되 같은 이름의 체크는 유지
        public void MergeFrom(TodoList fresh)
        {
            foreach (bool w in new[] { false, true })
            {
                List<TodoItem> old = Of(w), nw = fresh.Of(w);
                foreach (TodoItem t in nw) { int k = Find(old, t.Name); t.Done = k >= 0 && old[k].Done; }
                old.Clear(); old.AddRange(nw);
            }
        }
    }
}
