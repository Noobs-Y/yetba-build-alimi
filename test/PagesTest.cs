using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 출력창·알림 화면 스위치: 저장 → 다시 불러오기, 사냥 기록 스위치 둘이 같이 움직임, 처치 수 끄기, 미리보기 그림
    //   빈 폴더에 exe를 두고 실행 (그 폴더에 설정 파일이 생김)
    static class PagesTest
    {
        const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static int bad;
        static void Ck(string n, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; }
        static T Get<T>(MainForm f, string n) { return (T)typeof(MainForm).GetField(n, BF).GetValue(f); }
        static void Set(MainForm f, string n, object v) { typeof(MainForm).GetField(n, BF).SetValue(f, v); }
        static void Call(MainForm f, string n) { typeof(MainForm).GetMethod(n, BF, null, Type.EmptyTypes, null).Invoke(f, null); }

        [STAThread]
        static int Main()
        {
            string[] names = { "tShow", "tNext", "tClock", "tExp2", "tExpShow", "tKill", "tPicShow", "tSkill", "tTodo", "tPet", "tLock", "tCapture", "tVoice", "tMagiVoice", "tMagiNum", "tMagiBar", "tMagiParty", "tMagiFollow", "cMagi", "cPar" };
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string s in Directory.GetFiles(dir, "*.ini")) File.Delete(s);
            var a = new MainForm();
            Ck("처음엔 처치 수·사냥 기록 켜짐 (예전 설정에 없던 값)", Get<ToggleSwitch>(a, "tKill").Checked && Get<ToggleSwitch>(a, "tExp2").Checked && Get<ToggleSwitch>(a, "tExpShow").Checked);
            Get<ToggleSwitch>(a, "tExp2").Checked = false;
            Ck("출력창 화면에서 끄면 사냥 기록 화면도 꺼짐", !Get<ToggleSwitch>(a, "tExpShow").Checked && !Get<Form>(a, "expOv").Visible);
            Get<ToggleSwitch>(a, "tExpShow").Checked = true;
            Ck("반대로도 같이 움직임", Get<ToggleSwitch>(a, "tExp2").Checked);

            // 하나씩 뒤집어 저장 → 새로 불러와 그대로인지
            foreach (string n in names)
            {
                bool was = Get<ToggleSwitch>(a, n).Checked;
                Get<ToggleSwitch>(a, n).Checked = !was; Call(a, "SaveSettings");
                using (var b = new MainForm())
                {
                    bool same = true; string diff = "";
                    foreach (string m in names) if (Get<ToggleSwitch>(b, m).Checked != Get<ToggleSwitch>(a, m).Checked) { same = false; diff += " " + m; }
                    Ck(n + " 저장·불러오기" + diff, same && Get<ToggleSwitch>(b, n).Checked == !was);
                }
                Get<ToggleSwitch>(a, n).Checked = was;
            }

            // 처치 수: 균열 빌드에서 켜짐/꺼짐
            GroundDef rift = null; foreach (GroundDef g in BuildData.Grounds) if (KillTracker.IsRift(g.Name)) rift = g;
            IntPtr h = a.Handle; Set(a, "curGround", rift); Set(a, "curBuild", rift.Builds[0]);
            Get<ToggleSwitch>(a, "tKill").Checked = true; Call(a, "UpdateKills"); bool on = (bool)typeof(MainForm).GetField("killOn", BF).GetValue(a);
            Get<ToggleSwitch>(a, "tKill").Checked = false; bool off = (bool)typeof(MainForm).GetField("killOn", BF).GetValue(a);
            Ck("균열에서 처치 수 켬/끔", on && !off);

            // 미리보기: 창을 띄우지 않고도 그림이 나오고, 글꼴 크기에 따라 달라짐
            var ov = new OverlayForm(); ov.Locked = true; ov.Def = rift.Builds[0]; ov.Stage = rift.Builds[0].Min; ov.Mode = OverlayForm.ModeShow; ov.Width = 340;
            var t0 = DateTime.Now; Bitmap p1 = ov.Shot(); double ms = (DateTime.Now - t0).TotalMilliseconds;
            Ck("미리보기 그림 있음, 창은 안 생김 (" + ms.ToString("0") + "ms)", p1 != null && !MainForm.Empty(p1) && !ov.IsHandleCreated);
            foreach (float fs in new[] { 8f, 72f })
            {
                Get<OverlayForm>(a, "overlay").MainFont = new Font("맑은 고딕", fs, FontStyle.Bold);
                foreach (string pg in new[] { "출력창", "알림" })
                    using (var b = new Bitmap(a.Width, a.Height)) using (Graphics g = Graphics.FromImage(b))
                    {
                        Exception x = null;
                        try { typeof(MainForm).GetMethod(pg == "알림" ? "PaintVoicePage" : "PaintOutPage", BF).Invoke(a, new object[] { g }); } catch (Exception e) { x = e; }
                        Ck(pg + " 화면 그리기, 글꼴 " + fs + (x != null ? " " + x.InnerException : ""), x == null);
                    }
            }
            Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAIL");
            return bad;
        }
    }

    partial class MainForm { internal static bool Empty(Bitmap b) { return Solid(b).IsEmpty; } }
}
