using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BuildAlimi
{
    // Win+화살표 창 이동: 자리 계산, 키 받기 켜짐·꺼짐, 실제 창 위치. 창을 화면에 띄우지 않음 (게임 방해 안 함)
    //   빈 폴더에 exe를 두고 실행 (그 폴더에 설정 파일이 생김)
    static class WinMoveTest
    {
        const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static int bad;
        static void Ck(string n, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; }

        [STAThread]
        static int Main()
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Rectangle A = new Rectangle(0, 0, 1920, 1160), B = new Rectangle(1920, 0, 2560, 1400), w = new Rectangle(500, 300, 800, 600);
            var one = new[] { A }; var two = new[] { A, B };
            Ck("왼쪽", WinMove.Target(w, A, one, 0) == new Point(0, 300));
            Ck("위", WinMove.Target(w, A, one, 1) == new Point(500, 0));
            Ck("오른쪽", WinMove.Target(w, A, one, 2) == new Point(1120, 300));
            Ck("아래", WinMove.Target(w, A, one, 3) == new Point(500, 560));
            Ck("모니터 하나, 끝에서 한 번 더 = 그대로", WinMove.Target(new Rectangle(1120, 300, 800, 600), A, one, 2) == new Point(1120, 300));
            Ck("오른쪽 끝에서 한 번 더 = 옆 모니터 왼쪽 끝", WinMove.Target(new Rectangle(1120, 300, 800, 600), A, two, 2) == new Point(1920, 300));
            Ck("왼쪽 끝에서 한 번 더 = 앞 모니터 오른쪽 끝", WinMove.Target(new Rectangle(1920, 700, 800, 600), B, two, 0) == new Point(1120, 560));

            using (var f = new MainForm())
            {
                IntPtr h = f.Handle;
                MethodInfo on = typeof(MainForm).GetMethod("OnActivated", BF), off = typeof(MainForm).GetMethod("OnDeactivate", BF);
                FieldInfo hk = typeof(MainForm).GetField("moveHook", BF);
                on.Invoke(f, new object[] { EventArgs.Empty });
                Ck("활성일 때 키 받기 켜짐", (IntPtr)hk.GetValue(f) != IntPtr.Zero);
                off.Invoke(f, new object[] { EventArgs.Empty });
                Ck("다른 창으로 가면 꺼짐", (IntPtr)hk.GetValue(f) == IntPtr.Zero);
                MethodInfo mv = typeof(MainForm).GetMethod("MoveTo", BF);
                Rectangle wa = Screen.FromHandle(h).WorkingArea; Size sz = f.Size;
                f.Location = new Point(wa.X + 100, wa.Y + 60);
                mv.Invoke(f, new object[] { 0 }); Ck("창 왼쪽 끝", f.Left == wa.Left);
                mv.Invoke(f, new object[] { 2 }); Ck("창 오른쪽 끝", f.Right == wa.Right);
                mv.Invoke(f, new object[] { 1 }); Ck("창 위 끝", f.Top == wa.Top);
                mv.Invoke(f, new object[] { 3 }); Ck("창 아래 끝", f.Bottom == wa.Bottom);
                Ck("크기 그대로, 창은 안 띄움", f.Size == sz && !f.Visible);
            }
            Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAIL");
            return bad;
        }
    }
}
