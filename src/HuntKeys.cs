using System;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 사냥 시작·종료 단축키 (Keys 값 = 키 + Ctrl/Alt/Shift)
    static class HuntKeys
    {
        public const Keys DefaultStart = Keys.F1, DefaultEnd = Keys.F2;

        // 단축키로 쓸 수 있는 키인지 (Ctrl·Alt·Shift만 누른 것, Esc 등은 안 됨)
        public static bool Usable(Keys k)
        {
            Keys code = k & Keys.KeyCode;
            if (code == Keys.None || code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu
                || code == Keys.LControlKey || code == Keys.RControlKey || code == Keys.LShiftKey || code == Keys.RShiftKey
                || code == Keys.LMenu || code == Keys.RMenu || code == Keys.LWin || code == Keys.RWin
                || code == Keys.Escape || code == Keys.Apps) return false;
            return true;
        }

        // RegisterHotKey용 (MOD_ALT 1, MOD_CONTROL 2, MOD_SHIFT 4, MOD_NOREPEAT 0x4000)
        public static uint Mods(Keys k)
        {
            uint m = 0x4000;
            if ((k & Keys.Alt) != 0) m |= 1;
            if ((k & Keys.Control) != 0) m |= 2;
            if ((k & Keys.Shift) != 0) m |= 4;
            return m;
        }

        public static uint Vk(Keys k) { return (uint)(k & Keys.KeyCode); }

        public static string Name(Keys k)
        {
            string s = "";
            if ((k & Keys.Control) != 0) s += "Ctrl+";
            if ((k & Keys.Alt) != 0) s += "Alt+";
            if ((k & Keys.Shift) != 0) s += "Shift+";
            Keys c = k & Keys.KeyCode;
            string n;
            if (c >= Keys.D0 && c <= Keys.D9) n = ((int)(c - Keys.D0)).ToString();
            else if (c >= Keys.NumPad0 && c <= Keys.NumPad9) n = "Num" + (int)(c - Keys.NumPad0);
            else switch (c)
            {
                case Keys.Oemtilde: n = "`"; break;
                case Keys.OemMinus: n = "-"; break;
                case Keys.Oemplus: n = "="; break;
                case Keys.OemOpenBrackets: n = "["; break;
                case Keys.OemCloseBrackets: n = "]"; break;
                case Keys.OemPipe: n = "\\"; break;
                case Keys.OemSemicolon: n = ";"; break;
                case Keys.OemQuotes: n = "'"; break;
                case Keys.Oemcomma: n = ","; break;
                case Keys.OemPeriod: n = "."; break;
                case Keys.OemQuestion: n = "/"; break;
                case Keys.Prior: n = "PageUp"; break;
                case Keys.Next: n = "PageDown"; break;
                case Keys.Return: n = "Enter"; break;
                case Keys.Back: n = "Backspace"; break;
                case Keys.Capital: n = "CapsLock"; break;
                case Keys.Scroll: n = "ScrollLock"; break;
                case Keys.Pause: n = "Pause"; break;
                case Keys.Multiply: n = "Num*"; break;
                case Keys.Add: n = "Num+"; break;
                case Keys.Subtract: n = "Num-"; break;
                case Keys.Divide: n = "Num/"; break;
                case Keys.Decimal: n = "Num."; break;
                default: n = c.ToString(); break;
            }
            return s + n;
        }

        // ini 값 → 키 (없거나 못 쓰는 값이면 기본값)
        public static Keys Parse(string v, Keys def)
        {
            int i;
            if (v == null || !int.TryParse(v, out i)) return def;
            Keys k = (Keys)i;
            return Usable(k) ? k : def;
        }
    }
}
