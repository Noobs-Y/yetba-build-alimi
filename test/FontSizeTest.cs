using System;using System.Drawing;using System.IO;using System.Text;using System.Windows.Forms;
namespace BuildAlimi { static class FontSizeTest {
  // 글씨가 있는 줄(오른쪽 부분, 태그 제외)이 비었는지: [x0,x1]·[y0,y1] 안에 밝은 픽셀 수
  static int Ink(Bitmap b,int x0,int x1,int y0,int y1){ int n=0; for(int y=Math.Max(0,y0);y<Math.Min(b.Height,y1);y++) for(int x=x0;x<Math.Min(b.Width,x1);x++){ Color c=b.GetPixel(x,y); if(c.A>200&&c.R+c.G+c.B>480) n++; } return n; }
  [STAThread] static int Main(string[] a){ try { return Run(a); } catch(Exception e){ Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace); Environment.Exit(99); return 99; } }
  static int Run(string[] a){ Console.OutputEncoding=Encoding.UTF8; string dir=a[0]; Directory.CreateDirectory(dir); Native.MakeDpiAware(); Theme.Init(); BuildData.Load(); int bad=0;
    var ex=new ExpOverlayForm(); ex.HasRegion=true; var t=new ExpTracker(); t.Current=1000000000; t.Begin(); t.StartTime=DateTime.Now.AddMinutes(-30); t.Current=1379200000; ex.T=t; ex.Location=new Point(-9000,300); ex.Show(); ex.Location=new Point(-9000,300);
    var ov=new OverlayForm(); ov.ShowClock=false; ov.ShowNext=true; ov.Mode=OverlayForm.ModeShow; ov.Def=BuildData.Grounds[0].Builds[0]; ov.Stage=18; ov.Location=new Point(-9000,900); ov.Show(); ov.Location=new Point(-9000,900);
    foreach(string fn in new[]{"맑은 고딕","굴림","Noto Sans KR"}) for(int s=8;s<=72;s+=2){
      var f=new Font(fn,s,FontStyle.Bold); float em=f.SizeInPoints*Theme.Dpi/72f; string p=Path.Combine(dir,"t.png"); int w=(int)(em*17)+60; float u=Deco.Unit(f,w,250), ue=Deco.Unit(f,w,230);
      ex.MainFont=f; ex.Width=w; ex.DebugSavePath=p; ex.Render(); var r=new double[5];
      using(var b=new Bitmap(p)){ r[0]=Ink(b,(int)(10*ue),(int)(120*ue),(int)(8*ue),(int)(24*ue)); r[1]=Ink(b,(int)(10*ue),(int)(200*ue),(int)(32*ue),(int)(60*ue)); r[2]=Ink(b,(int)(62*ue),(int)(200*ue),(int)(72*ue),(int)(90*ue)); if(s==72||s==18||s==8) b.Save(Path.Combine(dir,"exp_"+fn+s+".png")); }
      ov.MainFont=f; ov.Width=w; ov.DebugSavePath=p; ov.Render();
      using(var b=new Bitmap(p)){ r[3]=Ink(b,(int)(110*u),(int)(240*u),(int)(32*u),(int)(64*u)); r[4]=Ink(b,(int)(145*u),(int)(260*u),(int)(74*u),b.Height); if(s==72||s==18||s==8) b.Save(Path.Combine(dir,"ov_"+fn+s+".png")); }
      bool ok=true; string line=""; for(int k=0;k<5;k++){ double d=r[k]/((k<3?ue:u)*(k<3?ue:u)); line+=" "+d.ToString("0"); if(d<15) ok=false; }
      if(!ok) bad++; if(!ok||s%16==8) Console.WriteLine(fn+" "+s+" (상태 획득 시간당 할것 다음)"+line+(ok?"":" 이상")); }
    Console.WriteLine(bad==0?"PASS":"FAIL "+bad); Environment.Exit(bad); return bad; } } }
