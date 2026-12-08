using System;
using System.Windows.Forms;
using BuildAlimi;

class HuntKeysTest
{
    static int fail;
    static void Eq(object a, object b, string what) { if (!Equals(a, b)) { fail++; Console.WriteLine("FAIL " + what + ": " + a + " != " + b); } }

    static void Main()
    {
        Eq(HuntKeys.Name(Keys.F1), "F1", "이름 F1");
        Eq(HuntKeys.Name(Keys.F5 | Keys.Control | Keys.Shift), "Ctrl+Shift+F5", "이름 조합");
        Eq(HuntKeys.Name(Keys.D3 | Keys.Alt), "Alt+3", "이름 숫자");
        Eq(HuntKeys.Name(Keys.Oemtilde), "`", "이름 `");
        Eq(HuntKeys.Mods(Keys.F1), 0x4000u, "mods 없음");
        Eq(HuntKeys.Mods(Keys.F1 | Keys.Control | Keys.Alt | Keys.Shift), 0x4007u, "mods 전부");
        Eq(HuntKeys.Vk(Keys.F2 | Keys.Control), 0x71u, "vk F2");
        Eq(HuntKeys.Usable(Keys.ControlKey | Keys.Control), false, "Ctrl만");
        Eq(HuntKeys.Usable(Keys.Escape), false, "Esc");
        Eq(HuntKeys.Usable(Keys.F12), true, "F12");
        Eq(HuntKeys.Parse(((int)(Keys.F3 | Keys.Control)).ToString(), Keys.F1), Keys.F3 | Keys.Control, "ini 읽기");
        Eq(HuntKeys.Parse("", Keys.F1), Keys.F1, "ini 없음");
        Eq(HuntKeys.Parse("abc", Keys.F2), Keys.F2, "ini 이상한 값");
        Eq(HuntKeys.Parse(((int)Keys.Escape).ToString(), Keys.F2), Keys.F2, "ini Esc");
        Console.WriteLine(fail == 0 ? "ALL PASS" : fail + " FAIL");
    }
}
