using System;
using System.Drawing;
using System.Windows.Forms;

namespace BuildAlimi
{
    // Win+화살표로 메인 창 옮기기. 테두리 없는 창이라 윈도우의 창 맞춤이 안 먹어서 직접 함.
    // 메인 창이 활성일 때만 키를 받아 다른 창의 Win+화살표에는 영향 없음. 크기는 그대로.
    public static class WinMove
    {
        // dir: 0 왼쪽, 1 위, 2 오른쪽, 3 아래 (VK_LEFT 0x25부터의 순서)
        // 이미 왼쪽·오른쪽 끝이면 그쪽 옆 모니터로 넘어감
        public static Point Target(Rectangle win, Rectangle area, Rectangle[] all, int dir)
        {
            int x = win.X, y = win.Y;
            if (dir == 0 || dir == 2)
            {
                bool left = dir == 0;
                bool atEdge = left ? win.Left <= area.Left : win.Right >= area.Right;
                if (atEdge)
                {
                    Rectangle best = Rectangle.Empty;
                    foreach (Rectangle a in all)
                    {
                        if (a == area) continue;
                        if (left && a.Left < area.Left && (best.IsEmpty || a.Left > best.Left)) best = a;
                        if (!left && a.Left > area.Left && (best.IsEmpty || a.Left < best.Left)) best = a;
                    }
                    if (!best.IsEmpty) { area = best; left = !left; } // 넘어간 모니터에서는 가까운 쪽 끝
                }
                x = left ? area.Left : area.Right - win.Width;
            }
            else y = dir == 1 ? area.Top : area.Bottom - win.Height;
            // 제목 줄이 화면 밖으로 나가지 않게
            x = Math.Max(area.Left, Math.Min(x, area.Right - win.Width));
            y = Math.Max(area.Top, Math.Min(y, area.Bottom - win.Height));
            return new Point(x, y);
        }
    }

    partial class MainForm
    {
        // Win+화살표는 윈도우가 차지하고 있어 RegisterHotKey가 안 됨(오류 1409) → 활성일 때만 키보드 훅으로 먼저 받음
        delegate IntPtr KeyProc(int code, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, KeyProc p, IntPtr mod, uint thread);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        IntPtr moveHook;
        KeyProc moveProc; // 훅이 걸린 동안 지워지지 않게 붙들어 둠

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (SnapDir != null || moveHook != IntPtr.Zero) return;
            if (moveProc == null) moveProc = MoveKey;
            moveHook = SetWindowsHookEx(13, moveProc, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
        }

        void ReleaseMoveKeys()
        {
            if (moveHook != IntPtr.Zero) UnhookWindowsHookEx(moveHook);
            moveHook = IntPtr.Zero;
        }

        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        IntPtr MoveKey(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && (int)w == 0x100) // WM_KEYDOWN (Alt 조합은 다른 메시지)
            {
                int vk = System.Runtime.InteropServices.Marshal.ReadInt32(l);
                if (vk >= 0x25 && vk <= 0x28 && (Down(0x5B) || Down(0x5C)) && !Down(0x10) && !Down(0x11))
                {
                    // 화살표를 가로채면 윈도우는 Win만 눌렀다 뗀 줄 알고 시작 메뉴를 엶 → 아무 일도 안 하는 키를 하나 넣어 막음
                    keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero);
                    int dir = vk - 0x25;
                    BeginInvoke(new Action(delegate { MoveTo(dir); }));
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(moveHook, code, w, l);
        }

        void MoveTo(int dir)
        {
            if (WindowState != FormWindowState.Normal) return;
            Screen[] ss = Screen.AllScreens;
            var all = new Rectangle[ss.Length];
            for (int i = 0; i < ss.Length; i++) all[i] = ss[i].WorkingArea;
            Location = WinMove.Target(Bounds, Screen.FromHandle(Handle).WorkingArea, all, dir);
            DelaySave();
        }
    }
}