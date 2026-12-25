using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Dialog=Microsoft.Win32.OpenFileDialog;
using Forms=System.Windows.Forms;

namespace Harbor
{
    partial class App
    {
        Window w;
        Engine e;
        int page,filter;
        bool busy,verified,starting,preview,editing,previouslyRunning;
        Studio studio;
        bool EditorBusy {get{return studio!=null && studio.Working;}}
        int DraftCount {get{return studio==null?0:studio.PendingCount;}}
        void SyncModes(){
            bool idle=!busy && !EditorBusy && !starting;
            B("ModMode").IsEnabled=B("Workshop").IsEnabled=idle;
            Show("DraftDot",DraftCount>0);
            B("Workshop").ToolTip=DraftCount==0?"修改规则、角色和仓库  ·  Ctrl+2":"有 "+DraftCount+" 项待应用，点击继续编辑";
        }
        void SwitchMode(bool editor){
            if(busy||EditorBusy||starting||editor==editing)return;
            if(editor && studio==null){
                var module=new Studio();
                var host=Find<Grid>("EditorPanel");var nav=Find<StackPanel>("StudioNav");
                host.Children.Clear();nav.Children.Clear();
                module.Attach(w,e,host,nav,preview,OpenSaves,SyncModes);
                studio=module;
            }
            editing=editor;
            Show("ManagerMenu",!editing);Show("ManagerFooter",!editing);Show("ManagerPanel",!editing);
            Show("EditorMenu",editing);Show("EditorPanel",editing);
            B("ModMode").Background=Color(editing?"Transparent":"#29483D");
            B("ModMode").Foreground=Color(editing?"#ADBCC0":"#9AE7C9");
            B("Workshop").Background=Color(editing?"#483923":"Transparent");
            B("Workshop").Foreground=Color(editing?"#FFD48B":"#ADBCC0");
            B("ModMode").FontWeight=editing?FontWeights.Normal:FontWeights.Bold;
            B("Workshop").FontWeight=editing?FontWeights.Bold:FontWeights.Normal;
            Keyboard.ClearFocus();SyncModes();
            if(editor)studio.Activate();else Reload();
        }
        void OpenSaves(string name){
            SwitchMode(false);Page(2);Reload();
            if(!String.IsNullOrWhiteSpace(name)){
                var option=C("Profiles").Items.OfType<PlayerFile>().FirstOrDefault(x=>Fs.CI.Equals(x.File,name));
                if(option!=null)C("Profiles").SelectedItem=option;
            }
        }
        List<Row> rows=new List<Row>(),archives=new List<Row>();
        readonly Dictionary<Row,CheckBox> choices=new Dictionary<Row,CheckBox>();
        List<Row> outside=new List<Row>();
        List<SavePoint> points=new List<SavePoint>();
        class PlayerFile {
            public string File {get;set;}
            public string Display {get;set;}
            public override string ToString(){return Display;}
        }
        string PlayerName(string file){
            try{
                string path=Fs.Safe(e.ProfileDir,file);Fs.Guard(path);
                if(!File.Exists(path))return "仅有备份  ·  "+file;
                var root=Fs.Read<Dictionary<string,object>>(path);
                var c=(Dictionary<string,object>)root["characters"];
                var p=(Dictionary<string,object>)c["pmc"];
                var info=(Dictionary<string,object>)p["Info"];
                return info["Nickname"]+"   ·   Lv."+info["Level"]+"   ·   "+file;
            }catch{return file;}
        }
        string PlayerId(){var player=C("Profiles").SelectedItem as PlayerFile;return player==null?null:player.File;}
        DispatcherTimer timer;
        string home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        T Find<T>(string name) where T : FrameworkElement {return (T)w.FindName(name);}
        Button B(string name){return Find<Button>(name);}
        TextBlock T(string name){return Find<TextBlock>(name);}
        ComboBox C(string name){return Find<ComboBox>(name);}
        void Show(string name,bool yes){Find<FrameworkElement>(name).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
        static Brush Color(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
        void Alert(string message){
#if INTEGRATED
            throw new InvalidOperationException(message);
#else
            MessageBox.Show(w,message,"SPT 模组管理器",MessageBoxButton.OK,MessageBoxImage.Warning);
#endif
        }
        bool Confirm(string message,string title){return MessageBox.Show(w,message,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
        void Info(string msg,bool warning=false)
        {
            Show("Notice",!String.IsNullOrEmpty(msg));
            T("Message").Text=msg;
            T("Message").Foreground=Color(warning?"#F4CE8C":"#99E7C7");
            Find<Border>("Notice").Background=Color(warning?"#372F21":"#1B382F");
        }
        static string Error(Exception ex){return ex.GetBaseException().Message;}
        void Try(Action action){try{action();}catch(Exception ex){Alert(Error(ex));}}
        void Click(string name,Action action){B(name).Click+=(s,a)=>{if(!busy)Try(action);};}
        void Explore(string path){Fs.Guard(path);Process.Start(new ProcessStartInfo("explorer.exe","\""+path+"\""){UseShellExecute=true});}

        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--idle"){
                try{
                    var game=Install.Open(AppDomain.CurrentDomain.BaseDirectory,true);
                    game.Idle();return 0;
                }catch{return 1;}
            }
            bool check=args.Length==1 && args[0]=="--check";
            try{
                bool owner;
                using(var mutex=new Mutex(true,@"Local\SPTLocalManager-48982",out owner)){
                    if(!owner){if(!check)MessageBox.Show("管理器已经打开。");return 2;}
                    var app=new Application();
                    var ui=new App();ui.preview=check;
                    if(check)Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"checks"));
                    ui.Init();
                    if(check){ui.Verify();return 0;}
                    app.DispatcherUnhandledException+=(s,a)=>{a.Handled=true;ui.Alert(Error(a.Exception));};
                    app.Run(ui.w);
                    GC.KeepAlive(mutex);
                }
                return 0;
            }catch(OperationCanceledException){return 0;}catch(Exception ex){
                if(check)File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"checks\error.txt"),ex.ToString());
                else MessageBox.Show(Error(ex),"SPT 模组管理器",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
        void Init()
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))w=(Window)XamlReader.Load(stream);
            w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width-12);
            w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height-8);
            if(w.Width<w.MinWidth || w.Height<w.MinHeight){w.MinWidth=800;w.MinHeight=465;w.WindowState=WindowState.Maximized;}
#if SMOKE
            e=new Engine(home,Path.Combine(Path.GetDirectoryName(home),"fake-game"));
#else
            e=Install.Open(home,preview);
#endif
            for(int i=0;i<4;i++){
                int n=i;Click("Nav"+n,()=>{filter=0;Find<TextBox>("Search").Clear();Page(n);Reload();});
                Click("Filter"+n,()=>{filter=n;Render();});
            }
            Click("Filter4",()=>{filter=4;Render();});
            T("GamePath").Text=e.Game;B("OpenGame").ToolTip=e.Game;
            Click("Workshop",()=>SwitchMode(true));
            Click("ModMode",()=>SwitchMode(false));
            Click("OpenGame",()=>Explore(e.Game));Click("ShowData",()=>Explore(home));
            Click("Dismiss",()=>Show("Notice",false));
            Click("AutoBackup",ToggleAuto);
            Click("Compare",()=>{
                var point=(SavePoint)C("Points").SelectedItem;
                Fs.Check(point!=null,"请选择还原点。");
                string message="";
                Work("正在核对角色数据",()=>{message=e.ComparePoint(point);},"",()=>message);
            });
            Click("Prune",()=>{
                int n=e.CleanAutomatic(false);
                if(n==0){Info("没有可清理的自动备份。每个角色保留最近 10 个。");return;}
                if(Confirm("永久删除 "+n+" 个旧自动备份？每个角色保留最新 10 个自动备份，不处理手动及修改前的备份。","清理备份"))
                    Work("正在清理",()=>e.CleanAutomatic(true),"已清理旧自动备份。");
            });
            Click("Sets",Sets);Click("Diagnose",Diagnose);
            Click("Refresh",Reload);
            Click("SelectVisible",()=>SelectVisible(true));
            Click("ClearSelected",()=>SelectVisible(false));
            Click("BatchAdopt",()=>Adopt(SelectedRows().Where(r=>r.Manual).ToArray()));
            Click("BatchOn",()=>BatchToggle(true));
            Click("BatchOff",()=>BatchToggle(false));
            Click("Import",Pick);Click("Pick",Pick);
            Click("Folder",PickDir);
            Click("Reset",AllOff);Click("Recover",Recover);
            C("Profiles").SelectionChanged+=(s,a)=>UpdatePoints();
            C("Points").SelectionChanged+=(s,a)=>B("Restore").IsEnabled=C("Points").SelectedItem!=null;
            Click("Backup",Backup);Click("Restore",Restore);
            Click("Server",()=>Launch(1));Click("Launcher",()=>Launch(2));Click("Play",()=>Launch(3));
            Find<TextBox>("Search").TextChanged+=(s,a)=>Render();
            w.PreviewKeyDown+=(s,a)=>{
                if(busy || EditorBusy)return;
                if(a.Key==Key.F5){if(editing)Try(studio.RefreshData);else Try(Reload);a.Handled=true;}
                if(Keyboard.Modifiers==ModifierKeys.Control && (a.Key==Key.D1||a.Key==Key.D2)){
                    Try(()=>SwitchMode(a.Key==Key.D2));a.Handled=true;
                }
            };
            w.PreviewDragOver+=(s,a)=>{if(editing&&a.Data.GetDataPresent("Workshop.Tile"))return;a.Effects=(!busy && !editing && page==0 && a.Data.GetDataPresent(DataFormats.FileDrop))?DragDropEffects.Copy:DragDropEffects.None;a.Handled=true;};
            w.Drop+=(s,a)=>{
                if(!busy && !editing && page==0 && a.Data.GetDataPresent(DataFormats.FileDrop))Import((string[])a.Data.GetData(DataFormats.FileDrop));a.Handled=true;
            };
            w.Closing+=(s,a)=>{if(busy || (!preview && studio!=null && !studio.CanClose())){a.Cancel=true;return;}starting=false;if(timer!=null)timer.Stop();};
            Page(0);editing=true;SwitchMode(false);
            if(!preview){
                timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
                string config=Path.Combine(home,"auto-backup.json");
                if(File.Exists(config))try{automatic=Fs.Read<bool>(config);}catch(Exception ex){e.Log(ex.Message);}
                timer.Tick+=(s,a)=>{if(!busy){Status();Try(Periodic);}};timer.Start();
            }
        }
        void Page(int index)
        {
            page=index;
            for(int i=0;i<4;i++)Select(B("Nav"+i),i==page);
            Show("Imports",page==0); Show("ShowData",page>=2);
            Show("Filter4",page==0);
            if(page!=0 && filter==4)filter=0;
            Show("LibraryPanel",page<2);Show("RecoveryPanel",page==2);Show("LogPanel",page==3);
            T("TitleText").Text=new[]{"模组库","已归档","还原与存档","操作记录"}[page];
            Show("Notice",false);
        }
        void Select(Button b,bool yes)
        {
            b.Background=Color(yes?"#223C34":"Transparent");
            b.Foreground=Color(yes?"#90E6C2":"#AFBDC1");
            b.FontWeight=yes?FontWeights.Bold:FontWeights.Normal;
        }
        static IEnumerable<string> SafeFiles(string root){
            Fs.Guard(root);
            if(File.Exists(root)){yield return root;yield break;}
            if(!Directory.Exists(root))yield break;
            foreach(var entry in Directory.EnumerateFileSystemEntries(root))
                foreach(var child in SafeFiles(entry))yield return child;
        }
        static string[] LogHints(string file){
            Fs.Guard(file);
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                stream.Position=Math.Max(0,stream.Length-524288);
                using(var reader=new StreamReader(stream)){
                    var lines=reader.ReadToEnd().Split('\n');
                    return lines.Where(line=>System.Text.RegularExpressions.Regex.IsMatch(line,
                        @"error|exception|failed|no assemblies|not found|missing|incompatible|依赖|异常|失败|错误",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Reverse().Take(25).Select(line=>line.Substring(0,Math.Min(320,line.Length)).Trim()).ToArray();
                }
            }
        }
        string Diagnostics(){
            e.Validate();
            var managed=e.Scan();var all=managed.Concat(e.External(managed)).ToList();
            var paths=new Dictionary<string,List<string>>(Fs.CI);
            var libs=new HashSet<string>(Fs.CI);
            var versions=new Dictionary<string,List<string>>(Fs.CI);
            var needs=new List<Tuple<string,string>>();
            var report=new List<string>();
            foreach(var r in all){
                string label=r.P.Title+" · "+(r.Manual?"手动":r.State);
                if(r.Problem!=null)report.Add(label+"   "+r.Problem);
                if(r.Blocked)continue;
                foreach(var u in r.P.Parts){
                    string path=r.Manual||r.Active?e.Target(u):e.Stored(r.P,u);
                    var files=SafeFiles(path).Take(15001).ToList();
                    if(files.Count>15000)report.Add(label+"   文件过多，仅检查前 15001 个");
                    foreach(var f in files){
                        string dest=u.Relative+f.Substring(path.Length);
                        if(!paths.ContainsKey(dest))paths[dest]=new List<string>();
                        paths[dest].Add(label);
                        if(f.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)){
                            if(r.Active||r.Manual)libs.Add(Path.GetFileNameWithoutExtension(f));
                            var v=FileVersionInfo.GetVersionInfo(f).FileVersion;
                            if(!String.IsNullOrEmpty(v)){
                                var name=Path.GetFileName(f);
                                if(!versions.ContainsKey(name))versions[name]=new List<string>();
                                versions[name].Add(v);
                            }
                            if(!String.IsNullOrEmpty(v))report.Add(label+"   "+Path.GetFileName(f)+"   "+v);
                        }
                        if(!f.EndsWith(".deps.json",StringComparison.OrdinalIgnoreCase))continue;
                        try{
                            var doc=Fs.Read<Dictionary<string,object>>(f);
                            var entries=(Dictionary<string,object>)doc["libraries"];
                            foreach(var key in entries.Keys){
                                string name=key.Split('/')[0];
                                if(name.StartsWith("System.")||name.StartsWith("Microsoft.")||name.StartsWith("SPT."))continue;
                                needs.Add(Tuple.Create(label,name));
                            }
                        }catch(Exception ex){report.Add(label+"   依赖清单不可读 "+ex.Message);}
                    }
                }
            }
            var output=new List<string>{"目标文件重叠（含已停用模组）"};
            foreach(var pair in paths.Where(x=>x.Value.Count>1).Take(200)){
                output.Add(pair.Key+"   "+String.Join(" / ",pair.Value));
            }
            if(output.Count==1)output.Add("未发现相同目标文件。");
            output.Add("\r\n依赖提示 · 仅比对 .deps.json 与已启用 DLL 文件名，内置或共享程序集可能误报");
            var missing=needs.Where(x=>!libs.Contains(x.Item2)).Distinct().Take(150).ToArray();
            if(missing.Length==0)output.Add("未识别到待核对项。没有清单的模组需要另行核对。");
            foreach(var pair in missing)output.Add(pair.Item1+"   请核对 "+pair.Item2);
            output.Add("\r\n近期日志 · 最新文件末尾 512 KB，可能含历史报错");
            foreach(var root in new[]{Path.Combine(e.Runtime,"user","logs"),Path.Combine(e.Runtime,"logs"),Path.Combine(e.Game,"BepInEx","LogOutput.log")}){
                var latest=SafeFiles(root).Where(x=>x.EndsWith(".log",StringComparison.OrdinalIgnoreCase)||x.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if(latest==null)continue;
                output.Add(latest);
                var hints=LogHints(latest);
                output.AddRange(hints.Length==0?new[]{"没有匹配的错误行。"}:hints);
            }
            output.Add("\r\n同名 DLL 的本地版本差异");
            foreach(var entry in versions.Where(x=>x.Value.Distinct().Count()>1))
                output.Add(entry.Key+"   "+String.Join(" / ",entry.Value.Distinct()));
            output.Add("\r\n本地文件版本与状态");
            output.AddRange(report.Take(400));
            return String.Join("\r\n",output);
        }
        async void Diagnose(){
            Busy(true,"正在比对安装路径、依赖和本地日志");
            string detail;
            try{detail=await Task.Run(()=>Diagnostics());}
            catch(Exception ex){Alert(Error(ex));return;}
            finally{Busy(false);}
            var box=new TextBox{Text=detail,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Color("#141D20"),Foreground=Color("#EAF1F1"),Padding=new Thickness(18),FontSize=14};
            new Window{Owner=w,Title="模组诊断 · 只读",Width=Math.Min(w.ActualWidth,850),Height=Math.Min(w.ActualHeight,620),Content=box,WindowStartupLocation=WindowStartupLocation.CenterOwner}.ShowDialog();
        }
        void Sets(){
            var folder=Path.Combine(home,"ModSets");Fs.Guard(folder);Directory.CreateDirectory(folder);
            var box=new StackPanel{Margin=new Thickness(18)};
            var pop=new Window{Title="模组方案",Owner=w,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=480,SizeToContent=SizeToContent.Height,Content=box};
            var names=new ComboBox{ItemsSource=Directory.GetFiles(folder,"*.json").Select(x=>Path.GetFileNameWithoutExtension(x)).ToArray(),IsEditable=true,Height=30};
            box.Children.Add(new TextBlock{Text="输入新名称，或选择已有方案。仅记录受管模组的启用状态。",Margin=new Thickness(0,0,0,12)});
            box.Children.Add(names);
            Func<string> file=()=>{string name=names.Text.Trim();Fs.Check(name.Length>0&&name.Length<=60,"请输入 1 至 60 字的名称。");Fs.Name(name);return Fs.Safe(folder,name+".json");};
            var save=new Button{Content="保存当前方案",Margin=new Thickness(0,12,0,6),Height=34};
            save.Click+=(s,a)=>Try(()=>{
                string path=file();if(File.Exists(path)&&!Confirm("覆盖已有方案？","保存方案"))return;
                var list=e.Scan();Fs.Check(list.All(x=>!x.Blocked),"存在异常记录。");
                Fs.AtomicRecord(path,list.ToDictionary(x=>x.P.Id,x=>x.Active));pop.Close();Info("已保存模组方案。");
            });
            var apply=new Button{Content="预览并应用",Height=34};
            apply.Click+=(s,a)=>Try(()=>{
                var states=Fs.Read<Dictionary<string,bool>>(file());
                var list=e.Scan();Fs.Check(states.Count==list.Count&&list.All(x=>states.ContainsKey(x.P.Id)),"方案与模组库不匹配。");
                var delta=list.Where(x=>x.Active!=states[x.P.Id]).Select(x=>(x.Active?"停用  ":"启用  ")+x.P.Title).ToList();
                Fs.Check(delta.Count>0,"已经是该方案。");
                if(!Confirm("共 "+delta.Count+" 项，显示前 15 项。\n"+String.Join("\n",delta.Take(15))+"\n停用空间扩展前请先清空扩展区域。","应用方案"))return;
                pop.Close();Work("应用方案",()=>e.ApplySet(states),"已应用方案。",null,true);
            });
            box.Children.Add(save);box.Children.Add(apply);pop.ShowDialog();
        }
        void Reload()
        {
            verified=false;
            try{
                e.Validate();
                rows=e.Scan();
                outside=e.External(rows);
                if(page==1){
                    archives=e.Archived();
                }
                if(page==2)LoadSaves();
                if(page==3){
                    Fs.Guard(e.LogFile);
                    Find<TextBox>("Logs").Text=File.Exists(e.LogFile)?String.Join("\r\n\r\n",File.ReadLines(e.LogFile).Reverse().Take(250)):
                        "暂无操作记录。导入、启停、存档和启动操作都会显示在这里。";
                }
                verified=true;
                Show("Notice",false);
                if(e.Interrupted)Info("有未完成的移动，请进入「还原与存档」回退中断操作。",true);
                else if(e.TunerInterrupted)Info("工坊写入曾中断。请切换到「修改器 → 历史与还原」恢复，再启动游戏。",true);
                else if(rows.Any(r=>r.Blocked))Info("模组记录异常，启动已暂停。请先到「还原与存档」点「全部停用」，再核对异常记录。",true);
                else if(outside.Any(r=>r.Problem!=null) && page==0)Info("部分手动安装的模组需要检查。请在「手动安装」中查看详情。",true);
                Render();
            }catch(Exception ex){Info("检查失败，已暂停操作。"+Error(ex),true);if(preview)throw;}
            Status();
        }
        void Status()
        {
            var running=e.Running();
            if(previouslyRunning && running.Length==0 && studio!=null)studio.Invalidate();
            previouslyRunning=running.Length!=0;
            SyncModes();
            bool server=running.Split('、').Contains("Server"),launcher=running.Contains("Launcher"),game=running.Contains("Tarkov");
            bool idle=running.Length==0;bool ready=verified && !e.Interrupted && !e.TunerInterrupted;bool safe=ready && !rows.Any(r=>r.Blocked);
            B("Play").IsEnabled=B("Server").IsEnabled=safe && idle && !starting;
            B("Launcher").IsEnabled=safe && !launcher && !game && !starting && server;
            B("Folder").IsEnabled=B("Import").IsEnabled=B("Pick").IsEnabled=ready && idle && !starting;
            string label=!safe?"需要检查":starting?"正在等待服务端就绪":game?"游戏运行中":launcher?"启动器已打开":server?"服务端运行中":idle?"可以启动":"检测到运行中的程序";
            string note=!safe?"请检查上方提示":starting?"就绪后会自动打开启动器":!idle?"启停模组前请先退出相关程序":
                "受管启用 "+rows.Count(r=>r.Active)+" 个"+(outside.Count==0?"":"    ·    手动安装 "+outside.Count+" 个");
            if(DraftCount>0 && safe && idle && !starting)note="修改器有 "+DraftCount+" 项草稿，启动仅加载已写入的设置。";
            T("Status").Text=label;T("StatusNote").Text=note;
            Find<System.Windows.Shapes.Ellipse>("Dot").Fill=Color(safe?"#8BE2BD":"#F3C985");
        }
        void Subtitle()
        {
            T("Subtitle").Text=new[]{"受管启用 "+rows.Count(r=>r.Active)+" 个   /   手动安装 "+outside.Count+" 个   /   共 "+(rows.Count+outside.Count)+" 个",
                "归档的模组不会加载，随时可以移回库中。","模组和角色进度可以分开还原。","按时间倒序显示最近 250 条本地记录。"}[page];
        }
        void Render(){
            Subtitle();
            choices.Clear();
            if(page>=2)return;
            string query=Find<TextBox>("Search").Text.Trim();
            Show("Hint",query.Length==0);
            for(int i=0;i<5;i++)Select(B("Filter"+i),i==filter);
            var list=Find<StackPanel>("Rows"); list.Children.Clear();
            string cat=new[]{"全部","服务端","客户端","双端","手动安装"}[filter];
            var all=page==0?rows.Concat(outside).ToList():archives;
            foreach(var row in all.Where(x=>(filter==0 || (filter==4?x.Manual:x.P.Category==cat)) &&
                x.P.Title.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))list.Children.Add(Item(row));
            UpdateSelection();
            UpdateEmpty(list,all.Count==0);
            Find<ScrollViewer>("ListScroll").ScrollToTop();
        }
        void UpdateEmpty(StackPanel list,bool clear){
            Show("ListScroll",list.Children.Count!=0);Show("Empty",list.Children.Count==0);
            bool noManual=filter==4 && outside.Count==0;
            T("EmptyTitle").Text=noManual?"没有未接管的模组":clear?(page==0?"拖入你的第一个模组":"这里还没有归档模组"):"没有匹配的模组";
            T("EmptyNote").Text=noManual?@"检查 SPT_Runtime\user\mods 和 BepInEx\plugins 后按 F5 刷新。":clear?(page==0?"支持 ZIP、RAR、7z、文件夹和 DLL。导入后默认停用，启用时才写入游戏目录。":"停用后可将模组移到这里，随时可以取回。"):"试试其他关键词，或切换到「全部」。";
            Show("Pick",page==0 && clear && !noManual);
        }
        Button ActionButton(string text,string style,Action fn)
        {
            var b=new Button{Content=text,Margin=new Thickness(8,0,0,0),Height=34,FontSize=13};
            if(style!=null)b.Style=(Style)w.FindResource(style);
            b.Click+=(s,a)=>{if(!busy)Try(fn);};DockPanel.SetDock(b,Dock.Right);return b;
        }
        Border Item(Row row,bool selected=false)
        {
            Pack p=row.P;
            var d=new DockPanel();var box=new Border{Tag=row,Style=(Style)w.FindResource("Card"),Child=d,Padding=new Thickness(16,13,14,13),Margin=new Thickness(0,0,6,9)};
            if(row.Manual){
                if(row.Problem==null)d.Children.Add(ActionButton("接管","Primary",()=>Adopt(row)));
            }else if(row.Blocked){
                if(page==0)d.Children.Add(ActionButton("隔离记录","Quiet",()=>{
                    if(Confirm("将异常记录和仍在库内的文件移到工具的 Quarantine 目录。不会移动或删除游戏内的文件，未识别的模组仍可能加载。请先用「全部停用」撤回可识别的部分。\n\n确认隔离这条记录吗？","隔离异常记录"))
                        Work("正在隔离记录",()=>e.Isolate(p.Id),"已隔离异常记录，请检查「还原与存档」列出的未接管项目。");
                }));
            }else if(page==1)d.Children.Add(ActionButton("移回模组库",null,()=>Work("移回模组库",()=>e.Retire(p.Id,false),"已移回模组库，仍为停用状态。")));
            else{
                if(!row.Active&&!row.Blocked&&row.Problem==null&&e.HasOriginal(p))
                    d.Children.Add(ActionButton("恢复原件","Quiet",()=>{
                        if(Confirm("恢复接管前的安装并归档当前模组？包内新增文件仍保存在归档中。","恢复原件"))
                            Work("恢复原安装",()=>e.RestoreOriginal(p.Id),"原安装已恢复。",null,true);
                    }));
                if(!row.Active && !row.Blocked)d.Children.Add(ActionButton("归档","Quiet",()=>Work("正在归档",()=>e.Retire(p.Id,true),"已归档，可在「已归档」中移回。")));
                var action=ActionButton(row.Active?"停用":"启用",row.Active?null:"Primary",()=>Toggle(row));action.IsEnabled=!row.Blocked && row.Problem==null;
                d.Children.Add(action);
            }
            d.Children.Add(ActionButton("详情","Quiet",()=>Details(row)));
            if(page==0 && !row.Blocked && row.Problem==null){
                var check=new CheckBox{IsChecked=selected,VerticalAlignment=VerticalAlignment.Center,
                    Margin=new Thickness(0,0,14,0),ToolTip="选择「"+p.Title+"」"};
                System.Windows.Automation.AutomationProperties.SetName(check,"选择 "+p.Title);
                check.Click+=(sender,args)=>UpdateSelection();
                choices[row]=check;DockPanel.SetDock(check,Dock.Left);d.Children.Add(check);
            }
            var mark=new Border{Background=Color(p.Category=="客户端"?"#253744":p.Category=="服务端"?"#233D34":"#393348"),
                CornerRadius=new CornerRadius(6),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center,Width=62,
                Child=new TextBlock{Text=p.Category,FontSize=13,TextAlignment=TextAlignment.Center,Foreground=Color(p.Category=="客户端"?"#A7D4F0":p.Category=="服务端"?"#8BE2BD":"#D8C4F8")}};
            DockPanel.SetDock(mark,Dock.Left);d.Children.Add(mark);
            var desc=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            desc.Children.Add(new TextBlock{Text=p.Title,ToolTip=p.Title,FontSize=15,FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis});
            var line=new TextBlock{FontSize=12,Foreground=Color("#9FADB3"),Margin=new Thickness(0,6,0,0),TextTrimming=TextTrimming.CharacterEllipsis};
            string state=row.Manual?(row.Problem==null?"手动安装 · 未接管":"手动安装 · 需检查"):row.Blocked?"需检查":page==1?"已归档":row.State;
            line.Inlines.Add(new System.Windows.Documents.Run(state){Foreground=Color(row.Problem!=null?"#F4CE8C":row.Manual?"#A7D4F0":row.Active?"#8BE2BD":"#A4B6BC")});
            line.Inlines.Add("     ·     "+p.Count+" 个文件     ·     "+Engine.Bytes(p.Size));desc.Children.Add(line);
            d.Children.Add(desc);return box;
        }
        string Locations(Pack p){return String.Join("\n",p.Parts.Take(12).Select(u=>"  "+Engine.Areas[u.Area]+"\\"+u.Name))+(p.Parts.Count>12?"\n  … 共 "+p.Parts.Count+" 个位置":"");}
        void Details(Row row)
        {
            var p=row.P;MessageBox.Show(w,p.Title+"\n"+p.Category+"    /    "+p.Count+" 个文件    /    "+Engine.Bytes(p.Size)+
                (row.Manual?"\n手动安装，未接管。是否成功加载以游戏日志为准。":"\n登记于 "+p.Added)+
                "\n\n加载位置\n"+Locations(p)+(row.Problem==null?"":"\n\n"+row.Problem)+"\n\n"+(row.Manual?e.Game:Path.Combine(page==1?e.Archive:e.Library,p.Id)),
                "模组详情",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        async void Adopt(params Row[] targets)
        {
            if(busy || targets.Length==0)return;
            try{
                e.Ready();
                var picker=new Dialog{Title="选择所选模组的原压缩包",Multiselect=targets.Length>1,
                    Filter="原模组压缩包 (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z"};
                if(picker.ShowDialog(w)!=true)return;
                string summary=String.Join("\n",targets.Take(8).Select(r=>Locations(r.P)));
                if(!Confirm("从 "+picker.FileNames.Length+" 个压缩包重新安装并接管 "+targets.Length+" 个手动项目？\n\n"+
                    summary+(targets.Length>8?"\n…":"")+"\n\n将直接替换匹配的文件及包内同名配置，原件备份到 AdoptBackup。包内新增项目将一起安装并启用。请确认压缩包来源可信。","从原压缩包接管"))return;
                Busy(true,"正在核对压缩包并备份原文件");
                try{await ApplyAdoptions(targets,picker.FileNames);}
                finally{Busy(false);Status();}
            }catch(Exception ex){Alert(Error(ex));}
        }
        async Task ApplyAdoptions(Row[] targets,string[] archives){
            var scroll=Find<ScrollViewer>("ListScroll");
            double offset=scroll.VerticalOffset;
            var completed=await Task.Run(()=>e.AdoptBatch(targets,archives));
            var shown=new HashSet<Pack>();
            var list=Find<StackPanel>("Rows");
            var cards=list.Children.OfType<Border>().ToDictionary(b=>(Row)b.Tag);
            foreach(var pair in completed){
                var row=pair.Key;
                outside.Remove(row);choices.Remove(row);
                row.P=pair.Value;row.Manual=false;row.Active=true;
                bool first=shown.Add(row.P);
                if(first)rows.Add(row);
                Border card;if(!cards.TryGetValue(row,out card))continue;
                string query=Find<TextBox>("Search").Text.Trim();
                if(!first || filter==4 || (filter!=0 && row.P.Category!=new[]{"全部","服务端","客户端","双端"}[filter])
                    || row.P.Title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)list.Children.Remove(card);
                else ReplaceCard(card,row,false);
            }
            Subtitle();UpdateSelection();UpdateEmpty(list,rows.Count+outside.Count==0);
            scroll.ScrollToVerticalOffset(offset);
            Info("已从压缩包接管并启用 "+shown.Count+" 个模组。原文件已备份到 AdoptBackup。");
        }
        void ReplaceCard(Border card,Row row,bool selected){
            var updated=Item(row,selected);
            var content=updated.Child;updated.Child=null;card.Child=content;
        }
        void Busy(bool yes,string caption="",bool overlay=true)
        {
            busy=yes;Show("Busy",yes && overlay);T("BusyCaption").Text=caption;
            foreach(UIElement c in Find<Grid>("Screen").Children)if(c!=Find<Border>("Busy"))c.IsEnabled=!yes;
        }
        async void Work(string caption,Action task,string result,Func<string> report=null,bool changedProfile=false)
        {
            if(busy)return;Busy(true,caption);
            Exception failure=null;
            try{await Task.Run(task);}catch(Exception ex){failure=ex;}
            finally{Busy(false);}
            if(failure==null && changedProfile && studio!=null)studio.Invalidate();
            Reload();
            if(failure!=null)Alert(failure.Message);
            else if(report!=null)Alert(report());
            else if(verified && !e.Interrupted && !rows.Any(r=>r.Blocked))Info(result);
        }
        void Toggle(Row r)
        {
            var p=r.P;
            if(!r.Active && !Confirm("启用「"+p.Title+"」后，SPT 会在下次启动时加载它。\n\n"+Locations(p)+
             "\n\n请仅启用来源可信、适配 SPT 5.0 的模组。模组可以改动存档和其他文件，建议先在「还原与存档」手动备份角色。\n\n确认启用？","启用模组"))return;
            ChangeRows(new[]{r},!r.Active);
        }
        void SelectVisible(bool value){
            foreach(var c in choices.Values)c.IsChecked=value;
            UpdateSelection();
        }
        Row[] SelectedRows(){
            return choices.Where(pair=>pair.Value.IsChecked==true).Select(pair=>pair.Key).ToArray();
        }
        void UpdateSelection(){
            var selected=SelectedRows();
            Show("BatchBar",page==0 && choices.Count>0);
            Show("BatchAdopt",choices.Keys.Any(r=>r.Manual));
            bool managed=choices.Keys.Any(r=>!r.Manual);
            Show("BatchOn",managed);Show("BatchOff",managed);
            B("BatchAdopt").IsEnabled=selected.Any(r=>r.Manual);
            T("SelectionNote").Text="已选 "+selected.Length+" / "+choices.Count+" 个可操作模组";
            B("BatchOn").IsEnabled=selected.Any(r=>!r.Manual && !r.Active);
            B("BatchOff").IsEnabled=selected.Any(r=>!r.Manual && r.Active);
            B("ClearSelected").IsEnabled=selected.Length>0;
            B("SelectVisible").IsEnabled=selected.Length<choices.Count;
        }
        Row[] BatchTargets(bool enable){return SelectedRows().Where(r=>!r.Manual && r.Active!=enable).ToArray();}
        void BatchToggle(bool enable){
            var targets=BatchTargets(enable);
            if(targets.Length==0)return;
            string verb=enable?"启用":"停用";
            string names=String.Join("、",targets.Take(10).Select(r=>r.P.Title))+(targets.Length>10?" …":"");
            if(!Confirm("确认"+verb+" "+targets.Length+" 个模组？\n\n"+names+"\n\n"+
                (enable?"请确认来源可信且适配当前版本，建议先备份角色。\n":"")+"如有路径冲突，整批停止。","批量"+verb))return;
            ChangeRows(targets,enable);
        }
        async void ChangeRows(Row[] targets,bool enable){
            if(busy)return;
            Busy(true,"",false);
            try{await ApplyRows(targets,enable);}
            catch(Exception ex){Alert(Error(ex));}
            finally{Busy(false);Status();}
        }
        async Task ApplyRows(Row[] targets,bool enable){
            var scroll=Find<ScrollViewer>("ListScroll");
            double offset=scroll.VerticalOffset;
            var changed=new HashSet<Row>(targets);
            var paths=new HashSet<string>(targets.SelectMany(r=>r.P.Parts).Select(u=>u.Relative),Fs.CI);
            // Another version of a mod can share an install location. Only recheck those neighbours.
            var related=rows.Where(r=>changed.Contains(r) || (!r.Blocked && r.P.Parts.Any(u=>paths.Contains(u.Relative)))).ToArray();
            var states=new Dictionary<Row,Row>();
            Exception failure=null;
            await Task.Run(()=>{
                try{e.Change(targets.Select(r=>r.P.Id),enable);}catch(Exception ex){failure=ex;}
                foreach(var row in related)states[row]=e.Inspect(row.P);
            });
            var list=Find<StackPanel>("Rows");
            var cards=list.Children.OfType<Border>().ToDictionary(b=>(Row)b.Tag);
            foreach(var pair in states){
                var row=pair.Key;var state=pair.Value;
                if(row.Active==state.Active && row.Problem==state.Problem && row.Blocked==state.Blocked)continue;
                row.Active=state.Active;row.Problem=state.Problem;row.Blocked=state.Blocked;
                Border card;if(!cards.TryGetValue(row,out card))continue;
                bool selected=choices.ContainsKey(row) && choices[row].IsChecked==true;
                choices.Remove(row);
                ReplaceCard(card,row,selected);
            }
            Subtitle();UpdateSelection();
            scroll.ScrollToVerticalOffset(offset);
            if(e.Interrupted)Info("有未完成的移动，请到「还原与存档」回退中断操作。",true);
            if(failure!=null)throw failure;
        }
        void AllOff()
        {
            e.Ready();var list=e.Scan();var ids=list.Where(x=>x.Active).Select(x=>x.P.Id).ToList();
            if(list.Any(x=>x.Blocked)){
                if(Confirm("有模组记录异常。是否只撤回能确认归属的项目？无法确认的文件会保留，详情可在操作记录中查看。","应急撤回")){
                    string report=null;
                    Work("正在逐项核对",()=>report=e.Emergency(),"已结束应急撤回。",()=>report);
                }
                return;
            }
            if(!ids.Any()){Info("当前没有可停用的模组。");return;}
            if(Confirm("将 "+ids.Count+" 个已启用模组移回管理器。存档、内置组件、外部模组及其余文件保持当前状态。\n\n要继续吗？","全部停用"))
                Work("正在移回模组库",()=>e.Change(ids,false),"已将所有可停用模组移回库中，存档保持不变。");
        }
        void Recover()
        {
            if(Confirm("将上次未完成的模组操作退回到开始前的状态。遇到同名文件会停止，禁止覆盖。\n\n要继续吗？","回退中断操作"))
                Work("正在回退",e.Recover,"已回退上次未完成的操作。");
        }
        void Pick()
        {
            var d=new Dialog{Title="导入 SPT 模组",Multiselect=true,Filter="模组文件 (*.zip, *.rar, *.7z, *.dll)|*.zip;*.rar;*.7z;*.dll|压缩包|*.zip;*.rar;*.7z|插件 DLL|*.dll"};
            if(d.ShowDialog(w)==true)Import(d.FileNames);
        }
        void PickDir()
        {
            using(var d=new Forms.FolderBrowserDialog{Description="选择解压后的模组目录",ShowNewFolderButton=false})
                if(d.ShowDialog()==Forms.DialogResult.OK)Import(new[]{d.SelectedPath});
        }
        string ChooseTarget(string name)
        {
            var prompt=new Window{Title="确认模组类型",Width=485,SizeToContent=SizeToContent.Height,Background=w.Background,
                Foreground=w.Foreground,Owner=w,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
                FontFamily=w.FontFamily,FontSize=14,ShowInTaskbar=false};
            var content=new StackPanel{Margin=new Thickness(22)};prompt.Content=content;
            content.Children.Add(new TextBlock{Text=name,FontWeight=FontWeights.Bold,FontSize=16,TextTrimming=TextTrimming.CharacterEllipsis});
            content.Children.Add(new TextBlock{Text="没有检测到标准目录。请按作者说明选择安装位置。",Style=(Style)w.FindResource("Note"),Margin=new Thickness(0,7,0,12)});
            string answer=null;
            foreach(string value in new[]{"client","server","skip"}){
                var b=new Button{Content=value=="client"?@"客户端       BepInEx\plugins":value=="server"?@"服务端       SPT_Runtime\user\mods":"跳过此模组",
                    Style=(Style)w.FindResource(typeof(Button)),Margin=new Thickness(0,7,0,0),Height=42,IsCancel=value=="skip"};
                b.Click+=(s,a)=>{answer=value=="skip"?null:value;prompt.Close();};content.Children.Add(b);
            }
            prompt.ShowDialog();return answer;
        }
        async void Import(string[] paths)
        {
            if(busy || paths.Length==0)return;
            int loaded=0;var errors=new List<string>();
            Busy(true,"正在检查模组");
            try{
                foreach(string path in paths){
                    T("BusyCaption").Text="正在导入   "+(loaded+errors.Count+1)+" / "+paths.Length;
                    try{
                        string side=null;
                        try{await Task.Run(()=>e.Import(path));}
                        catch(ChooseSide){
                            side=ChooseTarget(Path.GetFileName(path));
                            if(side==null)continue;
                        }
                        if(side!=null)await Task.Run(()=>e.Import(path,side));
                        loaded++;
                    }catch(Exception ex){errors.Add(Path.GetFileName(path)+"\n"+ex.Message);}
                }
            }finally{Busy(false);}
            filter=0;Find<TextBox>("Search").Clear();Reload();
            if(loaded>0)Info("已导入 "+loaded+" 个模组，当前为停用状态。首次启用前建议手动备份存档。");
            if(errors.Count>0)Alert(String.Join("\n\n",errors.Take(6)));
        }
        bool automatic;
        DateTime nextBackup=DateTime.UtcNow.AddMinutes(15);
        void ToggleAuto(){
            Fs.AtomicRecord(Path.Combine(home,"auto-backup.json"),!automatic);
            automatic=!automatic;nextBackup=DateTime.UtcNow.AddMinutes(15);
            LoadSaves();
        }
        void Periodic(){
            if(!automatic||busy||editing||starting||EditorBusy||DateTime.UtcNow<nextBackup||e.Running().Length!=0)return;
            nextBackup=DateTime.UtcNow.AddMinutes(15);
            Work("正在自动备份",()=>e.BackupAll("定时备份"),"已检查所有角色，内容未变时复用已有备份。");
        }
        void LoadSaves()
        {
            Show("InterruptedBox",e.Interrupted);
            int enabled=rows.Count(r=>r.Active);
            T("ResetTitle").Text="还原模组状态    ·    已启用 "+enabled+" 个";
            B("Reset").IsEnabled=(enabled>0 || rows.Any(r=>r.Blocked)) && !e.Interrupted && !e.TunerInterrupted;
            T("Other").Text=outside.Count==0?"未发现其他手动安装的模组。":"未接管的项目仍可能加载，可到「模组库 → 手动安装」接管\n"+String.Join("\n",outside.Select(r=>Locations(r.P)));
            var prev=PlayerId();
            points=e.Points();
            B("AutoBackup").Content=automatic?"关闭定时备份":"开启定时备份";
            B("AutoBackup").ToolTip="仅在工坊前台管理模式空闲且游戏和服务端退出时，每 15 分钟检查一次。";
            B("Prune").Content="清理旧自动备份 · 总占用 "+Engine.Bytes(points.Sum(x=>x.Size));
            var names=e.Profiles().Union(points.Select(p=>p.File),Fs.CI).ToList();
            C("Profiles").ItemsSource=names.Select(x=>new PlayerFile{File=x,Display=PlayerName(x)}).ToList();
            if(names.Count>0)C("Profiles").SelectedIndex=Math.Max(names.IndexOf(prev),0);
            UpdatePoints();
        }
        void UpdatePoints()
        {
            string name=PlayerId();
            var list=points.Where(p=>Fs.CI.Equals(p.File,name)).ToList();
            C("Points").ItemsSource=list;
            if(list.Count>0)C("Points").SelectedIndex=0;
            B("Backup").IsEnabled=!e.Interrupted && !e.TunerInterrupted && name!=null && File.Exists(Path.Combine(e.ProfileDir,name)) && !e.Interrupted;
            B("Restore").IsEnabled=list.Count>0 && !e.Interrupted && !e.TunerInterrupted;
            T("SaveNote").Text=(e.InvalidPoints>0?"已跳过 "+e.InvalidPoints+" 个异常还原点。":"")+(name==null?"未找到角色文件。":list.Count==0?"还没有手动备份。":"还原时会先保留当前进度。备份保存在管理器的 Saves 文件夹内。");
        }
        void Backup()
        {
            string name=PlayerId();
            Work("正在校验存档",()=>e.Backup(name,"手动备份"),"此角色已有经校验的备份。相同内容只保留一份。");
        }
        void Restore()
        {
            var p=(SavePoint)C("Points").SelectedItem;
            if(Confirm("将该角色还原到 "+p.When+" 的备份。\n\n"+PlayerName(p.File)+"\n\n如果当前存档存在，会先保留当前进度。其他角色不受影响。确认还原？","还原角色存档"))
                Work("正在还原存档",()=>e.RestoreSave(p.Id),"已还原选中的存档。",null,true);
        }
        string ServerLog()
        {
            var logs=Fs.Safe(e.Runtime,@"user\logs\spt");Fs.Guard(logs);
            return Fs.Safe(logs,"spt"+DateTime.Now.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture)+".log");
        }
        bool Started(string path,long offset)
        {
            Fs.Guard(path);
            if(!File.Exists(path))return false;
            using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(s.Length==offset)return false;
                s.Position=Math.Max(s.Length>offset?offset:0,s.Length-131072);
                using(var r=new StreamReader(s,Encoding.UTF8,true)){
                    string line;
                    while((line=r.ReadLine())!=null)
                        if(line.Contains("SPTStartupHostedService") && line.IndexOf("webserver",StringComparison.OrdinalIgnoreCase)>=0 && line.Contains("://"))return true;
                }
            }
            return false;
        }
        Process RunFile(string name)
        {
            var exe=Fs.Safe(e.Runtime,name);Fs.Guard(exe);
            return Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=e.Runtime});
        }
        void CheckLaunchPath()
        {
            string file=Fs.Safe(e.Runtime,@"user\Launcher\LauncherSettings.json");Fs.Guard(file);
            if(!Fs.Exists(file))return;
            var s=Fs.Read<Dictionary<string,object>>(file);
            object enabled,game;
            if(s!=null && s.TryGetValue("EnableGamePath",out enabled) && enabled is bool && (bool)enabled &&
                s.TryGetValue("GamePath",out game) && !String.IsNullOrWhiteSpace(game as string)){
                var selected=(string)game;
                if(!Path.IsPathRooted(selected))selected=Path.Combine(e.Runtime,selected);
                Fs.Check(Fs.CI.Equals(Path.GetFullPath(selected).TrimEnd('\\'),e.Game),
                    "SPT 启动器启用了其他游戏路径。请先在原启动器设置中将游戏目录改为 "+e.Game+"，或关闭自定义路径。");
            }
        }
        void OpenLauncher()
        {
            e.Validate();e.CheckWorkshop();CheckLaunchPath();
            Fs.Check(!e.Interrupted && e.LocalServer() && e.Running()=="Server","请先确认本目录的服务端正在运行，且没有其他游戏或启动器进程。");
            using(var p=RunFile(e.LauncherName)){e.Log("打开 SPT 启动器 "+e.LauncherName);}
        }
        async void Launch(int mode)
        {
            if(busy || editing || EditorBusy || starting || preview)return;
            if(mode!=2 && DraftCount>0 && !Confirm("修改器还有 "+DraftCount+" 项未应用。继续启动会沿用已写入的设置，未提交的草稿仍会保留。\n\n继续启动吗？","修改尚未应用"))return;
            try{
                e.Validate();e.CheckWorkshop();if(mode!=1)CheckLaunchPath();Fs.Check(!e.Interrupted && !e.Scan().Any(x=>x.Blocked),"有未完成的操作或异常模组，请先处理。");
                if(mode==2){OpenLauncher();return;}
                e.Idle();
                Busy(true,"正在创建启动前备份");
                try{await Task.Run(()=>e.BackupAll("启动前备份"));}finally{Busy(false);}
                e.Idle();
                string log=ServerLog();Fs.Guard(log);
                long before=File.Exists(log)?new FileInfo(log).Length:0;
                using(var p=RunFile(e.ServerName)){
                    e.Log("启动 SPT 服务端 "+e.ServerName);
                    if(mode==1)return;
                    starting=true;Status();
                    for(int i=0;i<120 && starting;i++){
                        await Task.Delay(1000);
                        if(!starting)return;
                        if(p.HasExited)throw new IOException("服务端已退出，请查看服务端日志。");
                        string active=ServerLog();
                        if(Started(active,active==log?before:0)){OpenLauncher();return;}
                    }
                    Info("未读到新的服务就绪记录。确认服务端已启动后，可点击「打开启动器」。",true);
                }
            }catch(Exception ex){Alert(ex.Message);}
            finally{starting=false;Status();}
        }
        void Verify()
        {
            e.Validate();Fs.Check(verified,"版本检查失败");
            Frame("library");
            Page(2);Reload();Frame("recovery");
            Page(3);Reload();Frame("history");
            Page(1);Reload();Frame("archive");
            Page(0);Reload();
            if(!rows.Any()){
                foreach(string n in new[]{"服务端示例","客户端示例","双端示例"}){
                    var pack=new Pack{Title=n,Size=250000,Count=2};
                    if(n!="客户端示例")pack.Parts.Add(new Unit{Area="server"});
                    if(n!="服务端示例")pack.Parts.Add(new Unit{Area="client"});
                    rows.Add(new Row{P=pack,Active=n=="服务端示例"});
                }
                Render();Status();Frame("sample");
            }
            var owner=w;
            B("Workshop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Fs.Check(editing && studio!=null && Find<Grid>("EditorPanel").Visibility==Visibility.Visible,"切换到修改器失败");
            studio.Verify(Frame);
            int staged=DraftCount;
            Fs.Check(staged>0,"未能建立测试草稿");
            B("ModMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Fs.Check(!editing && DraftCount==staged && Find<Grid>("ManagerPanel").Visibility==Visibility.Visible,"返回模组页时丢失草稿");
            B("Workshop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Fs.Check(editing && DraftCount==staged && Object.ReferenceEquals(owner,w),"编辑器未保留");
            OpenSaves(studio.SelectedUser);
            Fs.Check(page==2 && !editing && DraftCount==staged,"同窗口还原页跳转失败");
            if(!String.IsNullOrEmpty(studio.SelectedUser))Fs.Check(Fs.CI.Equals(PlayerId(),studio.SelectedUser),"选中角色不一致");
            File.WriteAllText(Path.Combine(home,@"checks\ui.txt"),"PASS 5.0.0 / 48982. One shared window, retained draft, editor preview, player-matched recovery page, manager and archive views.");
        }
        void Frame(string name)
        {
            var grid=Find<Grid>("Screen");int width=1110,height=620;
            grid.Measure(new Size(width,height));grid.Arrange(new Rect(0,0,width,height));grid.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            var v=new DrawingVisual();using(var c=v.RenderOpen()){c.DrawRectangle(w.Background,null,new Rect(0,0,width,height));}
            image.Render(v);image.Render(grid);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var fs=File.Create(Path.Combine(home,@"checks\"+name+".png")))png.Save(fs);
        }
    }
}
