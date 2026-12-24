using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Reflection; using System.Text; using System.Windows.Forms; using BuildAlimi;
// 균열 맵 이름 테스트: 차원의균열만 균열로 보는지 + 잘못 배운 모양 무시 + 실제 화면 흐름(지도·빌드 뜨는지)
// 사용법: RiftNameTest.exe <test\균열이름>
class RiftNameTest {
  static int fails; const BindingFlags F = BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
  static void Ck(string n, bool ok, object d){ Console.WriteLine((ok?"  OK   ":"  FAIL ")+n+"  "+d); if(!ok) fails++; }
  static object G(object o,string n){ return typeof(MainForm).GetField(n,F).GetValue(o); }
  static void S(object o,string n,object v){ typeof(MainForm).GetField(n,F).SetValue(o,v); }
  static void Names(string dir,string label){
    int ok=0,all=0; float worst=0; string bad="";
    foreach(string f in Directory.GetFiles(dir,"*.png")) foreach(double p in new[]{1.0,0.8,0.9,1.15,1.3}) using(var b0=new Bitmap(f)) using(var b=new Bitmap((int)(b0.Width*p),(int)(b0.Height*p))){
      using(Graphics g=Graphics.FromImage(b)){ g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.DrawImage(b0,0,0,b.Width,b.Height); }
      string n=Path.GetFileNameWithoutExtension(f); float d; string r=MapNames.Identify(MapNames.Extract(b),out d); bool want=n.StartsWith("균열"); all++; if(want) worst=Math.Max(worst,d);
      if((r=="균열")==want && (want||r==null)) ok++; else if(want && r==null && MapDigits.Read(b)==null | (MapDigits.Read(b)!=null && MapDigits.Read(b).Label!=n.Split((char)95)[1]+"굴")){ ok++; bad+=" (숫자부터 못 읽음 "+n+"@"+p+")"; } else bad+=" "+n+"@"+p+"→"+(r??"모름")+d.ToString("0.00"); }
    Ck(label+": 이름 알아보기", ok==all, ok+"/"+all+" 균열 최대 차이 "+worst.ToString("0.000")+bad); }
  [STAThread] static void Main(string[] a){
    Console.OutputEncoding=Encoding.UTF8; string dir=a[0], bd=AppDomain.CurrentDomain.BaseDirectory;
    MapNames.NoSave=true; File.Copy(Path.Combine(dir,"잘못배운모양.txt"),MapNames.FilePath,true); MapNames.ReloadForTest(); Names(dir,"잘못 배운 파일이 있어도");
    MainForm.SnapDir=bd; Theme.Init(); var f=new MainForm(); var h=f.Handle; var ov=(OverlayForm)G(f,"overlay"); ov.Location=new Point(-6000,400); ov.Show(); ov.Location=new Point(-6000,400);
    S(f,"region",new Rectangle(792,23,460,42)); ((ToggleSwitch)G(f,"tSaveFail")).Checked=false; ((ToggleSwitch)G(f,"tVoice")).Checked=false;
    var gr=BuildData.FindGround("균열"); var on=typeof(MainForm).GetMethod("OnRecognized",F);
    foreach(BuildDef bld in gr.Builds){ S(f,"curGround",gr); S(f,"curBuild",bld); S(f,"shownStage",-1);
      string bad=""; int n=0;
      foreach(string s in new[]{"고양이굴_1","균열_2","고양이굴_3","균열_4","균열_5","균열_6","균열_7","균열_8","균열_9","균열_10","균열_11","균열_12","균열_13","균열_14","균열_15","대방성악어굴_6","균열_16","균열_17","균열_18","균열_19","균열_20","낙양천구굴_1","균열_22","균열_23","균열_24","균열_25","천상계심부_0"}){
        int want=s.StartsWith("균열")?int.Parse(s.Split('_')[1]):-1; n++;
        for(int i=0;i<2;i++){ var b=new Bitmap(Path.Combine(dir,s+".png")); int cur=(int)G(f,"shownStage"), nx=bld.Has(cur)?bld.NextStage(cur):-1; on.Invoke(f,new object[]{b,MapOcr.Recognize(b,StageCode.X(bld.Has(cur)?cur:-1),StageCode.X(nx),delegate(int q){return bld.HasX(q);})}); }
        int got=(int)G(f,"shownStage"); string pic=(string)G(f,"picPath"); bool po = want<0 || (pic!=null && pic.Contains("\\균열\\"+want+"굴."));
        if(got!=want || (want>0 && ov.Mode!=OverlayForm.ModeShow) || !po) bad+=" "+s+"→"+got+"/"+pic; }
      Ck("균열 "+bld.Name+": 굴마다 빌드·지도", bad=="", n+"곳"+bad); }
    Console.WriteLine(fails==0?"ALL PASS":fails+" FAIL"); Environment.Exit(fails);
  } }
