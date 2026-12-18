using System;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading;

namespace TimelineExport
{
    // Stand-in compiled INSTEAD of Desktop.cs. No real windows, input, or video encoding.
    class Desktop
    {
        static readonly Rectangle settings=new Rectangle(0,0,640,720);
        static readonly Rectangle result=new Rectangle(0,0,640,570);
        Rectangle dialog;
        public Rectangle Area=new Rectangle(0,0,1280,900);
        public double Scale=1;
        public static string Root;
        public static bool Stuck, Revealed;
        public bool InFront{get{return true;}}
        public void FocusDialog(string draft){}
        public static string ExplorerMedia(string token,DateTime started){
            return Revealed?Path.Combine(Root,token+".mp4"):null;
        }
        public void Reveal(Rectangle r){
            if(!Success(r))throw new Exception("Invalid dialog");
            Revealed=true;
        }
        public static int Renders;
        public static List<string> RenderedIds=new List<string>();
        string title;
        public void Guard(){}
        public void Focus(){}
        public int Px(int value){return value;}
        public bool Ready(Rectangle r){return r==settings;}
        public bool Success(Rectangle r){return r==result;}
        public Rectangle Export(string draft){return dialog;}
        public Point[] Locate(Draft d){return d.Tracks.Select(t=>new Point(int.Parse(t.id),100)).ToArray();}
        public bool EmptyRow(Point p){return p.X==3;}
        public System.Threading.Tasks.Task<bool> SetTitle(Rectangle r,string name,Func<int,System.Threading.Tasks.Task> delay){
            title=name;return System.Threading.Tasks.Task.FromResult(true);
        }
        public static bool Pressed(Keys k){return false;}
        public static Bitmap Grab(Rectangle r){return new Bitmap(1,1);}
        public static bool Label(Bitmap b,int x,int y,double scale){return true;}
        public static void Select(int n){
            File.WriteAllText(Path.Combine(Root,"timeline_layout.json"),
              "{\"activeTimeline\":\""+n+"\",\"dockItems\":[{\"timelineIds\":[\"1\",\"2\",\"3\",\"4\"]}]}");
        }
        public void Key(string s){
            if(s=="^e") dialog=settings;
            else if(s=="{ESC}") dialog=Rectangle.Empty;
            else if(s=="^a")title=null;
            else title=s;
        }
        public void Click(Point p){
            if(dialog.IsEmpty){if(!Stuck)Select(p.X);return;}
            if(dialog!=settings)throw new Exception("Unexpected click in sharing dialog");
            if(p.Y==101)return;
            if(p.X!=505 || p.Y!=693)throw new Exception("Unexpected click");
            Renders++;
            RenderedIds.Add(Draft.Load(Root).Active);
            using(var w=new BinaryWriter(File.Create(Path.Combine(Root,title+".mp4")))){
                foreach(var box in new[]{"ftyp","mdat","moov"}){
                    w.Write(new byte[]{0,0,0,72});w.Write(Encoding.ASCII.GetBytes(box));w.Write(new byte[64]);
                }
            }
            dialog=result;
        }
    }
    class Simulation
    {
        static Batch Job(bool dry)
        {
            return new Batch{Draft=Draft.Load(Desktop.Root),Folder=Desktop.Root,Selected=new[]{0,1,2,3},
                Preview=dry,Prefix="",Progress=s=>{},Report=(i,s)=>{}};
        }
        static void Check(bool ok,string message){
            if(!ok)throw new Exception(message);
            Console.WriteLine("PASS  "+message);
        }
        public static void Main(){
            var root=Desktop.Root=Path.Combine(Path.GetTempPath(),"TimelineSim-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root,"Timelines"));
            try{
                File.WriteAllText(Path.Combine(root,"Timelines","project.json"),
                    "{\"timelines\":["+string.Join(",",Enumerable.Range(1,4).Select(i=>"{\"id\":\""+i+"\",\"name\":\"EP"+i+"\"}"))+"]}");
                File.WriteAllText(Path.Combine(root,".locked"),"");
                Desktop.Select(4);
                File.WriteAllText(Path.Combine(root,"EP2.mp4"),"original");
                var test=Job(true);test.Run().GetAwaiter().GetResult();
                Check(test.Done==3 && Desktop.Renders==0 && test.Skipped==1,"dry run and empty row");
                var batch=Job(false);batch.Run().GetAwaiter().GetResult();
                Check(batch.Done==2 && batch.Skipped==2 && String.Join(",",Desktop.RenderedIds)=="1,4","ordered batch, skip existing");
                Check(File.ReadAllText(Path.Combine(root,"EP2.mp4"))=="original" && File.Exists(Path.Combine(root,"EP1.mp4")) &&
                    File.Exists(Path.Combine(root,"EP4.mp4")),"rename without overwrite");
                var again=Job(false);again.Run().GetAwaiter().GetResult();
                Check(again.Skipped==4 && Desktop.Renders==2 && Draft.Load(root).Active=="4","resume and restore");
                var other=Job(false);
                other.Folder=Directory.CreateDirectory(Path.Combine(root,"chosen")).FullName;
                other.Selected=new[]{0,1};
                other.Prefix="Custom_";
                other.Run().GetAwaiter().GetResult();
                Check(Desktop.Revealed && other.Done==2 && other.Source==root &&
                    File.Exists(Path.Combine(other.Folder,"Custom_EP1.mp4")) &&
                    File.Exists(Path.Combine(other.Folder,"Custom_EP2.mp4")),"discover other folder and continue batch");
                Desktop.Stuck=true;
                bool refused=false;
                try{Job(true).Run().GetAwaiter().GetResult();}catch(Exception e){refused=e.Message.Contains("切换超时");}
                Check(refused && Desktop.Renders==4,"failed switch stopped");
                var cancel=Job(true);cancel.Stop=new CancellationToken(true);
                try{cancel.Run().GetAwaiter().GetResult();throw new Exception("not canceled");}
                catch(OperationCanceledException){Check(true,"cancel");}
            }finally{Directory.Delete(root,true);}
        }
    }
}
