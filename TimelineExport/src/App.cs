using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace TimelineExport
{
    class App : Form
    {
        static readonly Color Ink=Color.FromArgb(23,42,53), Accent=Color.FromArgb(0,116,109), Muted=Color.FromArgb(78,99,110);
        ComboBox folders=new ComboBox();
        TextBox output=new TextBox(), prefix=new TextBox();
        CheckBox manual=new CheckBox();
        ListView list=new ListView();
        Label status,count;
        Draft draft;
        Button start,test;
        CancellationTokenSource cancel;
        readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TimelineExport","folder.txt");
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x312 && m.WParam.ToInt32()==41 && cancel!=null)cancel.Cancel();
            base.WndProc(ref m);
        }
        T Place<T>(T c,int x,int y,int w,int h) where T:Control
        {
            c.SetBounds(x,y,w,h);Controls.Add(c);return c;
        }
        Label Caption(string s,int x,int y,int w,int h=28)
        {
            return Place(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Muted},x,y,w,h);
        }
        Button Btn(string s,int x,int y,int w,Action fn,bool primary=false,int h=32)
        {
            var b=Place(new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=primary?Accent:Color.White,
                ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand},x,y,w,h);
            b.FlatAppearance.BorderColor=primary?Accent:Color.FromArgb(205,215,220);
            b.Click+=(a,e)=>fn();
            return b;
        }
        readonly string sourceFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TimelineExport","source.txt");
        string LastSource(){
            try {return File.Exists(sourceFile)?File.ReadAllText(sourceFile):null;}
            catch(Exception){return null;}
        }
        readonly string trace=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TimelineExport","last-run.log");
        void Log(string line,bool reset=false)
        {
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(trace));
                using(var stream=new StreamWriter(trace,!reset,System.Text.Encoding.UTF8))
                    stream.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+"  "+line);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Pick(bool project)
        {
            using(var f=new FolderBrowserDialog {Description=project?"选择包含 Timelines 的草稿文件夹":"选择最终保存视频的目录", SelectedPath=project?folders.Text:output.Text}){
                if(f.ShowDialog()!=DialogResult.OK)return;
                if(project){folders.Text=f.SelectedPath;LoadDraft();}else output.Text=f.SelectedPath;
            }
        }
        void Recent()
        {
            folders.Items.Clear();
            try{folders.Items.AddRange(Draft.Recent().Take(100).Cast<object>().ToArray());}catch(Exception ex){status.Text=ex.Message;}
            if(folders.Items.Count>0){folders.SelectedIndex=0;LoadDraft();}
            else {folders.Text="";LoadDraft();}
        }
        void LoadDraft()
        {
            list.Items.Clear(); draft=null;
            try {
                if(String.IsNullOrWhiteSpace(folders.Text))throw new Exception("请打开草稿，再选择包含 Timelines 的文件夹。");
                draft=Draft.Load(folders.Text);
                foreach(var t in draft.Tracks){
                    var row=new ListViewItem(new[]{t.name,t.id==draft.Active?"当前":"", "","等待"}){Checked=true};
                    if(list.Items.Count%2==1)row.BackColor=Color.FromArgb(245,249,250);
                    list.Items.Add(row);
                }
                Names();
                list.Items[Array.FindIndex(draft.Tracks,t=>t.id==draft.Active)].EnsureVisible();
                status.Text="已读取 "+draft.Tracks.Length+" 条时间线。请取消勾选空白时间线，首次建议先试运行。";
            } catch(Exception ex){status.Text=ex.Message;}
            Count();
        }
        void Count(){ count.Text="时间线    "+list.CheckedItems.Count+" / "+list.Items.Count; }
        void Names()
        {
            if(draft==null)return;
            var names=draft.Stems(prefix.Text.Trim());
            for(int i=0;i<list.Items.Count;i++){
                list.Items[i].SubItems[2].Text=names[i];
                list.Items[i].SubItems[3].Text=Batch.Exists(Path.Combine(output.Text,names[i]))?"已有同名文件":"等待";
            }
        }
        void Choose(int mode)
        {
            if(draft!=null)foreach(ListViewItem row in list.Items)
                row.Checked=mode==1 || (mode==2 && draft.Tracks[row.Index].id==draft.Active);
        }
        async void Begin(bool preview,int adjacent=-1)
        {
            if(cancel!=null)return;
            if(draft==null || folders.Text!=draft.Folder){LoadDraft();return;}
            if(adjacent<0 && list.CheckedIndices.Count==0){status.Text="请至少勾选一条时间线。";return;}
            if(!preview && (!Path.IsPathRooted(output.Text) || !Directory.Exists(output.Text))){
                status.Text="请选择一个已有的保存目录。";return;
            }
            Log("Timeline Export 0.3   "+(preview?"试运行":"正式导出")+"   标签总数 "+draft.Tracks.Length,true);
            var job=new Batch{Trace=s=>Log(s),Source=LastSource(),SaveSource=s=>{try{File.WriteAllText(sourceFile,s);}catch(Exception){Log("未能记住源目录");}},Draft=draft,Folder=output.Text,Prefix=prefix.Text.Trim(),Preview=preview,Manual=manual.Checked,
                Selected=adjacent>=0?new[]{adjacent}:list.CheckedIndices.Cast<int>().ToArray(),Progress=s=>status.Text=s,
                Report=(i,s)=>{Log("第 "+(i+1)+" 个标签   "+(s.StartsWith("已保存")?"已保存":s));list.Items[i].SubItems[3].Text=s;list.Items[i].EnsureVisible();}};
            cancel=new CancellationTokenSource();job.Stop=cancel.Token;
            bool hot=RegisterHotKey(Handle,41,0x4000,(uint)Keys.F9);
            try {
                if(!hot)throw new Exception("F9 正由其他应用占用，无法注册停止键。");
                if(!preview){Directory.CreateDirectory(Path.GetDirectoryName(settings));File.WriteAllText(settings,output.Text);}
                foreach(Control c in Controls)c.Enabled=false;
                Hide();
                await job.Run();
                status.Text=(preview?"试运行通过 ":"已保存 ")+job.Done+" 条，跳过 "+job.Skipped+" 条。";
            }catch(Exception ex){
                Log(ex.GetType().Name+"   "+(ex is IOException || ex is UnauthorizedAccessException ? "文件操作失败":ex.Message));
                string msg=ex is OperationCanceledException?"已停止自动操作。正在渲染的视频可能仍会完成。":ex.Message;
                if(job.Temporary!=null)msg+="\r\n请在剪映导出目录检查文件 "+job.Temporary+"，工具没有删除文件。";
                status.Text="已停止。已完成 "+job.Done+" 条，跳过 "+job.Skipped+" 条。";
                Show();Activate();MessageBox.Show(this,msg,"时间线导出助手",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }finally{
                Log("结束   完成 "+job.Done+"   跳过 "+job.Skipped);
                if(hot)UnregisterHotKey(Handle,41);
                cancel.Dispose();cancel=null;
                foreach(Control c in Controls)c.Enabled=true;
                try{
                    var now=Draft.Load(draft.Folder);
                    if(draft.Same(now)){
                        draft=now;
                        foreach(ListViewItem row in list.Items)
                            row.SubItems[1].Text=draft.Tracks[row.Index].id==draft.Active?"当前":"";
                    }
                } catch(Exception){status.Text+="  请刷新草稿。";}
                Show();Activate();
            }
        }
        public App()
        {
            AutoScaleMode=AutoScaleMode.None;
            Text="时间线导出助手  ·  Timeline Export 0.3";StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Microsoft YaHei UI",10);ForeColor=Ink;BackColor=Color.FromArgb(246,249,250);
            ClientSize=new Size(812,626);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            var title=Caption("批量导出时间线",24,15,350,40);
            title.Font=new Font(Font.FontFamily,17,FontStyle.Bold);title.ForeColor=Ink;
            Caption("剪映专业版  /  Windows     ·     F9 停止",476,22,312).TextAlign=ContentAlignment.MiddleRight;
            Caption("当前草稿",24,70,84);
            Place(folders,110,71,514,30);folders.DropDownWidth=660;
            folders.SelectionChangeCommitted+=(s,e)=>BeginInvoke(new Action(LoadDraft));
            folders.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter)LoadDraft();};
            Btn("选择",634,68,72,()=>Pick(true));Btn("刷新",714,68,74,Recent);
            Caption("保存目录",24,111,84); Place(output,110,113,514,30);
            Btn("选择目录",634,109,154,()=>Pick(false));
            Caption("成片将保存到这里。首次可能自动打开剪映的导出文件夹，请勿关闭或切换窗口。",110,143,678);
            Caption("文件前缀",24,181,84);Place(prefix,110,182,215,30);prefix.MaxLength=70;
            Caption("原名导出，已有同名视频会跳过。核对标题时会使用剪贴板。",338,180,450);
            count=Caption("时间线",24,229,212);count.Font=new Font(Font,FontStyle.Bold);count.ForeColor=Accent;
            Btn("试跑相邻一条",406,227,138,()=>{
                if(draft==null)return;
                int index=Array.FindIndex(draft.Tracks,t=>t.id==draft.Active);
                var next=index>0?index-1:Math.Min(1,draft.Tracks.Length-1);
                Begin(true,next);
            });
            Btn("全选",552,227,66,()=>Choose(1));Btn("清空",626,227,66,()=>Choose(0));Btn("仅当前",700,227,88,()=>Choose(2));
            Place(list,24,269,764,225);list.View=View.Details;list.CheckBoxes=true;list.FullRowSelect=true;
            list.BorderStyle=BorderStyle.FixedSingle;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
            list.Columns.Add("  时间线",170);list.Columns.Add("位置",70);list.Columns.Add("保存名称",266);list.Columns.Add("状态",225);
            list.SmallImageList=new ImageList{ImageSize=new Size(1,26)};
            list.ItemChecked+=(s,e)=>Count();
            status=Caption("",24,501,764,40);status.ForeColor=Accent;
            Place(manual,24,559,125,37);manual.Text="手动定位";
            Btn("上次记录",144,560,99,()=>{
                if(!File.Exists(trace)){status.Text="尚无运行记录。";return;}
                using(var f=new Form{Text="上次记录 · 仅保存在本机",Size=new Size(610,430),StartPosition=FormStartPosition.CenterParent}){
                    f.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Text=File.ReadAllText(trace),Font=Font});
                    f.ShowDialog(this);
                }
            });
            Caption("运行中请勿操作键鼠",254,562,170);
            test=Btn("试运行",424,554,140,()=>Begin(true),false,45);
            start=Btn("一键批量导出",576,554,212,()=>Begin(false),true,45);
            start.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
            output.Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
            try{if(File.Exists(settings))output.Text=File.ReadAllText(settings);}catch(IOException){}
            prefix.TextChanged+=(s,e)=>Names();output.TextChanged+=(s,e)=>Names();
            Shown+=(s,e)=>Recent();
            FormClosing+=(s,e)=>{if(cancel!=null){cancel.Cancel();e.Cancel=true;}};
        }
        [STAThread] public static void Main()
        {
            bool first;
            using(var mutex=new Mutex(true,@"Local\TimelineExport.Win",out first)){
                if(!first){MessageBox.Show("助手已经在运行。若处于导出状态，请先按 F9 停止。","时间线导出助手");return;}
                Desktop.SetProcessDPIAware();
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new App());
            }
        }
    }
}
