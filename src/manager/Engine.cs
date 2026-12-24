using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Harbor
{
    internal static class Fs
    {
        public static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
        public static void Check(bool ok, string message) { if(!ok) throw new IOException(message); }
        public static void Name(string name)
        {
            Check(!String.IsNullOrWhiteSpace(name) && name.Length<=168 && name.Trim()==name &&
                  !name.EndsWith(".") && name.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
                  !Regex.IsMatch(name,@"^(CON|AUX|NUL|PRN|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)(\s*\.|$)",RegexOptions.IgnoreCase)
                  && !Regex.IsMatch(name,@"[\u202a-\u202e\u2066-\u2069]"),"不支持的文件名或路径：" + name);
        }
        public static string Safe(string root,string rel)
        {
            root=Path.GetFullPath(root).TrimEnd('\\');
            foreach(string name in rel.Split('\\')) Name(name);
            var path=Path.GetFullPath(Path.Combine(root,rel));
            Check(path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase) && path.Length<245,"路径无效或过长，请把工具和游戏放在较短的独立路径。项目为 " + rel);
            return path;
        }
        // Reject links on both existing targets and parent directories, including broken links.
        public static bool Exists(string path)
        {
            try {
                var a=File.GetAttributes(path);
                Check((a & FileAttributes.ReparsePoint)==0,"检测到链接或目录联接，操作已停止：" + path);
                return true;
            }
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
        }
        public static void Guard(string path)
        {
            string current=Path.GetFullPath(path);
            while(current!=null){ Exists(current); current=Path.GetDirectoryName(current); }
        }
        public static void Tree(string dir)
        {
            Guard(dir);
            if(Directory.Exists(dir)) foreach(string p in Directory.EnumerateFileSystemEntries(dir)){
                Exists(p); if(Directory.Exists(p)) Tree(p);
            }
        }
        public static string Id(){return Guid.NewGuid().ToString("N");}
        public static string GuidName(string name){ Check(name!=null && Regex.IsMatch(name,@"\A[a-f0-9]{32}\z"),"记录编号异常"); return name; }
        public static string Digest(string path)
        {
            using(var h=SHA256.Create()) using(var stream=File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","");
        }
        public static T Read<T>(string path)
        {
            Guard(path);
            Check(new FileInfo(path).Length<4194304,"记录文件过大：" + path);
            return new JavaScriptSerializer {MaxJsonLength=4194304}.Deserialize<T>(File.ReadAllText(path,Encoding.UTF8));
        }
        public static void AtomicRecord(string path,object data)
        {
            Guard(path);
            if(!Exists(path)){Write(path,data);return;}
            string tmp=Path.Combine(Path.GetDirectoryName(path),Id()+".new");
            Write(tmp,data);
            try{Guard(path);File.Replace(tmp,path,null);}
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        public static void Write(string path,object data)
        {
            Guard(path);
            var temp=path+"."+Id().Substring(0,8)+".tmp";
            var bytes=new UTF8Encoding(false).GetBytes(new JavaScriptSerializer {MaxJsonLength=4194304}.Serialize(data));
            Check(bytes.Length<4194304,"本次操作的记录过大，请分批操作");
            bool created=false;
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                }
                File.Move(temp,path);created=false;
            }finally{if(created && File.Exists(temp))File.Delete(temp);}
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct FileInfoWin {
            public uint attrs,created1,created2,accessed1,accessed2,written1,written2,serial,high,low,links,indexHigh,indexLow;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        private static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfoWin info);
        // NTFS object identity remains stable across a rename on one volume.
        public static string Identity(string path)
        {
            Guard(path);
            using(var h=CreateFile(path,0,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero)){
                FileInfoWin info;
                if(h.IsInvalid || !GetFileInformationByHandle(h,out info)) throw new IOException("无法核对文件标识：" + path);
                Check((info.attrs & (uint)FileAttributes.ReparsePoint)==0,"不允许链接");
                return info.serial.ToString("X8")+info.indexHigh.ToString("X8")+info.indexLow.ToString("X8");
            }
        }
    }

    public class Unit {
        public string Area, Name, Key;
        public bool Folder;
        public string Relative { get {return Area+"\\"+Name;} }
    }
    public class Pack {
        public string Id, Title, Added;
        public List<Unit> Parts=new List<Unit>();
        public long Size;
        public int Count;
        public string Category { get {
            if(Parts.Count==0)return "异常";
            bool s=Parts.Any(u=>u.Area=="server"), c=Parts.Any(u=>u.Area!="server");
            return s && c ? "双端" : s ? "服务端" : "客户端";
        }}
    }
    public class Row {
        public Pack P;
        public bool Active,Blocked,Manual;
        internal readonly Dictionary<string,string> PluginFiles=new Dictionary<string,string>(Fs.CI);
        public string Problem;
        public string State {get{return Blocked?"需检查":Active?"已启用":String.IsNullOrEmpty(Problem)?"已停用":"有冲突";}}
    }
    public class Step {
        public string PackId, Relative, Key, OriginalKey;
        public bool Enable,ReturnOriginal;
    }
    public class Journal {
        public string Label;
        public List<Step> Steps=new List<Step>();
    }
    public partial class Engine
    {
        public readonly string Home,Game,Library,Archive,Pending,Runtime,ProfileDir,Saves;
        public static readonly Dictionary<string,string> Areas=new Dictionary<string,string>{
            {"client",@"BepInEx\plugins"}, {"server",@"SPT_Runtime\user\mods"}, {"config",@"BepInEx\config"}};
        public string LogFile {get{return Path.Combine(Home,"history.log");}}
        public bool Interrupted {get{return Fs.Exists(Pending);}}
        public bool TunerInterrupted {get{string f=Fs.Safe(Home,@"Tuner\pending.json");Fs.Guard(f);return Fs.Exists(f);}}
        public string InstallKey {get;private set;}
        public string ServerName {get;private set;}
        public string LauncherName {get;private set;}

        IEnumerable<string> Candidates(string[] known)
        {
            foreach(string name in known)yield return name;
            // Framework can open the directory as soon as EnumerateFiles is called.
            // Start the fallback scan only after both standard names have failed.
            foreach(string path in Directory.GetFiles(Runtime,"*.exe")){
                string name=Path.GetFileName(path);
                if(!known.Contains(name,Fs.CI))yield return name;
            }
        }
        string ResolveProgram(string role)
        {
            string[] known={"SPT."+role+".exe",role+".exe"};
            string label=role=="Server"?"服务端":"启动器",product="SPT."+role;
            var matches=new List<string>();
            var versions=new List<string>();
            // AppHost retains the managed assembly identity when a distributor renames the exe.
            foreach(string name in Candidates(known)){
                bool standard=known.Contains(name,Fs.CI);
                string path=Path.Combine(Runtime,name);
                if(!File.Exists(path))continue;
                if(!standard && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                Fs.Guard(path);
#if TEST
                if(standard)return name;
#endif
                var v=FileVersionInfo.GetVersionInfo(path);
                bool assembly=Fs.CI.Equals(v.OriginalFilename,product+".dll") || Fs.CI.Equals(v.InternalName,product+".dll");
                bool branded=Fs.CI.Equals(v.ProductName,product);
                if(standard ? !(branded || assembly) : !(branded && assembly))continue;
                Fs.Safe(Runtime,name);
                if(v.FileMajorPart!=5 || v.FileMinorPart!=0 || v.FileBuildPart!=0 || (role=="Server" && v.FilePrivatePart!=0)){
                    versions.Add(name+" ("+v.FileVersion+")");continue;
                }
                if(standard)return name;
                matches.Add(name);
            }
            Fs.Check(matches.Count<=1,"检测到多个改名的 SPT "+label+"，请只保留一个或将所需文件恢复为 "+known[0]+"。");
            if(matches.Count==1)return matches[0];
            Fs.Check(versions.Count==0,label+"版本不匹配，仅支持 SPT 5.0.0。检测到 "+String.Join("、",versions));
            throw new IOException("未找到兼容的 SPT "+label+"。请检查 SPT_Runtime 下的 "+known[0]+" 或 "+known[1]+"。");
        }
        public void CheckWorkshop(){
            Fs.Check(!TunerInterrupted,"工坊有未完成的操作，请先在「修改器 → 历史与还原」中恢复。");
        }
        public Engine(string home,string game)
        {
            Home=Path.GetFullPath(home).TrimEnd('\\');Game=Path.GetFullPath(game).TrimEnd('\\');
            Fs.Check(Home.Length>2 && Game.Length>2 && Fs.CI.Equals(Path.GetPathRoot(Home),Path.GetPathRoot(Game)) &&
                !(Home+"\\").StartsWith(Game+"\\",StringComparison.OrdinalIgnoreCase) &&
                !(Game+"\\").StartsWith(Home+"\\",StringComparison.OrdinalIgnoreCase),"管理器须与游戏同盘，放在游戏目录之外。");
            Fs.Guard(Home);Fs.Guard(Game);
            Runtime=Fs.Safe(Game,"SPT_Runtime");
            ProfileDir=Fs.Safe(Game,@"SPT_Runtime\user\profiles");
            Library=Fs.Safe(Home,"Library"); Archive=Fs.Safe(Home,"Archive"); Saves=Fs.Safe(Home,"Saves");
            Pending=Fs.Safe(Home,"pending.json");
            foreach(var p in new[]{Library,Archive,Saves,Fs.Safe(Home,"Inbox")}) {
                Fs.Guard(p); Directory.CreateDirectory(p);
            }
        }
        public void Validate()
        {
            foreach(var p in new[]{Home,Library,Archive,Saves,Runtime,Game}) Fs.Guard(p);
            foreach(string r in Areas.Values){
                string dir=Fs.Safe(Game,r);Fs.Guard(dir);
                Fs.Check(!File.Exists(dir),"加载目录被同名文件占用："+r);
            }
            foreach(string f in new[]{"EscapeFromTarkov.exe",
                         @"BepInEx\plugins\sptushonka\SPTushonka.Core.dll"}){
                var p=Fs.Safe(Game,f); Fs.Guard(p); Fs.Check(File.Exists(p),"缺少核心文件："+f);
            }
            Fs.Check(Directory.Exists(Runtime),"缺少 SPT_Runtime 文件夹，请选择正确的游戏根目录。");
            ServerName=ResolveProgram("Server");
            LauncherName=ResolveProgram("Launcher");
#if !TEST
            var eft=FileVersionInfo.GetVersionInfo(Path.Combine(Game,"EscapeFromTarkov.exe"));
            Fs.Check(eft.FileMajorPart==1 && eft.FileMinorPart==3 && eft.FileBuildPart==5 && eft.FilePrivatePart==48982,
                "版本不匹配，已暂停写入。仅支持 SPT 5.0.0 / 48982。");
            var core=Fs.Safe(Runtime,@"SPT_Data\configs\core.json");
            var settings=Fs.Read<Dictionary<string,object>>(core);
            Fs.Check(settings!=null && settings.ContainsKey("compatibleTarkovVersion") && Convert.ToString(settings["compatibleTarkovVersion"])=="1.3.5.1.48982","服务端配置的游戏版本不是 48982，请核对安装。");
#endif
            string key=Fs.Identity(Game)+Fs.Identity(Runtime);
            if(InstallKey==null)InstallKey=key;
            Fs.Check(InstallKey==key,"游戏目录已被替换，已停止操作。请重新打开工具核对安装。");
        }
        IEnumerable<string> ProgramNames(string role,string selected)
        {
            return new[]{role,"SPT."+role,Path.GetFileNameWithoutExtension(selected)}
                .Where(n=>!String.IsNullOrEmpty(n)).Distinct(Fs.CI);
        }
        public bool LocalServer()
        {
            if(String.IsNullOrEmpty(ServerName))return false;
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ServerName)))using(p){
                try{if(Fs.CI.Equals(p.MainModule.FileName,Path.Combine(Runtime,ServerName)))return true;}
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
            return false;
        }
        public string Running()
        {
            var names=new List<string>();
            var servers=ProgramNames("Server",ServerName).ToArray();
            var launchers=ProgramNames("Launcher",LauncherName).ToArray();
            foreach(string name in servers.Concat(launchers).Concat(new[]{"EscapeFromTarkov","EscapeFromTarkov_BE"})){
                var role=servers.Contains(name,Fs.CI)?"Server":launchers.Contains(name,Fs.CI)?"Launcher":name;
                foreach(var p in Process.GetProcessesByName(name))using(p){
                    try{
                        var module=p.MainModule;if(module==null)continue;
                        string filename=module.FileName;
                        if(!String.IsNullOrEmpty(filename) && !filename.StartsWith(Game+"\\",StringComparison.OrdinalIgnoreCase))continue;
                    }catch(InvalidOperationException){continue;}catch(System.ComponentModel.Win32Exception){}
                    if(!names.Contains(role))names.Add(role);
                }
            }
            return String.Join("、",names);
        }
        public void Idle()
        {
            Validate();
            var names=Running();
            Fs.Check(names.Length==0,"请先正常退出游戏、启动器和服务端。正在运行："+names);
        }
        public void Ready()
        {
            Idle();CheckWorkshop(); Fs.Check(!Interrupted,"上次操作被中断，请先在「还原与存档」中回退。");
        }
        public void Log(string message)
        {
            try {Fs.Guard(LogFile);File.AppendAllText(LogFile,DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss")+"    "+message.Replace('\r',' ').Replace('\n',' ')+Environment.NewLine,Encoding.UTF8);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public static void CheckPart(string area,string name)
        {
            Fs.Name(name);
            Fs.Check(Areas.ContainsKey(area),"未识别的模组类型");
            Fs.Check(!name.StartsWith("sptushonka",StringComparison.OrdinalIgnoreCase)
                && !Fs.CI.Equals(name,"BepInEx.cfg") && !Fs.CI.Equals(name,"com.bepis.bepinex.configurationmanager.cfg")
                && !Fs.CI.Equals(name,"order.json"),"内置组件或公共配置受保护："+name);
        }
        public string Package(string id){return Fs.Safe(Library,Fs.GuidName(id));}
        public string Stored(Pack p,Unit u){CheckPart(u.Area,u.Name);return Fs.Safe(Package(p.Id),"payload\\"+u.Relative);}
        public string Target(Unit u){CheckPart(u.Area,u.Name);return Fs.Safe(Game,Areas[u.Area]+"\\"+u.Name);}
        public Pack Get(string id)
        {
            var p=Fs.Read<Pack>(Path.Combine(Package(id),"manifest.json"));
            Fs.Check(p!=null && p.Id==id && !String.IsNullOrWhiteSpace(p.Title) && p.Parts!=null && p.Parts.Count>0,"模组记录异常："+id);
            var unique=new HashSet<string>(Fs.CI);
            foreach(var u in p.Parts){
                Target(u);Stored(p,u);Fs.Check(unique.Add(u.Relative) && !String.IsNullOrEmpty(u.Key),"模组记录重复或不完整");
            }
            return p;
        }
        public Row Inspect(Pack p)
        {
            var row=new Row{P=p}; int on=0;
            try{
                foreach(var u in p.Parts){
                    string from=Stored(p,u),to=Target(u);Fs.Guard(from);Fs.Guard(to);
                    if(Fs.Exists(from)){
                        Fs.Check(Fs.Identity(from)==u.Key,"库内文件已被替换："+u.Name);
                        if(Fs.Exists(to)) row.Problem="已有同名文件或文件夹，禁止覆盖："+to;
                    }else{
                        Fs.Check(Fs.Exists(to) && Fs.Identity(to)==u.Key,"文件丢失或已被替换，已停止自动操作："+to);
                        on++;
                    }
                }
                Fs.Check(on==0 || on==p.Parts.Count,"模组只移动了一部分，请检查中断记录。");
                row.Active=on>0;
            }catch(Exception ex){row.Blocked=true;row.Problem=ex.Message;}
            return row;
        }
        public List<Row> Scan()
        {
            Fs.Guard(Library);
            var list=new List<Row>();
            foreach(string path in Directory.GetDirectories(Library)){
                string id=Path.GetFileName(path);
                try{list.Add(Inspect(Get(id)));}
                catch(Exception ex){
                    list.Add(new Row{P=new Pack{Id=id,Title="异常记录 · "+id},Blocked=true,Problem="无法读取模组记录，请检查 "+path+"\n"+ex.Message});
                }
            }
            return list.OrderByDescending(r=>r.Active).ThenBy(r=>r.P.Title).ToList();
        }
        public void Isolate(string id)
        {
            Ready();
            Fs.Name(id);var dir=Fs.Safe(Library,id);
            var row=Scan().Single(r=>r.P.Id==id);
            Fs.Check(row.Blocked,"只能隔离异常记录。");
            Fs.Tree(dir);
            foreach(var u in row.P.Parts){
                string live=Target(u);Fs.Guard(live);
                Fs.Check(!Fs.Exists(live) || Fs.Identity(live)!=u.Key,"仍有可核对的模组文件，请先在「还原与存档」使用全部停用。");
            }
            var quarantine=Fs.Safe(Home,"Quarantine");Fs.Guard(quarantine);
            Directory.CreateDirectory(quarantine);
            var dest=Fs.Safe(quarantine,Fs.Id());Fs.Guard(dest);
            Directory.Move(dir,dest);
            Log("隔离异常记录    "+id+"    "+dest+"    游戏内未识别文件保持原位");
        }
        public List<Row> Archived()
        {
            Fs.Guard(Archive);var result=new List<Row>();
            foreach(var dir in Directory.GetDirectories(Archive)){
                var id=Path.GetFileName(dir);
                try{
                    var p=Fs.Read<Pack>(Path.Combine(dir,"manifest.json"));
                    Fs.Check(p!=null && p.Id==Fs.GuidName(id) && p.Parts!=null && p.Parts.Count>0 && !String.IsNullOrWhiteSpace(p.Title),"归档信息不完整");
                    foreach(var u in p.Parts)CheckPart(u.Area,u.Name);
                    result.Add(new Row{P=p});
                }catch(Exception ex){
                    result.Add(new Row{P=new Pack{Id=id,Title="异常归档 · "+id},Blocked=true,Problem=ex.Message});
                }
            }
            return result.OrderByDescending(r=>r.P.Added).ToList();
        }
        public void Retire(string id,bool archive)
        {
            Ready();
            var dir=Fs.Safe(Archive,Fs.GuidName(id));
            var live=Package(id); Fs.Guard(dir);Fs.Guard(live);
            if(archive){
                var status=Inspect(Get(id));Fs.Check(!status.Blocked && !status.Active,"仅可归档已停用且完整的模组。");
                Directory.Move(live,dir);Log("移入归档    "+status.P.Title);
            }else{
                Fs.Tree(dir); var p=Fs.Read<Pack>(Path.Combine(dir,"manifest.json"));
                Fs.Check(p.Id==id && p.Parts.Count>0,"归档信息异常");
                foreach(var u in p.Parts){CheckPart(u.Area,u.Name);Fs.Check(Fs.Identity(Fs.Safe(dir,"payload\\"+u.Relative))==u.Key,"归档已改变");}
                Directory.Move(dir,live);Log("移回模组库    "+p.Title);
            }
        }
        public bool HasOriginal(Pack pack){
            return !String.IsNullOrEmpty(pack.Id) && pack.Parts.Any(u=>Fs.Exists(Original(pack,u)));
        }
        public void RestoreOriginal(string id){
            Ready();var p=Get(id);var status=Inspect(p);
            Fs.Check(!status.Active&&!status.Blocked&&status.Problem==null,"请先停用并处理同名冲突。");
            var op=new Journal{Label="恢复原安装    "+p.Title};
            foreach(var u in p.Parts){
                var path=Original(p,u);Fs.Guard(path);
                if(!Fs.Exists(path))continue;
                Fs.Tree(path);
                op.Steps.Add(new Step{PackId=id,Relative=u.Relative,Key=u.Key,OriginalKey=Fs.Identity(path),ReturnOriginal=true});
            }
            Fs.Check(op.Steps.Count>0,"找不到原安装备份。");
            ApplyJournal(op);
            Retire(id,true);
        }
        public void ApplySet(Dictionary<string,bool> states){
            Ready();var list=Scan();
            Fs.Check(states.Count==list.Count&&list.All(r=>states.ContainsKey(r.P.Id)&&!r.Blocked),"模组库已改变，请重新保存方案。");
            var journal=new Journal{Label="应用模组方案"};
            var used=new HashSet<string>(Fs.CI);
            foreach(var row in list){
                bool on=states[row.P.Id];if(row.Active==on)continue;
                foreach(var u in row.P.Parts){
                    Fs.Check(used.Add(Target(u))&&row.Problem==null,"方案包含冲突项，请先手动处理 "+u.Name);
                    Fs.Tree(on?Stored(row.P,u):Target(u));
                    journal.Steps.Add(new Step{PackId=row.P.Id,Relative=u.Relative,Key=u.Key,Enable=on});
                }
            }
            if(journal.Steps.Count>0)ApplyJournal(journal);
        }
        public void Change(IEnumerable<string> ids,bool enable)
        {
            Ready(); var op=new Journal();var names=new List<string>();var targets=new HashSet<string>(Fs.CI);
            foreach(var id in ids.Distinct()){
                var p=Get(id);var row=Inspect(p);
                Fs.Check(!row.Blocked && String.IsNullOrEmpty(row.Problem),row.Problem);
                if(row.Active==enable)continue;
                names.Add(p.Title);
                foreach(var u in p.Parts){
                    Fs.Check(targets.Add(Target(u)),"模组之间有同名项目："+u.Name);
                    var from=enable?Stored(p,u):Target(u);
                    Fs.Tree(from);
                    op.Steps.Add(new Step{PackId=id,Relative=u.Relative,Enable=enable,Key=u.Key});
                }
            }
            if(op.Steps.Count==0)return;
            op.Label=(enable?"启用":"停用")+"    "+String.Join("、",names);
            ApplyJournal(op);
        }
        // Emergency mode processes only positively identified payloads, even for partial packages.
        public string Emergency()
        {
            Idle();
            if(Interrupted)Recover();
            var op=new Journal{Label="应急停用"};
            var issues=new List<string>();
            var targets=new HashSet<string>(Fs.CI);
            foreach(string dir in Directory.GetDirectories(Library)){
                Pack p;
                try{p=Get(Path.GetFileName(dir));}
                catch(Exception ex){issues.Add(Path.GetFileName(dir)+"  "+ex.Message);continue;}
                foreach(var u in p.Parts){
                    try{
                        string local=Stored(p,u),live=Target(u);
                        Fs.Guard(local);Fs.Guard(live);
                        if(Fs.Exists(local) && Fs.Identity(local)==u.Key)continue;
                        if(Fs.Exists(local) || !Fs.Exists(live) || Fs.Identity(live)!=u.Key){
                            issues.Add(p.Title+"  "+live);continue;
                        }
                        Fs.Tree(live);
                        if(!targets.Add(live)){issues.Add(p.Title+"  "+live);continue;}
                        op.Steps.Add(new Step{PackId=p.Id,Relative=u.Relative,Enable=false,Key=u.Key});
                    }catch(Exception ex){issues.Add(p.Title+"  "+ex.Message);}
                }
            }
            if(op.Steps.Count>0)ApplyJournal(op);
            foreach(var entry in issues)Log("需手动检查    "+entry);
            var result="已将 "+op.Steps.Count+" 个可确认归属的文件或文件夹移回库中。存档保持不变。";
            if(issues.Count>0)result+="\n\n有 "+issues.Count+" 项无法确认，已跳过。部分模组仍可能加载，请检查 history.log。\n"+String.Join("\n",issues.Take(4));
            return result;
        }
        private void ApplyJournal(Journal op)
        {
            Ready();Fs.Write(Pending,op);
            try{
                int n=0;
                foreach(var step in op.Steps){
                    Apply(step,false);
                    n++;
#if TEST
                    if(n==FailAt)throw new IOException("模拟中断");
#endif
                }
                File.Delete(Pending);Log(op.Label);
            } catch(Exception failure){
                try{Recover();}
                catch(Exception repair){throw new IOException("操作中断，回退尚未完成。请勿启动游戏。\n"+failure.Message+"\n"+repair.Message);}
                throw new IOException("操作失败，已回到操作前的状态。\n"+failure.Message);
            }
        }
#if TEST
        public int FailAt=-1;
#endif
        string Original(Pack p,Unit u){
            return Fs.Safe(Home,@"AdoptBackup\"+Fs.GuidName(p.Id)+"\\"+u.Relative);
        }
        void MoveOriginal(Pack p,Unit u,string key,bool restore){
            string live=Target(u),backup=Original(p,u);
            string from=restore?backup:live,to=restore?live:backup;
            Fs.Guard(to);Fs.Tree(from);
            Fs.Check(!Fs.Exists(to) && Fs.Identity(from)==key && Directory.Exists(from)==u.Folder,"接管前的文件发生变化："+u.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            Fs.Guard(to);
            if(u.Folder)Directory.Move(from,to);else File.Move(from,to);
        }
        private void Apply(Step step,bool rollback)
        {
            var p=Get(step.PackId);
            var u=p.Parts.Single(x=>x.Relative==step.Relative && x.Key==step.Key);
            if(step.ReturnOriginal){
                Fs.Check(!step.Enable&&Fs.Identity(Stored(p,u))==u.Key,"停用记录变化。");
                if(rollback&&Fs.Exists(Original(p,u)))return;
                MoveOriginal(p,u,step.OriginalKey,!rollback);return;
            }
            if(step.OriginalKey!=null){
                Fs.Check(step.Enable,"接管记录异常。");
                if(!rollback)MoveOriginal(p,u,step.OriginalKey,false);
                else{
                    if(!Fs.Exists(Stored(p,u)))Apply(new Step{PackId=p.Id,Relative=u.Relative,Key=u.Key,Enable=true},true);
                    if(Fs.Exists(Original(p,u)))MoveOriginal(p,u,step.OriginalKey,true);
                    return;
                }
            }
            bool deploying=step.Enable!=rollback;
            string from=deploying?Stored(p,u):Target(u),to=deploying?Target(u):Stored(p,u);
            Fs.Guard(from); Fs.Guard(to);
            if(rollback && Fs.Exists(to) && Fs.Identity(to)==step.Key)return;
            Fs.Check(!Fs.Exists(to),"已有同名项目，不能覆盖："+to);
            Fs.Check(Fs.Exists(from) && Fs.Identity(from)==step.Key,"文件标识已变化："+from);
            Fs.Check(Directory.Exists(from)==u.Folder,"文件类型不符："+from);
            var parent=Path.GetDirectoryName(to);
            if(!Directory.Exists(parent)){Fs.Guard(parent);Directory.CreateDirectory(parent);}
            Fs.Guard(to);
            if(u.Folder)Directory.Move(from,to);else File.Move(from,to);
            Fs.Check(Fs.Identity(to)==step.Key,"移动后未能确认文件身份，请检查 "+to);
        }
        public void Recover()
        {
            Idle();
            var op=Fs.Read<Journal>(Pending);
            Fs.Check(op.Steps.Count>0,"中断记录无效");
            // Validate the entire rollback before moving the first file.
            var targets=new HashSet<string>(Fs.CI);
            foreach(var step in op.Steps){
                var p=Get(step.PackId);
                var part=p.Parts.Single(x=>x.Relative==step.Relative && x.Key==step.Key);
                var live=Target(part);var local=Stored(p,part);
                Fs.Guard(live);Fs.Guard(local);
                Fs.Check(targets.Add(live),"中断记录重复，已暂停回退。");
                if(step.ReturnOriginal){
                    string path=Original(p,part);Fs.Guard(path);
                    Fs.Check(!step.Enable&&Fs.Identity(local)==step.Key&&Fs.Exists(path)!=Fs.Exists(live)&&
                        Fs.Identity(Fs.Exists(path)?path:live)==step.OriginalKey,"恢复原件的回退检查失败。");
                    continue;
                }
                if(step.OriginalKey!=null){
                    string backup=Original(p,part);Fs.Guard(backup);
                    bool saved=Fs.Exists(backup),stored=Fs.Exists(local);
                    Fs.Check(step.Enable && (saved || stored) && Fs.Identity(saved?backup:live)==step.OriginalKey &&
                        Fs.Identity(stored?local:live)==step.Key && (!saved || !stored || !Fs.Exists(live)),
                        "接管回退检查失败："+part.Name);
                    if(saved)Fs.Tree(backup);
                    if(!stored)Fs.Tree(live);
                    continue;
                }
                string dest=step.Enable?local:live,source=step.Enable?live:local;
                if(Fs.Exists(dest) && Fs.Identity(dest)==step.Key)continue;
                Fs.Check(!Fs.Exists(dest) && Fs.Exists(source) && Fs.Identity(source)==step.Key,"回退前检查失败，请核对同名文件或缺失项目："+part.Name);
                Fs.Tree(source);
            }
            foreach(var s in op.Steps.AsEnumerable().Reverse()) Apply(s,true);
            File.Delete(Pending);Log("已回退中断操作    "+op.Label);
        }
    }
}
