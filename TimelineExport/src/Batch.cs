using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TimelineExport
{
    public class Batch
    {
        public Draft Draft;
        public int[] Selected;
        public string Folder, Prefix;
        public bool Preview, Manual;
        public Action<int,string> Report;
        public Action<string> Progress;
        public Action<string> Trace=delegate{};
        public string Source;
        public Action<string> SaveSource=delegate{};
        Hint notice=null;
        
        void Status(string text)
        {
            
            if(notice!=null)notice.UpdateLabel(text);
            Trace(text);
        }
        async Task Foreground()
        {
            #if SIMULATION
            await Task.FromResult(0);
            #else
            if(desk.InFront)return;
            await Task.Delay(300,Stop);
            if(desk.InFront)return;
            Trace("等待剪映回到前台");
            using(var pause=new Hint("已暂停，请切回剪映以继续",desk.Area)){
                pause.Bounds=new Rectangle(desk.Area.Left+10,desk.Area.Top+8,380,40);
                pause.Show();
                for(int j=0;j<1500 && !desk.InFront;j++)await Task.Delay(200,Stop);
            }
            if(!desk.InFront)throw new Exception("等待剪映回到前台已超过 5 分钟，已停止。");
            await Task.Delay(400,Stop);
            Trace("剪映已回到前台");
            #endif
        }
        public CancellationToken Stop;
        Desktop desk;
        Point[] points;
        int current;
        public int Done, Skipped;
        public string Temporary;
        Rectangle Dialog { get {return desk.Export(Draft.Name);} }
        async Task Delay(int ms)
        {
            #if SIMULATION
            await Task.Delay(1,Stop);desk.Guard();
            #else
            while(ms>0) {
                await Task.Delay(Math.Min(ms,65),Stop);
                await Foreground();desk.Guard(); ms-=65;
            }
            #endif
        }
        void CheckId(int i)
        {
            var live=Draft.Load(Draft.Folder);
            if(!Draft.Same(live) || live.Active!=Draft.Tracks[i].id)
                throw new Exception("当前时间线与预期不同，已终止。请刷新草稿后重试。");
        }
        async Task Select(int i)
        {
            if(!Dialog.IsEmpty) throw new Exception("请先关闭导出弹窗。");
            CheckId(current);
            if(current==i) return;
            var p=points[i];
            using(var b=Desktop.Grab(desk.Area))
                if(!Desktop.Label(b,p.X-desk.Area.Left,p.Y-desk.Area.Top,desk.Scale))
                    throw new Exception("标签位置已变化，请使用手动定位。");
            desk.Click(p);
            await Delay(400);
            for(int j=0;j<60;j++){
                Draft live=null;
                try{live=Draft.Load(Draft.Folder);} catch(IOException){} catch(ArgumentException){}
                if(live!=null && Draft.Same(live) && live.Active==Draft.Tracks[i].id) {
                    current=i;
                    await Delay(1100);
                    CheckId(i);return;
                }
                await Delay(200);
            }
            throw new Exception("切换超时，请检查是否有遮挡，或改用手动定位。");
        }
        async Task<Rectangle> Open()
        {
            CheckId(current);
            desk.Key("^e");
            for(int j=0;j<55;j++){
                await Delay(200);
                Rectangle r=Dialog;
                if(!r.IsEmpty && desk.Ready(r)){
                    await Delay(450);CheckId(current);
                    if(Dialog==r && desk.Ready(r))return r;
                }
            }
            var last=Dialog;
            throw new Exception(last.IsEmpty ? "未检测到导出窗口。请检查时间线是否为空、Ctrl+E 是否可用，或取消勾选空白标签。" :
                "导出窗口未通过检查（"+last.Width+" × "+last.Height+"）。请确认勾选视频、关闭弹窗并使用标准布局。");
        }
        async Task CloseDialog()
        {
            desk.Key("{ESC}");
            for(int j=0;j<25;j++){
                await Delay(180);
                if(Dialog.IsEmpty){await Delay(450); return;}
            }
            throw new Exception("导出窗口未关闭，已停止。");
        }
        async Task Mark()
        {
            points=new Point[Draft.Tracks.Length];
            int n=0;
            foreach(int i in Selected){
                string msg="定位 "+(++n)+"/"+Selected.Length+"   将鼠标移到「"+Draft.Tracks[i].name+"」文字中间，按 F8";
                Progress(msg);
                using(var hint=new Hint(msg,desk.Area)){
                    hint.Show();
                    while(Desktop.Pressed(Keys.F8)) await Delay(45);
                    while(!Desktop.Pressed(Keys.F8)) await Delay(45);
                    var p=Cursor.Position;
                    if(!desk.Area.Contains(p))throw new Exception("标记点必须在剪映内。");
                    points[i]=p;
                    while(Desktop.Pressed(Keys.F8)) await Delay(45);
                }
            }
            await Delay(300);
        }
        static string[] Extensions={".mp4",".mov"};
        public static bool Exists(string stem) {return Extensions.Any(ext=>File.Exists(stem+ext));}
        async Task Render(int i,Rectangle r,string stem)
        {
            Status("正在核对导出标题");
            string token=Path.GetFileName(stem);
            if(Exists(stem))throw new IOException("此名称已经存在，已停止以避免覆盖。");
            if(Dialog!=r || !desk.Ready(r)) throw new Exception("导出窗口已变化。");
            if(!await desk.SetTitle(r,token,Delay))
                throw new Exception("未能核对标题，请检查剪映的标题输入框或剪贴板是否被占用。");
            CheckId(i);
            if(Dialog!=r || !desk.Ready(r))throw new Exception("导出设置已变化。");
            Temporary=token;
            Report(i,"正在渲染");
            Status("正在渲染，请等待剪映完成");
            DateTime started=DateTime.UtcNow.AddMilliseconds(-250);
            desk.Click(new Point(r.Left+desk.Px(505),r.Bottom-desk.Px(27)));
            long last=0;
            int successWait=0;
            for(int sec=0;sec<7200;sec++){
                await Delay(1000);
                Rectangle dialog=Dialog;
                string path=Extensions.Select(e=>stem+e).FirstOrDefault(f=>Media.IsNew(f,started));
                if(path==null && !String.IsNullOrEmpty(Source))
                    path=Extensions.Select(e=>Path.Combine(Source,token+e)).FirstOrDefault(f=>Media.IsNew(f,started));
                if(dialog.IsEmpty && path==null)throw new Exception("导出窗口提前关闭，请检查剪映。");
                if(dialog.IsEmpty || desk.Success(dialog)){
                    if(successWait==0)Status("正在核对成片");
                    if(path==null && successWait>=1){
                        path=Desktop.ExplorerMedia(token,started);
                        if(path==null && successWait==1 && !dialog.IsEmpty){
                            Status("正在打开剪映的实际导出目录");
                            desk.Reveal(dialog);
                            for(int k=0;k<32 && path==null;k++){
                                await Task.Delay(250,Stop);
                                path=Desktop.ExplorerMedia(token,started);
                            }
                            if(!desk.InFront)desk.FocusDialog(Draft.Name);
                            await Delay(600);
                        }
                        if(path!=null){
                            Source=Path.GetDirectoryName(path);
                            SaveSource(Source);
                            Status("已识别剪映目录，正在核对成片");
                        }
                    }
                    long size=path==null ? 0 : Media.FinishedSize(path);
                    if(size>0 && size==last){
                        CheckId(i);
                        string output=stem+Path.GetExtension(path);
                        bool inPlace=String.Equals(Path.GetFullPath(path),Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase);
                        if(!inPlace && Exists(stem)) throw new IOException("发现同名文件，新成片保留在剪映目录。");
                        if(!dialog.IsEmpty){
                            if(Dialog!=dialog || !desk.Success(dialog))throw new Exception("完成窗口已变更，请检查文件。");
                            await CloseDialog();
                        }
                        Status("正在保存到目标目录");
                        for(int retry=0;!inPlace;retry++){
                            try{File.Move(path,output);break;}
                            catch(IOException){if(retry>=8 || File.Exists(output))throw;}
                            await Delay(350);
                        }
                        Temporary=null;
                        Report(i,"已保存  "+Path.GetFileName(output));
                        Done++;
                        return;
                    }
                    last=size;
                    if(++successWait>12) throw new Exception(path==null?"剪映已完成，但未找到对应文件。请将助手的保存目录选为剪映的实际导出目录。":"成片仍被占用或结构不完整，请检查该视频。");
                } else if(sec>30 && dialog==r && desk.Ready(r)) {
                    throw new Exception("剪映仍在导出设置页，请检查提示。");
                } else if(sec>60 && path==null && (dialog==r || dialog.Width<desk.Px(500))){
                    throw new Exception("剪映有待处理的提示，请手动检查。");
                }
            }
            throw new TimeoutException("等待导出超时。");
        }
        public async Task Run()
        {
            desk=new Desktop();
            var live=Draft.Load(Draft.Folder);
            if(!Draft.Same(live))throw new Exception("标签已变化，请刷新。");
            current=Array.FindIndex(Draft.Tracks,t=>t.id==live.Active);
            int original=current;
            string[] stems=Draft.Stems(Prefix);
            if(!Preview) {
                Selected=Selected.Where(i=>{
                    string dest=Path.Combine(Folder,stems[i]);
                    if(dest.Length>245)throw new Exception("文件路径过长，请使用较短目录或前缀。");
                    if(!Exists(dest))return true;
                    Report(i,"跳过 · 已有同名文件");Skipped++;return false;
                }).ToArray();
            }
            if(Selected.Length==0)return;
            if(!File.Exists(Path.Combine(Draft.Folder,".locked")))throw new Exception("请先在剪映中打开所选草稿，再刷新。");
            desk.Focus();
            await Delay(900);
            Trace("编辑器 "+desk.Area.Width+" × "+desk.Area.Height+"  缩放 "+desk.Scale);
            if(!Dialog.IsEmpty) throw new Exception("请先关闭剪映的导出窗口。");
            if(Selected.Any(i=>i!=current)){
                if(Manual)await Mark();
                else {
                    points=desk.Locate(live);
                    if(points==null)throw new Exception("未能自动定位标签。请确保全部标签可见，勾选「手动定位」重试。");
                }
            }
            int n=0;
            foreach(int i in Selected){
                Progress((Preview?"试运行":"导出")+"  "+(++n)+" / "+Selected.Length+"    "+Draft.Tracks[i].name+"    ·    F9 停止");
                Report(i,"核对时间线");
                await Select(i);
                if(points!=null && desk.EmptyRow(points[i])){
                    await Delay(1200);
                    CheckId(i);
                    if(desk.EmptyRow(points[i])){
                        Report(i,"跳过 · 疑似空白");Skipped++;continue;
                    }
                }
                Report(i,"检查导出设置");
                var r=await Open();
                if(Preview){
                    await CloseDialog();
                    Report(i,"检查通过");Done++;
                } else {
                    #if SIMULATION
                    await Render(i,r,Path.Combine(Folder,stems[i]));
                    #else
                    using(notice=new Hint(n+" / "+Selected.Length+"   "+Draft.Tracks[i].name,desk.Area)){
                        notice.Bounds=new Rectangle(desk.Area.Left+10,desk.Area.Top+8,Math.Min(390,desk.Area.Width/2-12),38);
                        notice.Show();
                        await Render(i,r,Path.Combine(Folder,stems[i]));
                    }
                    notice=null;
                    #endif
                }
            }
            if(current!=original && points!=null && !points[original].IsEmpty)await Select(original);
        }
    }
    class Hint : Form
    {
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x08000000;return cp;}}
        readonly string title;
        public void UpdateLabel(string text){Controls[0].Text=title+"  ·  "+text+"  ·  F9 停止";}
        public Hint(string text,Rectangle area)
        {
            title=text;
            StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
            BackColor=Color.FromArgb(15,55,60);ForeColor=Color.White;ShowInTaskbar=false;TopMost=true;
            Bounds=new Rectangle(area.Left+area.Width/2-320,area.Top+56,640,52);
            Controls.Add(new Label{Text=text+"    ·    F9 退出",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Microsoft YaHei UI",11)});
        }
    }
}
