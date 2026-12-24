using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace Harbor
{
    public class ChooseSide : Exception { }
    internal class InputFile { public string Path,Dest; public long Size; public Func<Stream> Open; }
    public partial class Engine
    {
        static readonly Regex Layout=new Regex(@"^(?:(?<outer>[^\\]+(?:\\[^\\]+)*)\\)?(?<route>BepInEx\\plugins|BepInEx\\config|user\\mods)\\(?<tail>.+)$",RegexOptions.IgnoreCase);
        static bool Note(string path)
        {
            return Regex.IsMatch(Path.GetFileName(path),@"^(read[ _-]?me|license|licence|changes|changelog|说明|安装说明|使用说明|更新日志)(?:[ ._-].*)?$",RegexOptions.IgnoreCase)
                || Regex.IsMatch(Path.GetExtension(path),@"^\.(md|txt|png|jpg|jpeg|pdf|webp|url)$",RegexOptions.IgnoreCase);
        }
        static void AddInput(List<InputFile> list,string path,long length,Func<Stream> open)
        {
            string rel=path.Replace('/','\\');
            foreach(var bit in rel.Split('\\'))Fs.Name(bit);
            Fs.Check(list.Count<15000 && length>=0 && length<=2147483648L,"单包最多 15000 个文件，单文件最大 2 GB。");
            Fs.Check(rel.Length<236,"压缩包内路径过长");
            if(rel.StartsWith("__MACOSX\\",StringComparison.OrdinalIgnoreCase) || Fs.CI.Equals(Path.GetFileName(rel),".DS_Store") || Fs.CI.Equals(Path.GetFileName(rel),"Thumbs.db"))return;
            list.Add(new InputFile{Path=rel,Size=length,Open=open});
        }
        void ReadFolder(string root,string dir,List<InputFile> list)
        {
            Fs.Guard(dir);
            foreach(var path in Directory.EnumerateFileSystemEntries(dir)){
                Fs.Exists(path);
                if(Directory.Exists(path)) ReadFolder(root,path,list);
                else AddInput(list,path.Substring(root.Length+1),new FileInfo(path).Length,()=>File.OpenRead(path));
            }
        }
        static void CheckPayload(string path)
        {
            Fs.Check(!Regex.IsMatch(path,@"\.(exe|com|bat|ps1|cmd|psm1|js|vbs|scr|url|lnk|msi|hta|reg|sys|pif|wsf)$",RegexOptions.IgnoreCase),
                "包含不支持的外部脚本或程序："+path);
        }
        class ManualFiles
        {
            public int Count;
            public long Size;
            public bool Legacy;
            public string Issue;
            public readonly Dictionary<string,string> Plugins=new Dictionary<string,string>(Fs.CI);
        }
        void ReadManualFiles(FileSystemInfo entry,string root,string storage,ManualFiles files)
        {
            Fs.Check((entry.Attributes & FileAttributes.ReparsePoint)==0,"不支持链接："+entry.FullName);
            var directory=entry as DirectoryInfo;
            if(directory!=null){
                Fs.Check(directory.FullName.Length<245,"模组目录过长，请缩短路径。");
                Fs.Name(directory.Name);
                foreach(var child in directory.EnumerateFileSystemInfos())ReadManualFiles(child,root,storage,files);
                return;
            }
            var file=(FileInfo)entry;
            string relative=file.FullName.Substring(root.Length+1);
            if(Fs.CI.Equals(file.Extension,".dll"))
                files.Plugins[relative]=Fs.Identity(file.FullName)+":"+file.LastWriteTimeUtc.Ticks;
            if(Fs.CI.Equals(relative,"package.json"))files.Legacy=true;
            files.Count++;
            files.Size+=file.Length;
            Fs.Check(files.Count<=15000,"文件数量超过 15000，无法接管。");
            if(files.Issue!=null)return;
            try{
                Fs.Check(file.Length<=2147483648L,"单个文件超过 2 GB，无法接管。");
                Fs.Check(file.FullName.Length<245 && storage.Length+relative.Length+1<245,"模组路径过长，请缩短路径。");
                Fs.Name(file.Name);
                CheckPayload(relative);
            }catch(IOException ex){files.Issue=ex.Message;}
        }
        public List<Row> External(List<Row> rows,string selectedName=null)
        {
            return ScanManual(rows,selectedName==null?null:new HashSet<string>(new[]{selectedName},Fs.CI));
        }
        List<Row> ScanManual(List<Row> rows,HashSet<string> names)
        {
            var live=new HashSet<string>(rows.Where(r=>r.Active).SelectMany(r=>r.P.Parts).Select(Target),Fs.CI);
            var known=new HashSet<string>(rows.SelectMany(r=>r.P.Parts).Select(Target),Fs.CI);
            var found=new Dictionary<string,Row>(Fs.CI);
            foreach(string area in new[]{"server","client"}){
                var root=Fs.Safe(Game,Areas[area]);Fs.Guard(root);
                if(!Directory.Exists(root))continue;
                foreach(var entry in new DirectoryInfo(root).EnumerateFileSystemInfos()){
                    string name=entry.Name,path=entry.FullName;
                    if(names!=null && !names.Contains(name))continue;
                    if(live.Contains(path) || name.StartsWith("sptushonka",StringComparison.OrdinalIgnoreCase))continue;
                    bool folder=entry is DirectoryInfo;
                    if(!folder && !Fs.CI.Equals(Path.GetExtension(name),".dll"))continue;
                    var part=new Unit{Area=area,Name=name,Folder=folder};
                    var files=new ManualFiles();
                    string issue=null;
                    try{
                        CheckPart(area,name);
                        part.Key=Fs.Identity(Target(part));
                        string storage=Fs.Safe(Library,new string('0',32)+@"\payload\"+area);
                        ReadManualFiles(entry,folder?path:root,folder?Fs.Safe(storage,name):storage,files);
                        if(files.Plugins.Count==0){
                            if(area!="server" || !files.Legacy)continue;
                            throw new IOException("未发现 DLL，请确认这是适配 SPT 5.0 的服务端模组。");
                        }
                        Fs.Check(area!="server" || folder,"服务端 DLL 应放在 user\\mods 下单独的模组文件夹里。");
                        Fs.Check(!known.Contains(path),"库中已有相同路径的记录，请先核对并归档冲突的旧版。");
                        issue=files.Issue;
                    }catch(IOException ex){issue=ex.Message;}
                     catch(UnauthorizedAccessException ex){issue=ex.Message;}
                    Row row;
                    if(!found.TryGetValue(name,out row)){
                        row=new Row{Manual=true,P=new Pack{Title=name}};
                        found.Add(name,row);
                    }
                    row.P.Parts.Add(part);
                    row.P.Count+=files.Count;row.P.Size+=files.Size;
                    foreach(var plugin in files.Plugins)row.PluginFiles[area+"\\"+plugin.Key]=plugin.Value;
                    if(issue!=null)row.Problem=issue;
                }
            }
            return found.Values.OrderBy(r=>r.P.Title).ToList();
        }
        // Merge into the staged copy only. Never modify a live folder in place.
        void KeepLocal(Pack p,string source,string dest){
            Fs.Guard(source);Fs.Guard(dest);
            Directory.CreateDirectory(dest);
            foreach(string file in Directory.EnumerateFileSystemEntries(source)){
                string path=Fs.Safe(dest,Path.GetFileName(file));
                Fs.Guard(file);Fs.Guard(path);
                if(Directory.Exists(file))KeepLocal(p,file,path);
                else if(!Fs.Exists(path)){
                    p.Size+=new FileInfo(file).Length;p.Count++;
                    Fs.Check(p.Count<=15000 && p.Size<=4294967296L,"合并后的模组超过导入限制。");
                    File.Copy(file,path,false);
                }else Fs.Check(!Directory.Exists(path),"文件和目录重名："+file);
            }
        }
        internal Dictionary<Row,Pack> AdoptBatch(Row[] targets,string[] archives)
        {
            Ready();
            Fs.Check(targets.Length>0 && targets.All(r=>r.Manual && !r.Blocked && r.Problem==null),"请选择可接管的手动模组。");
            Fs.Check(archives!=null && archives.Length>0 && archives.All(f=>File.Exists(f) &&
                Regex.IsMatch(Path.GetExtension(f),@"^\.(zip|rar|7z)$",RegexOptions.IgnoreCase)),"接管需要原始 ZIP、RAR 或 7z 压缩包。");
            var names=new HashSet<string>(targets.Select(r=>r.P.Title),Fs.CI);
            Fs.Check(names.Count==targets.Length,"重复选择了同一个模组。");
            var managed=Scan();
            Fs.Check(!managed.Any(r=>r.Blocked),"请先处理异常模组记录。");
            var owned=new HashSet<string>(managed.SelectMany(r=>r.P.Parts).Select(u=>u.Relative),Fs.CI);
            var selected=targets.SelectMany(r=>r.P.Parts).ToDictionary(u=>u.Relative,Fs.CI);
            var current=ScanManual(managed,names);
            var lookup=current.ToDictionary(r=>r.P.Title,Fs.CI);
            foreach(var row in targets)CheckManual(row,lookup);
            var packages=new List<Pack>();
            var matches=new Dictionary<string,Pack>(Fs.CI);
            var result=new Dictionary<Row,Pack>();
            var journal=new Journal{Label="从原压缩包接管    "+String.Join("、",names)};
            try{
                foreach(string archive in archives){
                    var p=ImportCore(archive,null,targets);
                    packages.Add(p);
                    Fs.Check(p.Parts.Any(u=>selected.ContainsKey(u.Relative)),"压缩包与所选模组路径不匹配："+p.Title);
                    foreach(var u in p.Parts){
                        Fs.Check(owned.Add(u.Relative),"与受管模组或其他压缩包冲突："+u.Name);
                        var step=new Step{PackId=p.Id,Relative=u.Relative,Key=u.Key,Enable=true};
                        string live=Target(u);Fs.Guard(live);
                        Unit old;
                        if(selected.TryGetValue(u.Relative,out old)){
                            Fs.Check(old.Folder==u.Folder && Fs.Identity(live)==old.Key,"所选模组已变化："+u.Name);
                            matches.Add(u.Relative,p);
                        }
                        if(Fs.Exists(live)){
                            Fs.Check(old!=null || u.Area=="config","压缩包还包含未选择的模组，请一并勾选："+u.Name);
                            Fs.Check(Directory.Exists(live)==u.Folder,"文件与目录类型冲突："+u.Name);
                            step.OriginalKey=Fs.Identity(live);
                            Fs.Tree(live);
                            if(u.Folder)KeepLocal(p,live,Stored(p,u));
                        }
                        journal.Steps.Add(step);
                    }
                    Fs.AtomicRecord(Path.Combine(Package(p.Id),"manifest.json"),p);
                }
                var latest=ScanManual(managed,names).ToDictionary(r=>r.P.Title,Fs.CI);
                foreach(var row in targets){
                    CheckManual(row,latest);
                    Fs.Check(row.P.Parts.All(u=>matches.ContainsKey(u.Relative)),"压缩包没有覆盖所选模组的全部安装位置："+row.P.Title);
                    var packs=row.P.Parts.Select(u=>matches[u.Relative]).Distinct().ToArray();
                    Fs.Check(packs.Length==1,"同名双端模组请选择完整的双端压缩包。");
                    result.Add(row,packs[0]);
                }
                ApplyJournal(journal);
                return result;
            }catch{
                // Retain the imported payload only while interrupted recovery still needs it.
                if(!Interrupted)foreach(var p in packages){
                    string path=Package(p.Id);
                    string temp=Fs.Safe(Home,@"Inbox\"+p.Id);
                    Fs.Guard(temp);Fs.Tree(path);
                    Directory.Move(path,temp);
                    try{Fs.Tree(temp);Directory.Delete(temp,true);}
                    catch(IOException){Log("未能清理接管暂存目录    "+temp);}
                    catch(UnauthorizedAccessException){Log("未能清理接管暂存目录    "+temp);}
                }
                throw;
            }
        }
        static void CheckManual(Row selected,Dictionary<string,Row> current)
        {
            var expected=selected.P;
            Row actual;
            Fs.Check(current.TryGetValue(expected.Title,out actual) && actual.Problem==null
                && actual.P.Size==expected.Size && actual.P.Count==expected.Count
                && actual.PluginFiles.Count==selected.PluginFiles.Count && !actual.PluginFiles.Except(selected.PluginFiles).Any()
                && actual.P.Parts.Count==expected.Parts.Count && actual.P.Parts.All(a=>expected.Parts.Any(b=>
                    Fs.CI.Equals(a.Relative,b.Relative) && a.Folder==b.Folder && a.Key==b.Key)),
                "「"+expected.Title+"」已变化或已被接管。请刷新模组库后重新核对。");
        }
        public Pack Import(string source,string manualSide=null){
            return ImportCore(source,manualSide,null);
        }
        Pack ImportCore(string source,string manualSide,Row[] adoption)
        {
            Ready();
            string path=Path.GetFullPath(source).TrimEnd('\\');
            Fs.Guard(path);
            bool bundled=adoption==null&&manualSide==null&&Directory.Exists(path)&&Fs.CI.Equals(path,Path.Combine(Home,"Optional"));
            foreach(string excluded in new[]{Home,Game}){
                if(bundled&&excluded==Home)continue;
                Fs.Check(!(path+"\\").StartsWith(excluded+"\\",StringComparison.OrdinalIgnoreCase)
                    && !(excluded+"\\").StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase),
                    "请从游戏和管理器之外的下载目录导入，不能把安装目录本身作为模组。");
            }
            var files=new List<InputFile>();
            if(Directory.Exists(path)){
                ReadFolder(path,path,files);string title=Path.GetFileName(path);
                if(bundled){
                    var expected=new HashSet<string>(Fs.CI){@"user\mods\SPTWorkshop.Rules\SPTWorkshop.Rules.dll",@"user\mods\SPTWorkshop.Rules\settings.json"};
                    Fs.Check(files.Count==2&&files.All(f=>f.Size>0&&expected.Remove(f.Path)),"随包扩展缺少文件或混入额外内容，请重新解压完整的 Optional 文件夹。");
                    title="SPTWorkshop.Rules";
                }
                if(Fs.CI.Equals(title,"BepInEx") || Fs.CI.Equals(title,"user"))
                    foreach(var f in files) f.Path=title+"\\"+f.Path;
                return Install(title,files,manualSide);
            }
            string ext=Path.GetExtension(path),titleFile=Path.GetFileNameWithoutExtension(path);
            if(Fs.CI.Equals(ext,".dll")){
                AddInput(files,Path.GetFileName(path),new FileInfo(path).Length,()=>File.OpenRead(path));
                return Install(titleFile,files,manualSide);
            }
            if(Fs.CI.Equals(ext,".rar") || Fs.CI.Equals(ext,".7z"))
                return ImportArchive(path,titleFile,manualSide,Fs.CI.Equals(ext,".rar"),adoption);
            Fs.Check(Fs.CI.Equals(ext,".zip"),"请选择 ZIP、RAR、7z、已解压的模组文件夹或 DLL。");
            using(var zip=ZipFile.OpenRead(path)){
                Fs.Check(zip.Entries.Count<=20000,"压缩包条目过多");
                foreach(var e in zip.Entries){
                    Fs.Check(((e.ExternalAttributes>>16)&0xF000)!=0xA000 && (e.ExternalAttributes & 0x400)==0,"不支持压缩包内的链接。");
                    if(e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")){
                        foreach(string bit in e.FullName.Substring(0,e.FullName.Length-1).Replace('/','\\').Split('\\')) Fs.Name(bit);
                        continue;
                    }
                    AddInput(files,e.FullName,e.Length,()=>e.Open());
                }
                return Install(titleFile,files,manualSide,null,adoption);
            }
        }
        Pack Install(string title,List<InputFile> files,string manualSide,Action<string> extract=null,Row[] adoption=null)
        {
            Fs.Name(title);
            Fs.Check(files.Any(f=>Fs.CI.Equals(Path.GetExtension(f.Path),".dll")),"没有找到 DLL。此版只接受含 DLL 的 SPT 5 模组，请检查版本。");
            Fs.Check(files.Sum(f=>f.Size)<=4294967296L,"模组总大小超过 4 GB，已停止。");
            bool standard=files.Any(f=>Layout.IsMatch(f.Path));
            if(!standard){
                foreach(var f in files){
                    Fs.Check(!Regex.IsMatch(f.Path,@"(^|\\)(SPT_Runtime|SPT_Data|user|BepInEx|EscapeFromTarkov_Data|GameAssembly\.dll|winhttp\.dll|version\.dll|doorstop_config\.ini|SPT\.Server\.dll|sptushonka[^\\]*)(\\|$)",RegexOptions.IgnoreCase),
                        "包含受保护的路径或不支持的安装结构："+f.Path);
                }
                if(adoption!=null){
                    var candidates=adoption.SelectMany(r=>r.P.Parts).Where(u=>files.Any(f=>
                        Fs.CI.Equals(f.Path.Split('\\')[0],u.Name) || (u.Folder && f.Path.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Fs.Safe(Target(u),f.Path))))).ToArray();
                    Fs.Check(candidates.Length==1,"无法唯一匹配压缩包，请使用包含完整安装路径的原包。");
                    var match=candidates[0];
                    manualSide=match.Area;
                    foreach(var f in files.Where(x=>!Note(x.Path) || x.Path.Contains("\\"))){
                        if(match.Folder && !f.Path.StartsWith(match.Name+"\\",StringComparison.OrdinalIgnoreCase))f.Path=match.Name+"\\"+f.Path;
                        f.Path=(match.Area=="client"?@"BepInEx\plugins\":@"user\mods\")+f.Path;
                    }
                    standard=true;
                }
                if(manualSide==null)throw new ChooseSide();
                Fs.Check(manualSide=="client" || manualSide=="server","请选择正确的安装类型。");
            }
            var p=new Pack{Id=Fs.Id(),Title=title,Added=DateTime.Now.ToString("yyyy-MM-dd HH:mm")};
            var units=new Dictionary<string,Unit>(Fs.CI);
            var outputs=new HashSet<string>(Fs.CI);
            var rawTop=files.Where(f=>!Note(f.Path)).Select(f=>f.Path.Split('\\')[0]).Distinct(Fs.CI).ToList();
            bool wrapped=rawTop.Count==1 && files.Any(f=>f.Path.StartsWith(rawTop[0]+"\\",StringComparison.OrdinalIgnoreCase));
            var stage=Fs.Safe(Home,"Inbox\\"+p.Id);
            foreach(var f in files){
                string area,tail;
                if(standard){
                    var match=Layout.Match(f.Path);
                    if(!match.Success){if(Note(f.Path))continue;throw new IOException("包内有无法管理的文件，整包未导入。\n"+f.Path);}
                    var route=match.Groups["route"].Value;
                    area=Fs.CI.Equals(route,@"user\mods")?"server":Fs.CI.Equals(route,@"BepInEx\plugins")?"client":"config";
                    tail=match.Groups["tail"].Value;
                    if(!tail.Contains("\\") && Note(tail))continue;
                    if(area=="server" && !tail.Contains("\\"))throw new IOException("服务端文件须放在 user\\mods 下的独立模组文件夹中。\n"+tail);
                    if(area=="config")Fs.Check(Regex.IsMatch(tail,@"\.(cfg|json|ini|xml|yaml|yml|toml)$",RegexOptions.IgnoreCase),"不支持的配置文件："+tail);
                }else{
                    area=manualSide;
                    if(wrapped && !f.Path.Contains("\\") && Note(f.Path))continue;
                    tail=wrapped?f.Path:title+"\\"+f.Path;
                }
                CheckPayload(tail);
                string name=tail.Split('\\')[0]; CheckPart(area,name);
                f.Dest=area+"\\"+tail;
                Fs.Check(outputs.Add(f.Dest),"包内有同名路径："+tail);
                Fs.Safe(Game,Areas[area]+"\\"+tail);Fs.Safe(stage,"payload\\"+f.Dest);
                Fs.Safe(Package(p.Id),"payload\\"+f.Dest);
                var key=area+"\\"+name;
                if(!units.ContainsKey(key))units[key]=new Unit{Area=area,Name=name,Folder=tail.Contains("\\")};
                Fs.Check(units[key].Folder==tail.Contains("\\"),"文件和目录同名："+name);
                p.Size+=f.Size;p.Count++;
            }
            p.Parts=units.Values.ToList();
            Fs.Check(p.Parts.Count>0 && p.Parts.Count<=512,"模组顶层项目数量异常。");
            foreach(string area in p.Parts.Select(u=>u.Area).Distinct().Where(a=>a!="config"))
                Fs.Check(outputs.Any(v=>v.StartsWith(area+"\\") && v.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)),"此包有一端缺少 DLL，请核实模组版本。");
            Fs.Check(p.Parts.Any(u=>u.Area!="config"),"没有可安装的模组。");
            foreach(var row in Scan()){
                Fs.Check(!Fs.CI.Equals(row.P.Title,title) || !new HashSet<string>(row.P.Parts.Select(u=>u.Relative),Fs.CI).SetEquals(units.Keys),
                    "库中已有同名同路径的模组。更新前请先停用并归档旧版。");
            }
            Fs.Check(new DriveInfo(Path.GetPathRoot(Home)).AvailableFreeSpace > p.Size+67108864L,"剩余磁盘空间不足。");
            Fs.Guard(stage);Fs.Check(!Fs.Exists(stage),"导入目录已存在");
            Directory.CreateDirectory(stage);
            try{
                if(extract!=null)extract(stage);
                else{
                byte[] buf=new byte[131072];
                foreach(var f in files.Where(f=>f.Dest!=null)){
                    string dest=Fs.Safe(stage,"payload\\"+f.Dest);
                    Fs.Guard(dest);Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using(var input=f.Open())using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        long size=0;int n;
                        while((n=input.Read(buf,0,buf.Length))>0){size+=n;Fs.Check(size<=f.Size,"解压数据超出声明长度。");output.Write(buf,0,n);}
                        Fs.Check(size==f.Size,"文件内容不完整："+f.Path);
                    }
                }
                }
                foreach(var u in p.Parts)u.Key=Fs.Identity(Fs.Safe(stage,"payload\\"+u.Relative));
                Fs.Write(Path.Combine(stage,"manifest.json"),p);
                Directory.Move(stage,Package(p.Id));
            }catch{
                // Only the unique, unpublished staging directory created above can be removed.
                try{Fs.Tree(stage);Directory.Delete(stage,true);}catch{}
                throw;
            }
            if(adoption==null)Log("导入并保持停用    "+p.Title+"    "+p.Category);return p;
        }
    }
}
