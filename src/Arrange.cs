using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace BuildAlimi
{
    // 메인 창 추가 기능: 화면 인식 영역 자동 찾기, 출력창 자리 정리
    partial class MainForm
    {
        readonly FxButton autoFindBtn = new FxButton(), arrangeBtn = new FxButton();
        bool autoFinding;

        void BuildExtras()
        {
            autoFindBtn.Text = "자동으로 찾기"; autoFindBtn.Icon = "✦";
            autoFindBtn.Click += delegate { AutoFindRegions(); };
            Put(autoFindBtn, PRecog, CR - 160, 66, 160, 34);

            arrangeBtn.Text = "자리 정리"; arrangeBtn.Icon = "▦";
            arrangeBtn.Click += delegate { ArrangeWindows(); };
            Put(arrangeBtn, POut, CR - 140, 66, 140, 34);

            BuildPetUi();
            BuildMagiUi();
            BuildYtUi();
        }

        // 지금 보이는 우리 창들을 잠깐 숨기고 게임 화면을 찍음
        Bitmap CaptureGame(out Rectangle client)
        {
            client = CamModel.GameClient();
            var hidden = new List<Form>();
            foreach (Form f in Application.OpenForms)
                if (f.Visible && (f == this || overlay.CaptureVisible)) hidden.Add(f);
            foreach (Form f in hidden) f.Hide();
            Application.DoEvents();
            Thread.Sleep(300);
            Bitmap shot = new Bitmap(Math.Max(1, client.Width), Math.Max(1, client.Height), PixelFormat.Format32bppArgb);
            try { using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(client.Location, Point.Empty, client.Size); }
            finally
            {
                foreach (Form f in hidden) f.Show();
                Activate();
            }
            return shot;
        }

        void AutoFindRegions()
        {
            if (autoFinding) return;
            autoFinding = true;
            autoFindBtn.Text = "찾는 중…"; autoFindBtn.Invalidate();
            Rectangle client;
            Bitmap shot;
            try { shot = CaptureGame(out client); }
            catch (Exception ex) { autoFinding = false; autoFindBtn.Text = "자동으로 찾기"; MessageBox.Show(this, "화면을 찍지 못했어요.\n" + ex.Message, AppTitle); return; }
            var th = new Thread(delegate()
            {
                AutoFind.Result r = null;
                try { r = AutoFind.Find(shot, client); } catch { }
                finally { shot.Dispose(); }
                try { BeginInvoke((Action)delegate { AutoFindDone(r); }); } catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void AutoFindDone(AutoFind.Result r)
        {
            autoFinding = false;
            autoFindBtn.Text = "자동으로 찾기"; autoFindBtn.Invalidate();
            if (r == null) r = new AutoFind.Result();
            var msg = new List<string>();
            if (!r.Map.IsEmpty)
            {
                lock (regionLock) region = r.Map;
                ResetNameChars();
                shownStage = -1; candStage = -2; candCount = 0; lastRead = -1; manualStage = false;
                msg.Add("✔ 맵 이름 찾았어요" + (r.MapStage >= 0 ? " (" + StageCode.Title(r.MapStage) + ")" : ""));
            }
            else msg.Add("✘ 맵 이름을 못 찾았어요 — [맵 이름 위치설정]으로 직접 잡아 주세요");
            if (!r.Profile.IsEmpty)
            {
                lock (expLock) expRegion = r.Profile;
                tracker.ResetReading();
                ExpOcr.ResetIcon();
                expLastRead = -2;
                msg.Add("✔ 프로필 창(신수 ~ 좌표) 찾았어요");
            }
            else msg.Add("✘ 프로필 창을 못 찾았어요 — 게임에서 프로필 창을 연 다음 다시 눌러 주세요");
            SaveSettings();
            SyncExp();
            RefreshAll();
            Invalidate(false);
            MessageBox.Show(this, string.Join("\n", msg.ToArray()) + "\n\n아래 미리보기에 글자가 잘 들어왔는지 확인해 주세요.", AppTitle);
        }

        // ── 출력창 자리 정리: 게임 창 크기에 맞춰 쓰기 좋은 자리로 ──
        //   자리는 1920×1200 기준 좌표로 정해 두고 지금 게임 창 크기에 맞게 늘림 (CamModel.View)
        void ArrangeWindows()
        {
            Rectangle client = CamModel.GameClient();
            double k, ox, oy;
            CamModel.View(client, out k, out ox, out oy);
            Func<double, double, Point> P = (x, y) => new Point((int)Math.Round(ox + x * k), (int)Math.Round(oy + y * k));
            Rectangle canvas = Rectangle.FromLTRB(P(CamModel.Bar1920, 0).X, client.Top, P(1920 - CamModel.Bar1920, 0).X, client.Bottom);

            var before = new Dictionary<Form, Point>();
            foreach (Form f in new Form[] { overlay, expOv, todo, skillPanel }) before[f] = f.Location;

            // 빌드 출력창: 게임 그림판 왼쪽 위 (시계는 위에, 굴 그림은 옆·아래에 따라 붙음)
            Point po = P(225, 283);
            Rectangle ro = new Rectangle(po, overlay.Size);
            Rectangle mapR; lock (regionLock) mapR = region;
            if (!mapR.IsEmpty && ro.IntersectsWith(mapR)) ro.Y = mapR.Bottom + Theme.S(8);
            overlay.Location = ro.Location;

            // 사냥 기록창: 오른쪽 아이템 창 아래, 대화창 위
            Point pe = P(1440, 672);
            Rectangle re = new Rectangle(pe, expOv.Size);
            Rectangle expR; lock (expLock) expR = expRegion;
            if (!expR.IsEmpty && re.IntersectsWith(expR)) re.Y = expR.Top - re.Height - Theme.S(8);
            expOv.Location = re.Location;

            // 숙제·스킬 판: 게임 그림판 오른쪽 바깥 검은 곳에 자리가 있으면 거기, 없으면 그림판 오른쪽 끝 안쪽
            int gap = Theme.S(10);
            int side = Math.Max(todo.Width, skillPanel.Width);
            int tx = client.Right - canvas.Right >= side + gap * 2 ? canvas.Right + gap : canvas.Right - side - gap;
            todo.Location = new Point(tx, P(0, 140).Y);
            skillPanel.Location = new Point(tx, todo.Bottom + Theme.S(14));

            foreach (Form f in new Form[] { overlay, expOv, todo, skillPanel }) EnsureOnScreen(f);
            PlaceClock(); PlacePic();
            SaveSettings();
            if (MessageBox.Show(this, "출력창들을 게임 창에 맞춰 정리했어요.\n이대로 둘까요?\n\n[아니요]를 누르면 원래 자리로 돌아가요.", AppTitle,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
            {
                foreach (KeyValuePair<Form, Point> kv in before) kv.Key.Location = kv.Value;
                PlaceClock(); PlacePic();
                SaveSettings();
            }
        }
    }
}
