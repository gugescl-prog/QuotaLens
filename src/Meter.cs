using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Text;
using System.Linq;
using System.Threading;

namespace QuotaLens {
public class Cap {
 public double? used_percent {get;set;}
 public int window_minutes {get;set;}
 public long resets_at {get;set;}
 public int left {get{return Math.Max(0,(int)Math.Round(100-used_percent.GetValueOrDefault(),MidpointRounding.AwayFromZero));}}
 public DateTime until {get{return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(resets_at).ToLocalTime();}}
 public bool Valid(int minutes){return window_minutes==minutes && used_percent>=0 && used_percent<=100 && resets_at>0 && resets_at<253402200000L;}
}
public class Limits {
 public string limit_id {get;set;}
 public Cap primary {get;set;}
 public Cap secondary {get;set;}
}
public class Amount {
 public long total_tokens {get;set;}
 public long cached_input_tokens {get;set;}
 public long output_tokens {get;set;}
}
public class Info {public Amount total_token_usage {get;set;} public Amount last_token_usage {get;set;}}
public class Data {public string type {get;set;} public Info info {get;set;} public Limits rate_limits {get;set;}}
public class Entry {public string timestamp {get;set;} public string type {get;set;} public Data payload {get;set;}}
class Record {
 public DateTime time; public Cap shortCap,week; public long delta,cache,output,total;
}
class Tail {
 long offset; Amount prev;
 public List<Record> list=new List<Record>();
 static readonly JavaScriptSerializer js=new JavaScriptSerializer();
 void ReadEvent(string raw) {
  var e=js.Deserialize<Entry>(raw); DateTimeOffset t;
  if(e==null||e.type!="event_msg"||e.payload==null||e.payload.type!="token_count"||!DateTimeOffset.TryParse(e.timestamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out t))return;
  var r=new Record{time=t.LocalDateTime};
  var l=e.payload.rate_limits;
  if(l!=null&&(l.limit_id==null||l.limit_id=="codex")){
   foreach(var c in new[]{l.primary,l.secondary})if(c!=null){
    if(c.Valid(300))r.shortCap=c;
    if(c.Valid(10080))r.week=c;
   }
  }
  var info=e.payload.info;
  if(info!=null&&info.total_token_usage!=null) {
   Amount a=info.total_token_usage;
   r.total=a.total_tokens;
   if(prev!=null&&a.total_tokens>=prev.total_tokens) {
    r.delta=a.total_tokens-prev.total_tokens;
    r.cache=Math.Max(0,a.cached_input_tokens-prev.cached_input_tokens);
    r.output=Math.Max(0,a.output_tokens-prev.output_tokens);
   } else if(info.last_token_usage!=null) {
    r.delta=info.last_token_usage.total_tokens;
    r.cache=info.last_token_usage.cached_input_tokens;
    r.output=info.last_token_usage.output_tokens;
   }
   prev=a;
  }
  if(r.delta>0||r.shortCap!=null||r.week!=null)list.Add(r);
 }
 public void Update(string file,byte[] buf,byte[] line) {
  using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   if(s.Length<offset){offset=0;prev=null;list.Clear();}
   if(s.Length==offset)return;
   s.Position=offset; int n,k=0; bool skip=false; long pos=offset;
   while((n=s.Read(buf,0,buf.Length))>0){
    int i=0;
    while(i<n){
     int j=Array.IndexOf(buf,(byte)10,i,n-i);int end=j<0?n:j;
     int len=end-i;
     if(k+len>line.Length)skip=true;
     if(!skip){Buffer.BlockCopy(buf,i,line,k,len);k+=len;}
     if(j<0)break;
     if(!skip&&k>10&&Encoding.UTF8.GetString(line,0,Math.Min(k,220)).Contains("\"token_count\"")){
      try{ReadEvent(Encoding.UTF8.GetString(line,0,k));}catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
     }
     i=j+1;offset=pos+i;skip=false;k=0;
    }
    pos+=n;
   }
  }
 }
}
class Snapshot {
 public Record latest,token;
 public Record fiveHourRecord, weeklyRecord;
 public long[] days=new long[7]; public long cache,output; public bool partial;
 public DateTime today=DateTime.Today;
}
class Reader {
 public static readonly string Root=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
 Dictionary<string,Tail> tails=new Dictionary<string,Tail>();
 byte[] buf=new byte[65536],line=new byte[65536];
 public Snapshot Scan(string root){
  Snapshot snap=new Snapshot(); var current=new Dictionary<string,Tail>();
  if(!Directory.Exists(root))return snap;
  foreach(string path in Directory.EnumerateFiles(root,"rollout-*.jsonl",SearchOption.AllDirectories)){
   try{
    Tail a; if(!tails.TryGetValue(path,out a))a=new Tail();
    if(new FileInfo(path).LastWriteTime<snap.today.AddDays(-8)&&a.list.Count==0)continue;
    current[path]=a;a.Update(path,buf,line);
   }catch(IOException){snap.partial=true;}catch(UnauthorizedAccessException){snap.partial=true;}
  }
  tails=current;
  var cutoff=DateTime.Now.AddSeconds(30);
  foreach(var a in tails.Values)foreach(var r in a.list){
   if(r.time>cutoff){snap.partial=true;continue;}
   if(r.shortCap!=null&&(snap.fiveHourRecord==null||r.time>=snap.fiveHourRecord.time))snap.fiveHourRecord=r;
   if(r.week!=null&&(snap.weeklyRecord==null||r.time>=snap.weeklyRecord.time))snap.weeklyRecord=r;
   if((r.shortCap!=null||r.week!=null)&&(snap.latest==null||r.time>=snap.latest.time))snap.latest=r;
   if(r.delta<=0)continue;
   if(snap.token==null||r.time>=snap.token.time)snap.token=r;
   int age=(snap.today-r.time.Date).Days;
   if(age>=0&&age<7)snap.days[age]+=r.delta;
   if(age==0){snap.cache+=r.cache;snap.output+=r.output;}
  }
  return snap;
 }
}
class MonitorForm:Form {
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 const int Wake=0x8000+75;
 const string NameText="额度一览 · QuotaLens";
 static readonly Color bg=Color.FromArgb(21,29,41), fg=Color.FromArgb(242,246,251), muted=Color.FromArgb(167,185,205), teal=Color.FromArgb(95,228,193), blue=Color.FromArgb(138,184,255), dim=Color.FromArgb(44,57,75),amber=Color.FromArgb(255,198,97),red=Color.FromArgb(255,126,126);
 readonly Reader reader=new Reader();
 Snapshot snap=new Snapshot(); bool busy,loaded,failed,history,compact,alerts=true,drag; Point anchor; int hover=-1;
 float scale=1; int ww=328,hh=268;
 readonly NotifyIcon tray=new NotifyIcon();
 readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer();
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly ToolTip tip=new ToolTip();
 Icon currentIcon; string badge="";
 long[] warned=new long[2]; int[] level=new int[2];
 DateTime next=DateTime.MinValue;
 ToolStripMenuItem top,notice,small,hist;
 const int threshold=20;
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override void WndProc(ref Message m){if(m.Msg==Wake){Reveal();return;}base.WndProc(ref m);}
 public MonitorForm(bool test){
  Text=NameText;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;
  DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None; BackColor=bg; TopMost=true;
  using(var g=CreateGraphics())scale=Math.Max(1,g.DpiX/96f);
  var work=Screen.PrimaryScreen.WorkingArea;
  scale=Math.Min(scale,Math.Min(work.Width/340f,work.Height/500f));
  LayoutPanel();Location=new Point(work.Right-Width-16,work.Bottom-Height-18);Clamp();
  menu.Font=new Font("Microsoft YaHei UI",9);
  menu.Items.Add("显示 / 隐藏",null,(s,e)=>Toggle());
  menu.Items.Add("重新读取本机记录",null,(s,e)=>Scan());
  menu.Items.Add("打开官方用量页",null,(s,e)=>{
   try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://chatgpt.com/codex/settings/usage"){UseShellExecute=true});}
   catch(Exception){MessageBox.Show(this,"请在 ChatGPT 设置中打开「用量」。",NameText);}
  });
  hist=(ToolStripMenuItem)menu.Items.Add("近 7 天用量",null,(s,e)=>{Reveal();History();});
  small=(ToolStripMenuItem)menu.Items.Add("精简悬浮条",null,(s,e)=>Mini());
  top=(ToolStripMenuItem)menu.Items.Add("始终置顶",null,(s,e)=>{TopMost=!TopMost;top.Checked=TopMost;});top.Checked=true;
  notice=(ToolStripMenuItem)menu.Items.Add("剩余 20% 和 10% 时提醒",null,(s,e)=>{alerts=!alerts;notice.Checked=alerts;});notice.Checked=true;
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("数据说明",null,(s,e)=>MessageBox.Show(this,"每 15 秒检查本机 Codex 会话的 token_count 记录。额度取最近一条有效快照，倒计时按电脑本地时间计算。到期后等下一条记录，不推算余额。多个账号共用本机记录时可能混合。\n\nToken 按各会话累计量的增量汇总，包含缓存输入，仅覆盖本机可见记录。它不等于套餐扣费，其他设备或网页使用可能未计入。\n\n拖动标题栏移动，单击托盘图标显示或隐藏。",NameText));
  menu.Items.Add("退出",null,(s,e)=>Close());
  ContextMenuStrip=menu;tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Toggle();};
  if(!test){UpdateTray();tray.Visible=true;tick.Interval=1000;tick.Tick+=(s,e)=>{if(DateTime.UtcNow>=next)Scan();UpdateTray();if(Visible)Invalidate();};tick.Start();Shown+=(s,e)=>Scan();}
 }
 void Reveal(){Clamp();Show();BringToFront();Scan();}
 void Toggle(){if(Visible)Hide();else Reveal();}
 void Mini(){compact=!compact;history=false;LayoutPanel();}
 void History(){compact=false;history=!history;LayoutPanel();}
 void Clamp(){var w=Screen.FromControl(this).WorkingArea;Location=new Point(Math.Max(w.Left,Math.Min(w.Right-Width,Left)),Math.Max(w.Top,Math.Min(w.Bottom-Height,Top)));}
 void LayoutPanel(){
  ww=compact?250:328;hh=compact?46:history?470:268;
  Size=new Size((int)Math.Ceiling(ww*scale),(int)Math.Ceiling(hh*scale));
  using(var p=Round(0,0,Width,Height,15*scale)){var old=Region;Region=new Region(p);if(old!=null)old.Dispose();}
  if(small!=null){small.Checked=compact;hist.Checked=history;}
  Clamp();Invalidate();
 }
 void Scan(){
  if(busy)return;busy=true;next=DateTime.UtcNow.AddSeconds(15);
  ThreadPool.QueueUserWorkItem(_=>{
   Snapshot a=null;try{a=reader.Scan(Reader.Root);}catch(Exception){}
   try{BeginInvoke((Action)delegate{busy=false;loaded=true;failed=a==null;if(!failed)snap=a;UpdateTray();Invalidate();});}catch(InvalidOperationException){}
  });
 }
 static bool Active(Cap c){return c!=null&&c.until>DateTime.Now;}
 static string Percent(Cap c){return Active(c)?c.left+"%":"—";}
 static string Remaining(Cap c){
  if(c==null)return "暂无记录";
  TimeSpan t=c.until-DateTime.Now;
  if(t.TotalSeconds<=0)return "已到重置时间，待更新";
  if(t.TotalDays>=1)return t.Days+" 天 "+t.Hours+" 小时 "+t.Minutes+" 分后重置";
  return string.Format("{0:00}:{1:00}:{2:00} 后重置",(int)t.TotalHours,t.Minutes,t.Seconds);
 }
 static Color Accent(Cap c){return !Active(c)?muted:c.left<=10?red:c.left<=threshold?amber:teal;}
 Cap Short {get{return snap.latest==null?null:snap.latest.shortCap;}}
 Cap Week {get{return snap.latest==null?null:snap.latest.week;}}
 string Stamp(){
  if(!loaded)return "正在读取本机记录";
  if(failed)return "读取失败 · 保留上次数据";
  if(snap.latest==null)return "暂无额度记录 · 等待本机更新";
  return (snap.partial?"部分记录 · ":Old()?"旧快照  ":"本机快照  ")+snap.latest.time.ToString("MM/dd HH:mm:ss");
 }
 bool Old(){return snap.latest!=null&&DateTime.Now-snap.latest.time>TimeSpan.FromMinutes(10);}
 void UpdateTray(){
  var a=Short;var b=Week;
  var c=!Active(a)||(Active(b)&&b.left<a.left)?b:a;
  string key=Percent(c);
  if(key!=badge){
   badge=key;
   using(var bmp=new Bitmap(32,32))using(var g=Graphics.FromImage(bmp)){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    using(var p=Round(0,0,32,32,8))using(var br=new SolidBrush(Accent(c)))g.FillPath(br,p);
    Label(g,key.TrimEnd('%'),0,0,32,32,key=="100%"?17:22,bg,true,1,"Arial");
    IntPtr h=bmp.GetHicon();Icon ic=(Icon)Icon.FromHandle(h).Clone();DestroyIcon(h);tray.Icon=ic;if(currentIcon!=null)currentIcon.Dispose();currentIcon=ic;
   }
  }
  tray.Text="额度一览   5 小时 "+Percent(a)+"   每周 "+Percent(b)+"\n"+Stamp();
  var warnings=new List<string>();int i=-1;
  foreach(var x in new[]{a,b}){i++;if(!Active(x)||failed||!alerts||DateTime.Now-snap.latest.time>TimeSpan.FromMinutes(10))continue;
   int n=x.left<=10?2:x.left<=threshold?1:0;
   if(warned[i]!=x.resets_at){level[i]=0;warned[i]=x.resets_at;}
   if(n>level[i]){level[i]=n;warnings.Add((i==0?"5 小时":"本周")+"剩余 "+Percent(x)+"，"+Remaining(x));}
  }
  if(warnings.Count>0)tray.ShowBalloonTip(6000,"额度提醒",string.Join("\n",warnings),ToolTipIcon.Warning);
 }

 static GraphicsPath Round(float x,float y,float w,float h,float rad){
  float d=Math.Min(rad*2,Math.Min(w,h));var p=new GraphicsPath();p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
 }
 static void Box(Graphics g,float x,float y,float w,float h,float rad,Color c){
  if(w<=0)return;using(var p=Round(x,y,w,h,rad))using(var b=new SolidBrush(c))g.FillPath(b,p);
 }
 static void Label(Graphics g,string text,float x,float y,float w,float h,float size,Color color,bool bold=false,int align=0,string face="Microsoft YaHei UI"){
  using(var font=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var brush=new SolidBrush(color))
  using(var fmt=new StringFormat{Alignment=(StringAlignment)align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
   g.DrawString(text,font,brush,new RectangleF(x,y,w,h),fmt);
  }
 }
 void Bar(Graphics g,Cap cap,string name,int y){
  var ink=Accent(cap);
  Label(g,name,16,y,110,26,14,fg,true);
  Label(g,Remaining(cap),114,y,142,26,11.5f,muted,false,2);
  Label(g,Percent(cap),251,y-1,61,27,18,ink,true,2,"Segoe UI");
  Box(g,18,y+31,292,7,4,dim);
  if(Active(cap))Box(g,18,y+31,292*cap.left/100f,7,4,ink);
 }
 static string Num(long x){return x.ToString("N0",CultureInfo.InvariantCulture);}
 static string Tiny(long x){return x>=1000000?(x/1e6).ToString("0.##")+"M":x>=1000?(x/1e3).ToString("0.#")+"k":x.ToString();}
 void Render(Graphics g){
  g.Clear(bg);g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
  using(var pen=new Pen(Color.FromArgb(60,77,96),1))using(var p=Round(.5f,.5f,ww-1,hh-1,15))g.DrawPath(pen,p);
  if(compact){
   Label(g,"5 小时",10,0,46,46,12,muted);Label(g,Percent(Short),57,0,53,46,17,Accent(Short),true);
   Label(g,"每周",111,0,37,46,12,muted);Label(g,Percent(Week),147,0,52,46,17,Accent(Week),true);
   if(Old()||failed)Box(g,192,19,7,7,4,amber);
   Label(g,"展开",200,0,45,46,12,fg,false,1);return;
  }
  Box(g,18,18,5,13,2,teal); Box(g,26,13,5,18,2,teal);Box(g,34,20,5,11,2,teal);
  Label(g,"剩余额度",46,6,124,32,16,fg,true);
  Label(g,"精简",208,7,44,30,12,muted,false,1);
  Label(g,"···",252,4,32,32,18,fg,true,1);
  Box(g,294,22,14,2,1,muted);
  Bar(g,Short,"5 小时",49);Bar(g,Week,"每周",103);
  Box(g,14,157,300,64,10,Color.FromArgb(31,43,60));
  Label(g,"今日 Token",24,162,133,23,12,muted);
  Label(g,"最近一次调用",172,162,134,23,12,muted);
  Label(g,snap.token==null||snap.today!=DateTime.Today?"—":Num(snap.days[0]),23,181,140,32,19,fg,true,0,"Segoe UI");
  Label(g,snap.token==null?"—":Num(snap.token.delta),171,181,135,32,19,fg,true,0,"Segoe UI");
  if(history){
   Label(g,"本机近 7 天",16,231,123,26,13,fg,true);
   Label(g,"合计  "+Num(snap.days.Sum()),136,231,177,26,12,blue,false,2);
   long max=Math.Max(1,snap.days.Max());
   for(int i=0;i<7;i++){
    int x=16+i*42,age=6-i;long v=snap.days[age];float h=64f*v/max;
    Color cc=age==0?teal:(hover==i?fg:blue);
    Box(g,x+9,348-Math.Max(h,2),26,Math.Max(h,2),4,v==0?dim:cc);
    Label(g,v>0?Tiny(v):"—",x-2,327-h,48,20,10.5f,cc,true,1,"Segoe UI");
    Label(g,age==0?"今天":snap.today.AddDays(-age).ToString("MM/dd"),x,351,44,22,11,muted,false,1);
   }
   Label(g,hover>=0?snap.today.AddDays(hover-6).ToString("MM/dd")+"    "+Num(snap.days[6-hover])+" Token":"今日缓存输入  "+Num(snap.cache)+"    输出  "+Num(snap.output),16,379,296,22,12,fg);
   Label(g,"含缓存输入，仅统计本机记录",16,403,296,21,11.5f,muted);
  }
  Label(g,Stamp(),16,hh-42,216,36,11.5f,Old()||failed?amber:muted);
  Label(g,history?"收起  ↑":"近 7 天  ↗",225,hh-42,85,36,12,blue,true,2);
 }
 protected override void OnPaint(PaintEventArgs e){Render(e.Graphics);}
 protected override void OnMouseDown(MouseEventArgs e){
  if(e.Button!=MouseButtons.Left)return;
  int x=(int)(e.X/scale),y=(int)(e.Y/scale);
  if(compact&&x>=197){Mini();return;}
  if(!compact){
   if(y<42&&x>=205){if(x<252)Mini();else if(x<285)menu.Show(this,e.Location);else Hide();return;}
   if(y>hh-46){if(x>215)History();else Scan();return;}
   if(y>=42)return;
  }
  anchor=e.Location;drag=true;Capture=true;
 }
 protected override void OnMouseMove(MouseEventArgs e){
  if(drag&&e.Button==MouseButtons.Left){Left+=e.X-anchor.X;Top+=e.Y-anchor.Y;return;}
  int x=(int)(e.X/scale),y=(int)(e.Y/scale);
  int h=history&&y>=262&&y<=375&&x>=16&&x<310?(x-16)/42:-1;if(h!=hover){hover=h;Invalidate();}
  string s="";
  if(compact)s=Stamp();
  else if(y<42)s=x<205?"拖动窗口":x<252?"切换精简悬浮条":x<285?"选项":"隐藏到托盘";
  else if(y<155){var cap=y<97?Short:Week;if(cap!=null)s="本地重置时间  "+cap.until.ToString("yyyy/MM/dd HH:mm:ss");}
  else if(y<222)s="本机记录，含缓存输入。一次对话可能有多次调用。"+(snap.token==null?"":"\n最近调用  "+snap.token.time.ToString("MM/dd HH:mm:ss")+"\n最近会话累计  "+Num(snap.token.total));
  else if(y>hh-46)s=x>215?"切换历史统计":"单击重新读取本机记录";
  if(tip.GetToolTip(this)!=s)tip.SetToolTip(this,s);
  Cursor=(!compact&&(y<42&&x>=205||y>hh-46))||(compact&&x>=197)?Cursors.Hand:(compact||y<42)?Cursors.SizeAll:Cursors.Default;
 }
 protected override void OnMouseUp(MouseEventArgs e){if(drag){drag=false;Capture=false;Clamp();}}
 protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();}
 protected override void Dispose(bool disposing){
  if(disposing){tick.Dispose();tray.Visible=false;tray.Dispose();if(currentIcon!=null)currentIcon.Dispose();tip.Dispose();menu.Dispose();}
  base.Dispose(disposing);
 }
 static void Verify(bool condition){if(!condition)throw new Exception("Self test failed");}
 static void Test(){
  var r=new Reader();var s=r.Scan(Reader.Root);var t=r.Scan(Reader.Root);
  Console.WriteLine("Snapshot: "+(s.latest==null?"none":s.latest.time.ToString("s")+"  "+Percent(s.latest.shortCap)+"  "+Percent(s.latest.week))+" today "+s.days[0]+" week "+s.days.Sum()+" output "+s.output+" cache "+s.cache+" repeat "+t.days[0]);
  var cap=new Cap{used_percent=81,window_minutes=300,resets_at=10};
  Verify(!Active(cap)&&Percent(cap)=="—");cap.resets_at=2100000000;
  Verify(Percent(cap)=="19%"&&Accent(cap)==amber);cap.used_percent=95;Verify(Accent(cap)==red);
  using(var f=new MonitorForm(true)){
   f.scale=1;f.snap=s;f.loaded=true;
   for(int i=0;i<4;i++){
    f.history=i==0;f.compact=i==1;if(i==3)f.snap=new Snapshot();f.LayoutPanel();
    using(var b=new Bitmap(f.ww,f.hh))using(var g=Graphics.FromImage(b)){f.Render(g);b.Save("view"+i+".png");}
   }
  }
 }
 [STAThread] static void Main(string[] args){
  if(Lifetime.StopRequested(args))return;
  SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(args.Contains("--check")){Test();return;}
  bool owner;
  using(var mutex=new Mutex(true,@"Local\QuotaLensMonitor_cn_v1",out owner)){
   if(!owner){IntPtr h=FindWindow(null,NameText);if(h!=IntPtr.Zero)PostMessage(h,Wake,IntPtr.Zero,IntPtr.Zero);return;}
   using(var lifetime=new Lifetime())
   using(var form=new MonitorForm(false))Application.Run(form);
  }
 }
}
}
