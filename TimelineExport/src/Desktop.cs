using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TimelineExport
{
    public class Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect { public int L,T,R,B;
            public Rectangle Bounds { get { return Rectangle.FromLTRB(L,T,R,B); } }
        }
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point p);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int mode);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int len);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
        delegate bool Visitor(IntPtr h,IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor fn,IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,Visitor fn,IntPtr param);
        static int Owner(IntPtr h) { int pid;GetWindowThreadProcessId(h,out pid);return pid; }
        static string Caption(IntPtr h) { var s=new StringBuilder(1024); GetWindowText(h,s,s.Capacity);return s.ToString(); }
        public static bool Pressed(Keys key) { return GetAsyncKeyState((int)key)<0; }
        public static Rectangle Bounds(IntPtr h) { Rect r; GetWindowRect(h,out r);return r.Bounds; }
        public readonly IntPtr Main;
        public readonly int Pid;
        public readonly Rectangle Area;
        public readonly double Scale;
        public int Px(double value) {return (int)Math.Round(value*Scale);}
        public Desktop()
        {
            var windows=new System.Collections.Generic.List<IntPtr>();
            var ids=Process.GetProcessesByName("JianyingPro").Select(p=>p.Id).ToArray();
            EnumWindows((h,l)=>{
                if(ids.Contains(Owner(h)) && IsWindowVisible(h) && Caption(h).Trim()=="剪映专业版" && (IsIconic(h) || Bounds(h).Width>850))windows.Add(h);
                return true;
            },IntPtr.Zero);
            if(windows.Count!=1) throw new Exception("请打开一个剪映专业版草稿，最大化编辑器并关闭弹窗。检测到 "+ids.Length+" 个进程，"+windows.Count+" 个编辑窗口。");
            Main=windows[0];Pid=Owner(Main);
            if(IsIconic(Main))ShowWindow(Main,9);
            Scale=GetDpiForWindow(Main)/96.0;
            Rect r; GetClientRect(Main,out r); var origin=new Point(); ClientToScreen(Main,ref origin);
            Area=new Rectangle(origin,r.Bounds.Size);
            if(Scale<0.9 || Area.Width<Px(900) || Area.Height<Px(700) ||
                !Screen.FromHandle(Main).Bounds.Contains(Area))
                throw new Exception("请把剪映最大化并完整放在一个屏幕内，建议使用主屏幕和 100% 缩放。");
        }
        public bool InFront {get {return !IsIconic(Main) && Owner(GetForegroundWindow())==Pid;}}
        public void Focus() { SetForegroundWindow(Main); }
        public void FocusDialog(string name)
        {
            EnumWindows((h,l)=>{
                if(Owner(h)==Pid && IsWindowVisible(h) && Caption(h)=="导出-"+name){
                    SetForegroundWindow(h);return false;
                }
                return true;
            },IntPtr.Zero);
            if(!InFront) Focus();
        }

        // Only consider new files in open local Explorer folders.
        public static string ExplorerMedia(string token,DateTime started)
        {
            object shell=null, windows=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                windows=((dynamic)shell).Windows();
                int count=((dynamic)windows).Count;
                for(int i=count-1;i>=0;i--){
                    object window=null;
                    try {
                        window=((dynamic)windows).Item(i);
                        if(window==null)continue;
                        string url=((dynamic)window).LocationURL;
                        Uri uri;
                        if(!Uri.TryCreate(url,UriKind.Absolute,out uri) || !uri.IsFile || uri.IsUnc)continue;
                        string folder=uri.LocalPath;
                        if(new DriveInfo(Path.GetPathRoot(folder)).DriveType!=DriveType.Fixed)continue;
                        foreach(string ext in new[]{".mp4",".mov"}){
                            var path=Path.Combine(folder,token+ext);
                            if(Media.IsNew(path,started))return path;
                        }
                    }catch(Exception){}finally{Release(window);}
                }
            }catch(Exception){}finally{Release(windows);Release(shell);}
            return null;
        }
        static void Release(object obj)
        {
            if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
        }
        public void Reveal(Rectangle dialog)
        {
            if(!Success(dialog))throw new Exception("导出完成页已变化，请检查文件。");
            // Left side, well above the sharing controls. Only use Jianying 12's known layout.
            if(Math.Abs(dialog.Height-Px(569))>Px(6))return;
            Click(new Point(dialog.Left+Px(42),dialog.Bottom-Px(79)));
        }
        public void Guard()
        {
            if(Pressed(Keys.F9)) throw new OperationCanceledException();
            if(Owner(GetForegroundWindow())!=Pid || IsIconic(Main))
                throw new Exception("剪映已失去焦点，已停止发送操作。");
            var p=new Point(); ClientToScreen(Main,ref p); Rect r;GetClientRect(Main,out r);
            if(p!=Area.Location || r.Bounds.Size!=Area.Size) throw new Exception("剪映位置或大小已改变。");
        }
        public Rectangle Export(string draft)
        {
            Rectangle result=Rectangle.Empty;
            string found=null;
            Visitor check=(h,l)=>{
                if(Owner(h)==Pid && IsWindowVisible(h)){
                    string title=Caption(h);
                    if(title.StartsWith("导出-")){
                        found=title;result=Bounds(h);return false;
                    }
                }
                return true;
            };
            EnumWindows(check,IntPtr.Zero);
            if(found==null) EnumChildWindows(Main,check,IntPtr.Zero);
            if(found!=null && found!="导出-"+draft) throw new Exception("剪映中打开的草稿与队列不同，请刷新。");
            return result;
        }
        public void Click(Point p)
        {
            Guard();
            if(!Area.Contains(p) || Owner(WindowFromPoint(p))!=Pid) throw new Exception("目标位置被遮挡。");
            Cursor.Position=p;
            if(Cursor.Position!=p || Owner(WindowFromPoint(p))!=Pid) throw new Exception("无法定位控件。");
            mouse_event(2|4,0,0,0,UIntPtr.Zero);
        }
        public void Key(string key)
        {
            Guard();
            if(Pressed(Keys.ControlKey) || Pressed(Keys.Menu) || Pressed(Keys.ShiftKey))
                throw new Exception("请松开键盘上的辅助键。");
            SendKeys.SendWait(key);
        }
        public static Bitmap Grab(Rectangle rect)
        {
            var b=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
            return b;
        }
        static bool Aqua(Color c) {return c.R<80 && c.G>140 && c.B>140 && Math.Abs(c.G-c.B)<65;}
        static bool Gray(Color c,int min,int max) {return c.R>=min && c.R<=max && Math.Abs(c.R-c.G)<12 && Math.Abs(c.G-c.B)<12;}
        public bool Ready(Rectangle r)
        {
            if(Math.Abs(r.Width-Px(640))>Px(3) || Math.Abs(r.Height-Px(720))>Px(4) || !Area.Contains(r))return false;
            using(var b=Grab(r)){
                // Confirm Export + Cancel + checked video + title field, and refuse cloud backup.
                bool video=false;
                for(int x=362;x<370;x++)for(int y=190;y<=196;y++)
                    if(Aqua(b.GetPixel(Px(x),Px(y))))video=true;
                for(int x=362;x<370;x++)for(int y=505;y<=511;y++)
                    if(Aqua(b.GetPixel(Px(x),Px(y))))throw new Exception("请在剪映导出设置中关闭成片自动备份至云空间。");
                return video && Aqua(b.GetPixel(Px(482),r.Height-Px(27))) &&
                    Aqua(b.GetPixel(Px(534),r.Height-Px(27))) &&
                    Gray(b.GetPixel(Px(560),r.Height-Px(27)),55,110) &&
                    Gray(b.GetPixel(Px(452),Px(101)),12,68);
            }
        }
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        public async System.Threading.Tasks.Task<bool> SetTitle(Rectangle r,string expected,Func<int,System.Threading.Tasks.Task> delay)
        {
            // Qt's title box has no accessible value. Read the selection back and retry if needed.
            IDataObject before=Clipboard.GetDataObject();
            uint ours=0;
            try{
                for(int attempt=0;attempt<3;attempt++){
                    if(!Ready(r))return false;
                    Click(new Point(r.Left+Px(516),r.Top+Px(101)));
                    await delay(200);
                    Key("^a");
                    await delay(120);
                    if(attempt!=0){
                        Clipboard.SetText(expected,TextDataFormat.UnicodeText);
                        ours=GetClipboardSequenceNumber();
                        Key("^v");
                        await delay(260);
                        Key("^a");
                        await delay(120);
                    }
                    uint prev=GetClipboardSequenceNumber();
                    Key("^c");
                    for(int t=0;t<10 && GetClipboardSequenceNumber()==prev;t++)await delay(50);
                    if(GetClipboardSequenceNumber()!=prev){
                        ours=GetClipboardSequenceNumber();
                        if(Clipboard.GetText(TextDataFormat.UnicodeText)==expected){
                            Key("{END}");
                            await delay(180);
                            return true;
                        }
                    }
                }
                return false;
            }finally{
                if(ours!=0 && GetClipboardSequenceNumber()==ours){
                    try{
                        if(before==null)Clipboard.Clear();
                        else Clipboard.SetDataObject(before,true,5,60);
                    }catch(Exception){}
                }
            }
        }
        public bool EmptyRow(Point tab)
        {
            // Empty projects show a film-frame placeholder, disabled split tool and no ruler ticks.
            using(var b=Grab(Area)){
                int cy=tab.Y-Area.Top;
                if(cy<Px(100) || cy+Px(160)>=b.Height)return false;
                for(int x=200;x<214;x++)for(int y=23;y<36;y++)
                    if(b.GetPixel(Px(x),cy+Px(y)).G>145)return false;
                for(int x=145;x<620;x+=2)for(int y=49;y<62;y++)
                    if(b.GetPixel(Px(x),cy+Px(y)).G>70)return false;
                for(int row=cy+Px(100);row<b.Height-Px(50);row++){
                    int edge=0;
                    for(int x=113;x<=124;x++)if(b.GetPixel(Px(x),row).G>105)edge++;
                    if(edge<9)continue;
                    int letters=0;
                    for(int x=143;x<310;x++)for(int y=-1;y<=12;y++)
                        if(b.GetPixel(Px(x),row+Px(y)).G>132)letters++;
                    if(letters>145)return true;
                }
                return false;
            }
        }
        public bool Success(Rectangle r)
        {
            if(Math.Abs(r.Width-Px(640))>Px(3) || r.Height<Px(450) || r.Height>Px(665) || !Area.Contains(r))return false;
            using(var b=Grab(r)){
                int ok=0,close=0;
                for(int i=0;i<10;i++){
                    if(Aqua(b.GetPixel(Px(480+i),r.Height-Px(27))))ok++;
                    if(Gray(b.GetPixel(Px(556+i),r.Height-Px(27)),48,135))close++;
                }
                return ok>=6 && close>=6;
            }
        }
        public static bool Label(Bitmap b,int x,int y,double scale)
        {
            int count=0;
            for(int i=-8;i<=8;i++)for(int j=-6;j<=6;j++){
                int a=x+(int)Math.Round(i*scale), v=y+(int)Math.Round(j*scale);
                if(a>=0 && a<b.Width && v>=0 && v<b.Height && b.GetPixel(a,v).G>=82)count++;
            }
            return count>=4;
        }

        // Find the separator just below the tab group, then verify text and the active menu.
        public Point[] Locate(Draft d)
        {
            Guard();
            using(var b=Grab(Area))
                return FindRow(b,Area.Location,Scale,d.Tracks.Length,Array.FindIndex(d.Tracks,t=>t.id==d.Active));
        }
        public static Point[] FindRow(Bitmap b,Point origin,double scale,int count,int active)
        {
            Func<double,int> px=n=>(int)Math.Round(n*scale);
            int x=px(67+64*active);
            if(x<px(20) || px(67+64*(count-1))>=b.Width-px(10))return null;
            for(int y=px(135);y<b.Height-px(85);y++){
                if(b.GetPixel(x,y+px(12)).G>45 || b.GetPixel(x,y-px(9)).G>64)continue;
                int lines=0;
                for(int j=-6;j<=6;j++){
                    int sum=0;
                    for(int i=-6;i<=6;i++)
                        if(b.GetPixel(x+px(i),y+px(j)).G>92)sum++;
                    if(sum>=5)lines++;
                }
                if(lines<2) continue;
                var pts=Enumerable.Range(0,count).Select(i=>new Point(px(42+64*i),y)).ToArray();
                if(pts.Any(p=> !Label(b,p.X,p.Y,scale) ||
                    b.GetPixel(p.X,p.Y+px(12)).G>60 ||
                    b.GetPixel(p.X,p.Y-px(9)).G>72))continue;
                if(pts.Length>1 && pts.Count(p=>b.GetPixel(p.X,p.Y-px(9)).G>=38)<pts.Length/2) continue;
                return pts.Select(p=>new Point(p.X+origin.X,p.Y+origin.Y)).ToArray();
            }
            return null;
        }
    }
}
