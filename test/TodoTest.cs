using System;
using System.IO;
using System.Text;
using BuildAlimi;

// 숙제 체크리스트 데이터·초기화 테스트
// 사용법: TodoTest.exe  (임시 폴더만 씀)
class TodoTest
{
    static int fails = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + "  " + detail);
        if (!ok) fails++;
    }

    static string Names(System.Collections.Generic.List<TodoItem> l)
    {
        var sb = new StringBuilder();
        foreach (TodoItem t in l) sb.Append(t.Name).Append(t.Done ? "(v)" : "").Append(',');
        return sb.ToString();
    }

    static int Main()
    {
        // 기본 목록
        TodoList d = TodoList.Parse(TodoList.DefaultText);
        Check("기본 일일", Names(d.Daily) == "응모권(캐릭명),", Names(d.Daily));
        Check("기본 주간", Names(d.Weekly) == "백호왕,해골왕,용왕용마,", Names(d.Weekly));
        TodoList rt = TodoList.Parse(d.ToText());
        Check("저장 왕복", Names(rt.Daily) == Names(d.Daily) && Names(rt.Weekly) == Names(d.Weekly), "");
        TodoList messy = TodoList.Parse("# 메모\r\n무시\r\n[ 주간 ]\r\n  a  \r\n\r\n[일일]\r\nb\r\n");
        Check("헤더 공백·주석·빈 줄", Names(messy.Daily) == "b," && Names(messy.Weekly) == "a,", Names(messy.Daily) + " / " + Names(messy.Weekly));

        // 날짜 키
        DateTime sun = new DateTime(2026, 12, 13, 23, 59, 59), mon = new DateTime(2026, 12, 14, 0, 0, 0);
        Check("주 키 일요일", TodoList.WeekKey(sun) == "2026-12-07", TodoList.WeekKey(sun));
        Check("주 키 월요일", TodoList.WeekKey(mon) == "2026-12-14", TodoList.WeekKey(mon));
        Check("일 키 자정", TodoList.DayKey(new DateTime(2026, 12, 8, 23, 59, 59)) != TodoList.DayKey(new DateTime(2026, 12, 9, 0, 0, 0)), "");

        // 꺼졌다 켜졌을 때
        TodoList a = TodoList.Parse(TodoList.DefaultText);
        a.ResetIfNeeded(sun);
        a.Weekly[0].Done = true;
        string st = a.StateText();
        TodoList b1 = TodoList.Parse(TodoList.DefaultText); b1.ApplyState(st, mon);
        Check("일 23:59:59 체크 → 월 00:00 풀림", !b1.Weekly[0].Done, st.Replace("\n", " / "));
        TodoList b2 = TodoList.Parse(TodoList.DefaultText); b2.ApplyState(st, new DateTime(2026, 12, 13, 22, 0, 0));
        Check("같은 주엔 유지", b2.Weekly[0].Done, "");
        TodoList b3 = TodoList.Parse(TodoList.DefaultText); b3.ApplyState("", mon);
        Check("저장된 상태 없음", !b3.Weekly[0].Done && !b3.Daily[0].Done, "");

        // 켜 둔 채 자정 넘김
        DateTime tue = new DateTime(2026, 12, 8, 23, 59, 59), wed = new DateTime(2026, 12, 9, 0, 0, 0);
        TodoList c = TodoList.Parse(TodoList.DefaultText);
        c.ResetIfNeeded(tue);
        c.Daily[0].Done = true; c.Weekly[1].Done = true;
        Check("같은 날엔 초기화 안 함", !c.ResetIfNeeded(tue) && c.Daily[0].Done, "");
        bool changed = c.ResetIfNeeded(wed);
        Check("자정 넘김 → 일일만 풀림", changed && !c.Daily[0].Done && c.Weekly[1].Done, "");
        c.ResetIfNeeded(new DateTime(2026, 12, 13, 12, 0, 0));
        Check("일요일엔 주간 유지", c.Weekly[1].Done, "");
        c.ResetIfNeeded(mon);
        Check("월요일 0시 주간 풀림", !c.Weekly[1].Done, "");

        // 편집
        TodoList e = TodoList.Parse(TodoList.DefaultText);
        Check("빈 이름 거부", !e.Add(false, "") && !e.Add(false, "   "), "");
        Check("중복 거부", !e.Add(true, "백호왕") && !e.Add(true, " 백호왕 "), "");
        Check("특수문자 정리", e.Add(false, " a|b\tc ") && e.Daily[1].Name == "a b c", e.Daily[1].Name);
        Check("이름 고치기 중복 거부", !e.Rename(true, 0, "해골왕") && e.Weekly[0].Name == "백호왕", "");
        e.Weekly[0].Done = true;
        Check("이름 고치기 (체크 유지)", e.Rename(true, 0, "백호왕2") && e.Weekly[0].Name == "백호왕2" && e.Weekly[0].Done, "");
        e.Move(true, 0, -1);
        Check("맨 위에서 위로 = 그대로", e.Weekly[0].Name == "백호왕2", "");
        e.Move(true, 0, 1);
        Check("아래로", Names(e.Weekly) == "해골왕,백호왕2(v),용왕용마,", Names(e.Weekly));
        e.Move(true, 2, 1);
        Check("맨 아래에서 아래로 = 그대로", Names(e.Weekly) == "해골왕,백호왕2(v),용왕용마,", "");
        e.Remove(true, 0);
        Check("지우기", Names(e.Weekly) == "백호왕2(v),용왕용마,", Names(e.Weekly));
        Check("상태 저장 이름 특수문자", TodoList.Parse(e.ToText()).Daily[1].Name == "a b c", "");

        // 메모장으로 고친 뒤 다시 읽기
        TodoList m = TodoList.Parse(TodoList.DefaultText);
        m.Weekly[1].Done = true;
        m.MergeFrom(TodoList.Parse("[주간]\r\n새것\r\n해골왕\r\n"));
        Check("다시 읽어도 체크 유지", Names(m.Weekly) == "새것,해골왕(v),", Names(m.Weekly));

        // 파일
        string f = Path.Combine(Path.GetTempPath(), "todo_test_숙제목록.txt");
        if (File.Exists(f)) File.Delete(f);
        TodoList lf = TodoList.LoadOrCreate(f);
        Check("없으면 기본으로 만듦", File.Exists(f) && Names(lf.Weekly) == "백호왕,해골왕,용왕용마,", "");
        lf.Add(false, "출석");
        lf.Save(f);
        Check("저장 후 다시 읽기", Names(TodoList.LoadOrCreate(f).Daily) == "응모권(캐릭명),출석,", "");
        File.WriteAllText(f, "[일일]\r\n안시\r\n", Encoding.GetEncoding(949));
        Check("ANSI 파일도 읽음", Names(TodoList.LoadOrCreate(f).Daily) == "안시,", Names(TodoList.LoadOrCreate(f).Daily));
        File.Delete(f);

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAIL");
        return fails;
    }
}
