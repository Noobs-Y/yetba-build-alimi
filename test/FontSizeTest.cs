using System;using System.Drawing;using System.IO;using System.Text;using System.Windows.Forms;
namespace BuildAlimi { static class FontSizeTest {
  // 글씨가 있는 줄(오른쪽 부분, 태그 제외)이 비었는지: [x0,x1]·[y0,y1] 안에 밝은 픽셀 수
  static int Ink(Bitmap b,int x0,int x1,int y0,int y1){ int n=0; for(int y=Math.Max(0,y0);y<Math.Min(b.Height,y1);y++) for(int x=x0;x<Math.Min(b.Width,x1);x++){ Color c=b.GetPixel(x,y); if(c.A>200&&c.R+c.G+c.B>(b.Width<420?300:480)) n++; } return n; }
  [STAThread] static int Main(string[] a){ try { return Run(a); } catch(Exception e){ Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace); Environment.Exit(99); return 99; } }
  static int Run(string[] a){ Console.OutputEncoding=Encoding.UTF8; string dir=a[0]; Directory.CreateDirectory(dir); Native.MakeDpiAware(); Theme.Init(); BuildData.Load(); int bad=0;
    var ex=new ExpOverlayForm(); ex.HasRegion=true; var t=new ExpTracker(); t.Current=1000000000; t.Begin(); t.StartTime=DateTime.Now.AddMinutes(-30); t.Current=1379200000; ex.T=t; ex.Location=new Point(-9000,300); ex.Show(); ex.Location=new Point(-9000,300);
    var ov=new OverlayForm(); ov.ShowClock=false; ov.ShowNext=true; ov.Mode=OverlayForm.ModeShow; ov.Def=BuildData.Grounds[0].Builds[0]; ov.Stage=18; ov.Location=new Point(-9000,900); ov.Show(); ov.Location=new Point(-9000,900);
    foreach(string fn in new[]{"맑은 고딕","굴림","Noto Sans KR"}) for(int s=8;s<=72;s+=2){
      var f=new Font(fn,s,FontStyle.Bold); float em=f.SizeInPoints*Theme.Dpi/72f; string p=Path.Combine(dir,"t.png");
      ex.MainFont=f; ex.Width=(int)(em*17)+60; ex.DebugSavePath=p; ex.Render(); int r1;
      using(var b=new Bitmap(p)){ float pad=em*.7f, sm=Math.Max(10f,em*.5f); int y0=(int)(pad+sm*1.75f+em*.4f+em*1.45f), y1=(int)(y0+em*0.75f); r1=Ink(b,(int)(em*3.6f),b.Width-(int)pad,y0,y1); if(s==72||s==18||s==8||s==10) b.Save(Path.Combine(dir,"exp_"+fn+s+".png")); }
      ov.MainFont=f; ov.Width=(int)(em*17)+60; ov.DebugSavePath=p; ov.Render(); int r2;
      using(var b=new Bitmap(p)){ r2=Ink(b,(int)(em*3.2f),b.Width-(int)(em*.7f),(int)(b.Height*0.62),(int)(b.Height*0.80)); if(s==72||s==18||s==8||s==10) b.Save(Path.Combine(dir,"ov_"+fn+s+".png")); }
      double k1=r1/(em*em), k2=r2/(em*em); bool ok=k1>0.01&&k2>0.01; if(!ok){ bad++; Console.WriteLine(fn+" "+s+" 시간당="+k1.ToString("0.00")+" NEXT="+k2.ToString("0.00")+" 이상"); } else if(s%16==8) Console.WriteLine(fn+" "+s+" 시간당="+k1.ToString("0.00")+" NEXT="+k2.ToString("0.00")); }
    Console.WriteLine(bad==0?"PASS":"FAIL "+bad); Environment.Exit(bad); return bad; } } }
