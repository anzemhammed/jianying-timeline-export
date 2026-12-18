using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Text;
using TimelineExport;

class Checks
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS  "+name);
    }
    public static void Main(string[] args)
    {
        string root=Path.Combine(Path.GetTempPath(),"TimelineTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"Timelines"));
        try {
            File.WriteAllText(Path.Combine(root,"Timelines","project.json"),
                "{\"timelines\":[{\"id\":\"1\",\"name\":\"CON\"},{\"id\":\"2\",\"name\":\"a/b\"},{\"id\":\"3\",\"name\":\"a:b\"},{\"id\":\"4\",\"name\":\"x\",\"is_marked_delete\":true}]}");
            string layout=Path.Combine(root,"timeline_layout.json");
            File.WriteAllText(layout,"{\"activeTimeline\":\"1\",\"dockItems\":[{\"timelineIds\":[\"2\",\"3\",\"1\"]}]}");
            var d=Draft.Load(root);
            Check(d.Tracks.Length==3 && d.Tracks[0].id=="2","layout order and deleted tabs");
            Check(String.Join(",",d.Stems(""))=="a_b,a_b_2,_CON","collisions and reserved names");
            Check(d.Stems("短剧_")[2]=="短剧_CON","unicode prefix");
            File.WriteAllText(layout,"{\"activeTimeline\":\"1\",\"dockItems\":[{\"timelineIds\":[\"1\",\"3\"]}]}");
            bool refused=false;
            try{Draft.Load(root);}catch(InvalidDataException){refused=true;}
            Check(refused,"incomplete tab set refused");
            using(var b=new Bitmap(1250,850))
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.FromArgb(38,38,38));
                Check(Desktop.FindRow(b,Point.Empty,1,13,8)==null,"blank screen refused");
                g.FillRectangle(Brushes.DimGray,10,576,900,24);
                g.FillRectangle(new SolidBrush(Color.FromArgb(47,47,47)),10,576,900,24);
                g.DrawLine(Pens.Black,10,600,910,600);
                for(int i=0;i<13;i++)g.FillRectangle(Brushes.Gray,38+64*i,584,8,8);
                for(int j=0;j<3;j++)g.DrawLine(Pens.White,574,584+j*4,583,584+j*4);
                var row=Desktop.FindRow(b,new Point(30,5),1,13,8);
                Check(row!=null && row[7].X==520 && Math.Abs(row[7].Y-593)<5,"13-tab geometry with offset");
            }
            var media=Path.Combine(root,"test.mp4");
            File.WriteAllBytes(media,new byte[]{0,0,0,80,109,111,111,118,1,2});
            Check(Media.FinishedSize(media)==0,"truncated MP4 refused");
            if(args.Length>0){
                Check(Media.FinishedSize(args[0])==new FileInfo(args[0]).Length && Media.FinishedSize(args[0])>0,"real media");
            }
            if(args.Length>1){
                var live=Draft.Load(args[1]);
                Check(live.Tracks.Length>0 && live.Tracks.Any(t=>t.id==live.Active),"real draft");
                Check(Draft.Recent().Contains(args[1]),"draft discovery");
            }
        }finally{Directory.Delete(root,true);}
    }
}
