using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
namespace Harbor
{
    public class SavePoint {
        public string Id,File,Hash,When,Reason;
        public long Size;
        public override string ToString(){return Display;}
        public string Display {get{return When+"   ·   "+Reason+"   ·   "+Engine.Bytes(Size);}}
    }
    public partial class Engine
    {
        public static string Bytes(long bytes)
        {
            if(bytes<1024)return bytes+" B";
            if(bytes<1048576)return (bytes/1024d).ToString("0.#")+" KB";
            if(bytes<1073741824)return (bytes/1048576d).ToString("0.##")+" MB";
            return (bytes/1073741824d).ToString("0.##")+" GB";
        }
        static bool ValidSave(string name){ return name!=null && Regex.IsMatch(name,@"\A[0-9a-f]{24}\.json\z",RegexOptions.IgnoreCase); }
        public List<string> Profiles()
        {
            Fs.Guard(ProfileDir);
            return (Directory.Exists(ProfileDir)? Directory.GetFiles(ProfileDir,"*.json").Select(x=>Path.GetFileName(x)).Where(ValidSave):Enumerable.Empty<string>()).OrderBy(x=>x).ToList();
        }
        public int InvalidPoints {get;private set;}
        public List<SavePoint> Points()
        {
            Fs.Guard(Saves);
            InvalidPoints=0;
            var list=new List<SavePoint>();
            foreach(var d in Directory.GetDirectories(Saves)){
                try{
                    Fs.Guard(d);
                    var info=Path.Combine(d,"info.json");
                    var p=Fs.Read<SavePoint>(info);
                    Fs.Check(p!=null && Fs.GuidName(p.Id)==Path.GetFileName(d) && ValidSave(p.File) &&
                        p.Size>0 && p.Size<=67108864 && !String.IsNullOrEmpty(p.When) &&
                        p.Hash!=null && Regex.IsMatch(p.Hash,@"\A[A-F0-9]{64}\z"),"备份记录不完整");
                    string payload=Fs.Safe(d,p.File);Fs.Guard(payload);
                    Fs.Check(new FileInfo(payload).Length==p.Size,"备份文件大小不符");
                    list.Add(p);
                }catch(Exception){InvalidPoints++;}
            }
            return list.OrderByDescending(b=>b.When,StringComparer.Ordinal).ToList();
        }
        public SavePoint Backup(string name,string reason)
        {
            Ready();Fs.Check(ValidSave(name),"请选择有效存档。");
            var file=Fs.Safe(ProfileDir,name);Fs.Guard(file);
            var size=new FileInfo(file).Length;
            Fs.Check(size>0 && size<=67108864,"存档为空或超出 64 MB。");
            var p=new SavePoint{Id=Fs.Id(),File=name,Reason=reason,Size=size,When=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff",System.Globalization.CultureInfo.InvariantCulture),Hash=Fs.Digest(file)};
            var existing=Points().FirstOrDefault(x=>x.File==name && x.Hash==p.Hash);
            if(existing!=null){
                string previous=Fs.Safe(Saves,existing.Id+"\\"+name);Fs.Guard(previous);
                if(File.Exists(previous) && Fs.Digest(previous)==p.Hash){
                    if((existing.Reason=="定时备份"||existing.Reason=="启动前备份")&&reason!="定时备份"&&reason!="启动前备份"){
                        existing.Reason=reason;
                        Fs.AtomicRecord(Path.Combine(Saves,existing.Id,"info.json"),existing);
                    }
                    Log("存档未变化，复用已有备份"); return existing;}
            }
            var dir=Fs.Safe(Saves,p.Id);Fs.Guard(dir);Directory.CreateDirectory(dir);
            var copy=Fs.Safe(dir,name);
            File.Copy(file,copy,false);
            Fs.Check(Fs.Digest(copy)==p.Hash,"存档备份校验失败，原文件保持不变。");
            Fs.Write(Path.Combine(dir,"info.json"),p);Log("已备份单个存档    "+Bytes(size)+"    "+reason);
            return p;
        }
        public void BackupAll(string reason){
            Ready();
            foreach(string name in Profiles())Backup(name,reason);
        }
        static Dictionary<string,object> SaveSummary(string path){
            Fs.Guard(path);
            Fs.Check(new FileInfo(path).Length<=67108864,"文件超过 64 MB。");
            var json=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=67108864,RecursionLimit=160};
            var root=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            var characters=(Dictionary<string,object>)root["characters"];
            var pmc=(Dictionary<string,object>)characters["pmc"];
            var info=(Dictionary<string,object>)pmc["Info"];
            var inv=(Dictionary<string,object>)pmc["Inventory"];
            var items=((System.Collections.IEnumerable)inv["items"]).Cast<object>().ToArray();
            var ids=new HashSet<string>();
            foreach(Dictionary<string,object> item in items)
                Fs.Check(ids.Add((string)item["_id"]),"存档包含重复的物品标识。");
            Fs.Check(ids.Contains((string)inv["stash"]),"缺少仓库记录。");
            var stats=new Dictionary<string,object>{{"物品记录",items.Length}};
            foreach(string key in new[]{"Nickname","Level","Experience","Side"})if(info.ContainsKey(key))stats[key]=info[key];
            if(pmc.ContainsKey("TarCoinBalance"))stats["TarCoinBalance"]=pmc["TarCoinBalance"];
            foreach(var pair in pmc){
                if(pair.Key=="TarCoinBalance")continue;
                stats["区块 "+pair.Key]=json.Serialize(pair.Value);
            }
            return stats;
        }
        public string ComparePoint(SavePoint p,string second=null){
            Fs.Check(ValidSave(p.File)&&ValidSave(second??p.File),"无效角色文件。");
            var source=Fs.Safe(Saves,Fs.GuidName(p.Id)+"\\"+p.File);
            Fs.Guard(source);Fs.Check(Fs.Digest(source)==p.Hash,"备份校验失败，请勿还原。");
            var left=SaveSummary(source);var right=SaveSummary(Fs.Safe(ProfileDir,second??p.File));
            var lines=new List<string>{"已核对备份哈希、JSON 结构、仓库及物品编号。","还原点 → 当前角色"};
            var changed=new List<string>();
            foreach(string key in left.Keys.Union(right.Keys)){
                object a,b;left.TryGetValue(key,out a);right.TryGetValue(key,out b);
                if(key.StartsWith("区块 ")){if(!Object.Equals(a,b))changed.Add(key.Substring(3));}
                else lines.Add(key+"    "+(a??"—")+"  →  "+(b??"—"));
            }
            lines.Add("变化区块    "+(changed.Count==0?"无":String.Join("、",changed)));
            return String.Join("\n",lines);
        }
        public int CleanAutomatic(bool execute){
            Ready();int count=0;
            foreach(var group in Points().GroupBy(p=>p.File,Fs.CI)){
                foreach(var point in group.Where(x=>x.Reason=="定时备份"||x.Reason=="启动前备份").Skip(10)){
                    string dir=Fs.Safe(Saves,Fs.GuidName(point.Id));Fs.Tree(dir);
                    string copy=Path.Combine(dir,point.File);
                    if(Directory.GetFileSystemEntries(dir).Length!=2||Fs.Digest(copy)!=point.Hash)continue;
                    if(execute){File.Delete(copy);File.Delete(Path.Combine(dir,"info.json"));Directory.Delete(dir);}
                    count++;
                }
            }
            return count;
        }
        public void RestoreSave(string id)
        {
            Ready();var p=Points().SingleOrDefault(x=>x.Id==Fs.GuidName(id));
            Fs.Check(p!=null,"所选还原点已损坏或丢失。请刷新列表并选择其他还原点。");
            string copy=Fs.Safe(Saves,p.Id+"\\"+p.File), dest=Fs.Safe(ProfileDir,p.File);
            Fs.Guard(copy);Fs.Guard(dest);
            Fs.Check(Fs.Digest(copy)==p.Hash,"存档路径异常或备份校验失败，未写入。");
            bool exists=Fs.Exists(dest);
            if(exists && Fs.Digest(dest)==p.Hash){Log("当前存档与所选备份相同");return;}
            bool empty=exists && new FileInfo(dest).Length==0;
            var old=exists&&!empty?Backup(p.File,"还原前"):null;
            string temp=Fs.Safe(Saves,Fs.Id()+".tmp");
            Fs.Check(!Fs.Exists(temp),"还原临时文件已存在，请重试。");
            try{
                File.Copy(copy,temp,false);
                Fs.Check(Fs.Digest(temp)==p.Hash,"准备还原时校验失败。");Ready();Fs.Guard(dest);
                if(exists){
                    Fs.Check(empty?new FileInfo(dest).Length==0:Fs.Digest(dest)==old.Hash,"存档已发生变化，已取消还原。");
                    File.Replace(temp,dest,null);
                }else{Directory.CreateDirectory(ProfileDir);File.Move(temp,dest);}
                Fs.Check(Fs.Digest(dest)==p.Hash,"恢复后校验失败，备份仍保留在 Saves。");
                Log("还原单个存档    "+p.When);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
