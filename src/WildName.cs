using System;
using System.Drawing;
using System.Windows.Forms;

namespace BuildAlimi
{
    // ── 목록에 없는 맵: 받아 둔 지도를 띄우고, 없으면 받기 (WildMaps 가 켜진 PC에서만) ──
    partial class MainForm
    {
        string wildPath;             // 지금 띄울 받아 둔 지도 (없으면 null)
        NameSig wildSig; string wildLabel; int wildCount;
        string wildName;             // 글자로 읽은 지금 맵 이름 (못 읽었거나 아직이면 null)
        bool wildRead, wildReading;  // 이 이름 그림을 읽어 봤는지 / 읽는 중인지

        // [굴 그림 ▾] → 굴 그림 한 번에 받기 / 멈추기 (지도받기.txt 가 있는 PC에서만 메뉴에 보임)
        void CavesClick()
        {
            if (WildMaps.CaveRunning) { WildMaps.StopCaves(); return; }   // 출입구 받기도 이걸로 멈춤
            int n = WildMaps.AllCaves().Count;
            if (MessageBox.Show(this, "옛바지지에서 사냥터 굴 그림 " + n + "장을 천천히 받을까요?\r\n\r\n10~20분쯤 걸려요. 이미 받은 굴은 건너뛰고, 게임하면서 켜 둬도 돼요.\r\n예전 굴 그림은 지우지 않아요.", AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!WildMaps.StartCaves(delegate { BeginInvoke((Action)delegate { UpdatePic(); MessageBox.Show(this, WildMaps.CaveState, AppTitle + " 굴 그림 받기"); }); }))
                MessageBox.Show(this, WildMaps.CaveState.Length > 0 ? WildMaps.CaveState : "지금 다른 지도를 받는 중이에요. 잠시 뒤에 다시 눌러 주세요.", AppTitle);
        }

        void PortalsClick()
        {
            int n = WildMaps.NeedPortals().Count;
            if (n == 0) { MessageBox.Show(this, "받아 둔 지도의 출입구를 모두 알고 있어요.", AppTitle); return; }
            if (MessageBox.Show(this, "받아 둔 지도 " + n + "곳의 출입구 좌표를 옛바지지에서 천천히 받을까요?\r\n\r\n" + Math.Max(1, n * 3 / 60) + "~" + Math.Max(2, n * 5 / 60) + "분쯤 걸려요. 게임하면서 켜 둬도 돼요.", AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!WildMaps.StartPortals(delegate { BeginInvoke((Action)delegate { UpdatePic(); MessageBox.Show(this, WildMaps.CaveState, AppTitle + " 출입구 받기"); }); }))
                MessageBox.Show(this, WildMaps.CaveState.Length > 0 ? WildMaps.CaveState : "지금 다른 지도를 받는 중이에요. 잠시 뒤에 다시 눌러 주세요.", AppTitle);
        }

        void SetWild(string p) { if (p == wildPath) return; wildPath = p; UpdatePic(); }

        // 이름 글자까지 보면 아는 사냥터가 아닌 맵: "유적"은 끝 글자만 비교해서 "12지신의유적" 같은 이름도 잡힘 (진짜는 제1폭염도유적처럼 "제"로 시작)
        //   레이드는 번호 없는 방이라 굴 그림을 이름으로 찾아야 함 (레이드 빌드를 안 골라도 뜨게)
        public static bool KnownByText(string ground, string name) { return ground == "레이드" ? false : ground != "유적" || name == null || name.StartsWith("제"); }

        void NoteWild(Bitmap bmp, OcrResultInfo res, int code, bool ok)
        {
            if (!WildMaps.Any || res.Name == null) return;   // 이름이 잠깐 가려짐 → 그대로
            string label = StageCode.Label(code);
            // 이름 그림이 조금이라도 달라지면 글자를 다시 읽음 (용의꼬리 ↔ 용의다리 는 0.11 밖에 안 다름)
            float df = wildSig == null || label != wildLabel ? 1f : MapNames.Diff(wildSig, res.Name);
            if (df > 0.004f)
            {
                wildSig = res.Name; wildLabel = label; wildCount = 1; wildRead = false;
                if (df > MapNames.SameMax) { wildName = null; SetWild(null); }
            }
            else wildCount++;
            if (!wildRead && !wildReading && wildCount >= 2)
            {
                wildReading = true;
                NameSig sig = wildSig; var copy = (Bitmap)bmp.Clone(); NameSig at = res.Name;
                new System.Threading.Thread(delegate()
                {
                    string why = null, name = null;
                    try { using (copy) name = WildMaps.ReadName(copy, at, label, out why); } catch (Exception ex) { why = "맵 이름 읽기 실패: " + ex.Message; }
                    if (why != null) WildMaps.Note(why);
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            wildReading = false;
                            if (wildSig != sig) return;     // 그사이 다른 맵으로 감 → 다시 읽음
                            wildRead = true; wildName = name;
                        });
                    }
                    catch { }
                }) { IsBackground = true }.Start();
            }
            if (!wildRead) return;
            // 아는 사냥터이거나, 고른 빌드의 굴이거나, 고른 사냥터의 이름 모양을 아직 몰라 가릴 수 없을 때는 손대지 않음
            bool seen = nameSeen != null && KnownByText(nameSeen, wildName);
            if (seen && wildName != null) WildMaps.Note("\"" + wildName + "\" → 이미 아는 사냥터(" + nameSeen + ")라 안 받음");
            if (seen || (curBuild != null && ok) || (curBuild == null && curGround != null && !MapNames.HasAny(curGround.Name))) { SetWild(null); return; }
            string p = WildMaps.Find(wildName);
            SetWild(p);
            if (p != null || wildName == null || wildCount < 4 || (wildCount != 4 && wildCount % 20 != 0)) return;   // 2초쯤 같은 맵이어야 (지나가는 맵은 안 찾음), 그 뒤엔 10초마다
            string nm = wildName;
            WildMaps.Request(nm, wildSig, label, delegate { BeginInvoke((Action)delegate { if (wildName == nm) SetWild(WildMaps.Find(nm)); }); });
        }
    }
}