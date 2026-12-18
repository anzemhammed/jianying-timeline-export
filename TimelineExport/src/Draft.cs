using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TimelineExport
{
    public class Track
    {
        public string id, name;
        public bool is_marked_delete;
        public override string ToString() { return name; }
    }
    public class Project { public Track[] timelines; }
    public class Dock { public string[] timelineIds; }
    public class Layout { public string activeTimeline; public Dock[] dockItems; }
    public class Store { public Entry[] all_draft_store; }
    public class Entry { public string draft_fold_path; }

    public class Draft
    {
        public string Folder, Active;
        public Track[] Tracks;
        public string Name { get { return new DirectoryInfo(Folder).Name; } }
        public static T Read<T>(string file)
        {
            using(var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using(var reader = new StreamReader(stream, Encoding.UTF8))
                return new JavaScriptSerializer { MaxJsonLength = 67108864 }.Deserialize<T>(reader.ReadToEnd());
        }
        public static IEnumerable<string> Recent()
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"JianyingPro\User Data\Projects\com.lveditor.draft\root_meta_info.json");
            return Read<Store>(root).all_draft_store.Select(x => x.draft_fold_path)
                .Where(x => !String.IsNullOrEmpty(x) && Regex.IsMatch(x, @"^[a-zA-Z]:[\\/]"))
                .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(x => File.Exists(Path.Combine(x, "timeline_layout.json")))
                .OrderByDescending(x => File.Exists(Path.Combine(x,".locked")))
                .ThenByDescending(x => File.GetLastWriteTimeUtc(Path.Combine(x,"timeline_layout.json")));
        }
        public static Draft Load(string folder)
        {
            var data = Read<Project>(Path.Combine(folder, "Timelines", "project.json"));
            var layout = Read<Layout>(Path.Combine(folder, "timeline_layout.json"));
            if(layout.dockItems == null || layout.dockItems.Length != 1)
                throw new InvalidDataException("请在剪映中将时间线合并为一排标签。");
            var map = data.timelines.Where(t => !t.is_marked_delete).ToDictionary(t => t.id);
            var ids = layout.dockItems[0].timelineIds;
            if(ids == null || ids.Length == 0 || ids.Distinct().Count() != ids.Length ||
               ids.Length != map.Count || !ids.All(map.ContainsKey) || !map.ContainsKey(layout.activeTimeline))
                throw new InvalidDataException("标签与草稿索引不一致。请在剪映里打开所有时间线标签，等保存后刷新。");
            if(map.Values.Any(t => String.IsNullOrWhiteSpace(t.name)))
                throw new InvalidDataException("请在剪映里为每条时间线命名。");
            return new Draft {Folder=folder, Active=layout.activeTimeline, Tracks=ids.Select(i => map[i]).ToArray()};
        }
        public bool Same(Draft d)
        {
            return Tracks.Length == d.Tracks.Length &&
                Tracks.Zip(d.Tracks,(a,b) => a.id==b.id && a.name==b.name).All(x => x);
        }

        public string[] Stems(string prefix)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return Tracks.Select(t => {
                string n = Regex.Replace(prefix + t.name, @"[\x00-\x1f<>:""/\\|?*]", "_").Trim().TrimEnd('.',' ');
                if(n.Length == 0) n = "时间线";
                if(Regex.IsMatch(n, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)",RegexOptions.IgnoreCase)) n="_"+n;
                if(n.Length>120) n=n.Substring(0,Char.IsHighSurrogate(n[119])?119:120).TrimEnd('.',' ');
                string candidate=n;
                for(int i=2;!used.Add(candidate);i++) candidate=n+"_"+i;
                return candidate;
            }).ToArray();
        }
    }

    public static class Media
    {
        public static bool IsNew(string path,DateTime started)
        {
            return File.Exists(path) && File.GetLastWriteTimeUtc(path)>=started &&
                File.GetCreationTimeUtc(path)>=started.AddSeconds(-2);
        }

        // A growing file can be readable. Require complete top-level boxes and a movie header.
        static uint UInt(BinaryReader reader)
        {
            var b=reader.ReadBytes(4);
            if(b.Length!=4) throw new EndOfStreamException();
            return (uint)(b[0]<<24 | b[1]<<16 | b[2]<<8 | b[3]);
        }
        public static long FinishedSize(string path)
        {
            try {
                using(var f = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var r = new BinaryReader(f)) {
                    bool video=false, index=false;
                    for(int count=0;f.Position<f.Length && count<10000;count++){
                        long start=f.Position;
                        long len=UInt(r);
                        var box=Encoding.ASCII.GetString(r.ReadBytes(4));
                        if(len==1) len=((long)UInt(r)<<32) | UInt(r);
                        if(len==0) len=f.Length-start;
                        if(len<f.Position-start || len>f.Length-start) return 0;
                        if(box=="moov" && len>32) index=true;
                        if(box=="mdat" && len>32) video=true;
                        f.Position=start+len;
                    }
                    return video && index && f.Position==f.Length ? f.Length : 0;
                }
            } catch(IOException) {return 0;}
              catch(UnauthorizedAccessException) {return 0;}
        }
    }
}
