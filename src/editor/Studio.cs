using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Input;
using Microsoft.Win32;
namespace Harbor
{
#pragma warning disable 0649
 public class ProfileOption{ public string Key{get;set;} public string Value{get;set;} public override string ToString(){return Value;} }
 public class Field{
    public string id,title,page,group,value,original,kind,tag,note,source,tpl,icon;
    public string[] options;
    public double min,max;
 }
 public class Item {public string id,name,cat,reason,note,keyword,icon,uid,pos;public int w,h,stack,children,qty;}
 public class Order {public string id; public int qty;public bool fir;}
 public class Diff {public string name,old,@new,file;}
 public class Entry {public string side,when,info;public int files,count;}
 public class Finding {public string title,detail;}
 public class Estimate {public string id,name,cat,source;public decimal qty,unit,amount;}
 public class Overview {public string[] summary;public Finding[] issues;public Estimate[] values;}
 public class Need {public string id,name,kind,source;public int required,allocated,missing;public bool fir;}
 public class MaterialReport {public Need[] rows;public Finding[] issues;}
 public class QuestRow {public string id,title,trader,state;public int code;public bool paid,fixedTask;public string[] parents,children,conditions,rewards;}
 public class RaidEntry {public string side,title,detail; public decimal? net;}
 public class Tile { public int x,y,w,h,qty; public string title,uid; }
 public class Data {
    public Tile[] tiles;public int cols,lines;
    public string raidKey,raidInfo; public RaidEntry[] raids;
    public bool runtime;
    public string[] progressNotes; public int passCost;
    public QuestRow[] tasks;
    public MaterialReport materials;
    public Overview overview;
    public string[] databaseFiles; public bool pending,character; public int count,stacks,mailed,removed;
    public string fp,who,stash,digest,error,warning;
    public Dictionary<string,string> users;
    public Dictionary<string,Dictionary<string,string>> presets;
    public Field[] fields; public Item[] catalog,stock; public Diff[] changes; public Entry[] history;
 }
#pragma warning restore 0649
 internal partial class Studio
 {
    static readonly string home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), baseDir=home+@"\Tuner", python=baseDir+@"\runtime\python.exe";
    const string mint="#F3BD71", secondary="#9DADB2",white="#E6EDEF";
    const int pageSize=32;
    Window w; UserControl view; StackPanel navigation; Engine engine;Data d;
    Action<string> openSaves;
    Action stateChanged;
    public bool Working {get{return busy;}}
    public int PendingCount {get{return Count+(UnattachedLetter?1:0);}}
    public string SelectedUser {get{return d==null?null:d.who;}}
    bool stale;
    public bool CanClose(){return !busy && Abandon();}
    public void Invalidate(){stale=true;}
    public void Activate(){
        if(check || busy)return;
        if(d==null || engine.TunerInterrupted!=d.pending){Load(CurrentProfile());return;}
        if(stale){
            if(PendingCount==0)Load(CurrentProfile());
            else Info("游戏或存档状态有变化，草稿已保留。请核对数据，写入前会重新校验。");
        }
    }
    string CurrentProfile(){
        var id=SelectedUser;
        return !String.IsNullOrEmpty(id) && File.Exists(Path.Combine(engine.ProfileDir,id))?id:"";
    }
    public void RefreshData(){if(!busy && Abandon())Load(CurrentProfile());}
    bool busy,suppressed,only,check;
    Dictionary<string,string> draft=new Dictionary<string,string>();
    List<Order> cart=new List<Order>(),mailCart=new List<Order>();
    List<string> remove=new List<string>();
    const string defaultText="上次撤离得很漂亮。这箱补给归你了，记得活着回来。";
    string mailText=defaultText;int mailHours=48;
    Dictionary<string,Button> menu=new Dictionary<string,Button>();
    Dictionary<string,Field> fields=new Dictionary<string,Field>();
    string page="快捷方案";int current,total;
    JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=16000000,RecursionLimit=128};}
    static Brush Col(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
    T F<T>(string n)where T:FrameworkElement{return (T)view.FindName(n);}
    Button B(string n){return F<Button>(n);}
    TextBlock L(string n){return F<TextBlock>(n);}
    ComboBox Groups {get{return F<ComboBox>("Groups");}}
    ComboBox Users {get{return F<ComboBox>("Users");}}
    TextBox Search {get{return F<TextBox>("Search");}}
    StackPanel Body {get{return F<StackPanel>("Body");}}
    void V(string n,bool yes){F<FrameworkElement>(n).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
    void Info(string message){L("Info").Text=message;V("Banner",!String.IsNullOrEmpty(message));}
    void Fail(Exception ex){
#if INTEGRATED
            throw ex;
#else
            if(check)throw ex;MessageBox.Show(w,ex.Message,"SPT 自定义工坊",MessageBoxButton.OK,MessageBoxImage.Warning);
#endif
        }
    bool Ask(string msg){return MessageBox.Show(w,msg,"SPT 自定义工坊",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
    void Run(Action a){if(!busy)try{a();}catch(Exception ex){Fail(ex);}}
    void Wire(string n,Action a){B(n).Click+=(s,e)=>Run(a);}
    Style StyleOf(string n){return (Style)view.FindResource(n);}
    Button Btn(string text,Action a,string style="Quiet"){
        var b=new Button{Content=text,Height=32,FontSize=13};
        if(style!=null)b.Style=StyleOf(style);
        if(a!=null)b.Click+=(s,e)=>Run(a);return b;
    }
    TextBlock Txt(string t,double size=13,string color=white,bool bold=false){
        return new TextBlock{Text=t,FontSize=size,Foreground=Col(color),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,ToolTip=t};
    }
    Border Card(UIElement child,double pad=13){
        return new Border{Child=child,Background=Col("#192225"),CornerRadius=new CornerRadius(8),Padding=new Thickness(pad,10,pad,10),Margin=new Thickness(0,0,0,7),BorderBrush=Col("#293539"),BorderThickness=new Thickness(1)};
    }
    void AddHelp(string msg){
        var t=Txt(msg,13,secondary);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=22;t.Margin=new Thickness(0,1,0,12);Body.Children.Add(t);
    }
    void Head(string msg){
        var t=Txt(msg,13,mint,true);t.Margin=new Thickness(0,7,0,9);Body.Children.Add(t);
    }
    void Right(DockPanel host,FrameworkElement c,double width=0){
        if(width>0)c.Width=width;c.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(c,Dock.Right);host.Children.Add(c);
    }
    StackPanel Label(string title,string sub){
        var box=new StackPanel{VerticalAlignment=VerticalAlignment.Center};box.Children.Add(Txt(title,14,white,true));
        if(!String.IsNullOrEmpty(sub)){var note=Txt(sub,12,secondary);note.Margin=new Thickness(0,4,0,0);box.Children.Add(note);}
        return box;
    }
    int Count {get{return moves.Count+draft.Count+cart.Count+mailCart.Count+remove.Count;}}
    bool UnattachedLetter {get{return mailCart.Count==0 && (mailText!=defaultText || mailHours!=48);}}
    bool Abandon(){return PendingCount==0 || Ask("丢弃未写入的修改、仓库操作以及邮件草稿吗？");}
    void Wait(bool v,string msg=""){busy=v;V("Cover",v);L("Activity").Text=msg;F<Grid>("Main").IsEnabled=!v;navigation.IsEnabled=!v;stateChanged();}
    void Status(){
        stateChanged();
        bool ok=d!=null && !d.pending;
        B("Clear").IsEnabled=ok && PendingCount>0;
        B("Preview").IsEnabled=ok && Count>0;
        if(ok && UnattachedLetter){
            L("Status").Text=Count==0?"邮件正文已暂存":Count+" 项待应用  ·  另有邮件草稿";
            L("Help").Text="尚未添加附件，邮件不会发送。请添加附件或重置邮件。";
            return;
        }
        L("Status").Text=!ok?"等待检查":Count==0?"未修改  ·  只读浏览":Count+" 项待应用  ·  尚未写入";
        L("Help").Text=!ok?"请先检查文件或恢复中断操作":Count==0?"确认预览后才会写入游戏文件":"设置 "+draft.Count+"    ·    添入 "+cart.Count+"    ·    移除 "+remove.Count+"    ·    邮件附件 "+mailCart.Count+" 组";
    }
    Data Call(object query,bool write=false,string backup=null,bool recovery=false){
        Fs.Check(!check || !write,"检查模式禁止写入。");
        if(write){
            // The application owns the manager mutex for the entire lifetime of this shared window.
            if(recovery){
                engine.Idle();Fs.Check(!engine.Interrupted,"请先到模组管理页，回退中断的模组操作。");
            }else engine.Ready();
            if(backup!=null)engine.Backup(backup,"工坊修改前");
        }
        return Python(query);
    }
    Data Python(object payload){
        engine.Validate();Fs.Guard(python);Fs.Guard(baseDir+@"\src\studio.py");
        var bound=Fs.Read<BindingInfo>(Path.Combine(home,"game.json"));
        Fs.Check(bound!=null && Fs.CI.Equals(Path.GetFullPath(bound.game).TrimEnd('\\'),engine.Game) && (bound.identity==null || bound.identity==engine.InstallKey),
            "游戏绑定路径已改变，请关闭并重新打开工具。");
        var pinfo=new ProcessStartInfo(python,"-I -X utf8 -B \""+baseDir+@"\src\studio.py"+'"'){
            WorkingDirectory=baseDir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        pinfo.EnvironmentVariables["SPT_WORKSHOP_GAME"]=engine.Game;
        pinfo.EnvironmentVariables["SPT_WORKSHOP_KEY"]=engine.InstallKey;
        using(var p=Process.Start(pinfo)){
            var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
            byte[] bytes=new UTF8Encoding(false).GetBytes(Json().Serialize(payload));
            p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.Close();
            p.WaitForExit();
            Fs.Check(p.ExitCode==0 && !String.IsNullOrWhiteSpace(output.Result),"无法加载本地编辑模块。\n"+err.Result);
            var data=Json().Deserialize<Data>(output.Result);
            Fs.Check(String.IsNullOrEmpty(data.error),data.error);return data;
        }
    }
    public void Attach(Window owner,Engine shared,Grid host,StackPanel nav,bool preview,Action<string> goToSaves,Action changed){
        w=owner;engine=shared;check=preview;openSaves=goToSaves;stateChanged=changed;navigation=nav;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.xaml"))view=(UserControl)XamlReader.Load(s);
        raidTimer.Interval=TimeSpan.FromSeconds(10);raidTimer.Tick+=(s,e)=>ReadRaids();
        view.IsVisibleChanged+=(s,e)=>{raidTimer.Stop();if(view.IsVisible&&page=="战局统计"){raidTimer.Start();ReadRaids();}};
        host.Children.Add(view);
        if(!check&&File.Exists(appearanceFile)){
            try{SetLook(Fs.Read<Appearance>(appearanceFile),false);}
            catch(Exception ex){engine.Log("未加载自定义外观 "+ex.Message);}
        }
        string[] sections={"快捷方案","智能概览","智能仓库","任务管理","角色属性","玩家 Scav","通行证与声望","技能专精","商人关系","藏身处设施","仓库管理","物品目录","仓库移除","物资邮件","战局规则","地图与物资","AI 与首领","死亡与保险","交易与市场","跳蚤市场","藏身处任务","时间与天气","波次与首领","空间扩展","物品模板","战局统计","个性化","可视化仓库","历史与还原"};
        string[] glyphs={"\uE734","\uE9D9","\uE8F1","\uE8FD","\uE77B","\uE716","\uE8D7","\uE9D2","\uE716","\uE80F","\uE7B8","\uE710","\uE74D","\uE715","\uE713","\uE707","\uE7C8","\uE73E","\uE7BF","\uE719","\uE80F","\uE823","\uE7C8","\uE740","\uE8A5","\uE9F9","\uE790","\uE80A","\uE81C"};
        if(!check&&File.Exists(pinFile)){
            try{
                var prefs=Fs.Read<Pins>(pinFile);
                if(prefs!=null&&prefs.stars!=null&&prefs.recent!=null)pins=prefs;
            }catch(Exception ex){engine.Log(ex.Message);}
        }
        var finder=Btn("搜索与收藏   Ctrl+K",Finder);finder.Margin=new Thickness(0,0,0,6);nav.Children.Add(finder);
        for(int i=0;i<sections.Length;i++){
            string n=sections[i];
            if(i==4||i==14||i==28)nav.Children.Add(new Border{Height=1,Background=Col("#303A3D"),Margin=new Thickness(13,4,13,4)});
            var b=Btn("",()=>Page(n),"Nav");b.Height=29;b.Margin=new Thickness(0,0,0,1);
            var box=new StackPanel{Orientation=Orientation.Horizontal};
            box.Children.Add(new TextBlock{Text=glyphs[i],Style=StyleOf("Ic"),FontSize=14});
            box.Children.Add(new TextBlock{Text=n,FontSize=13});b.Content=box;
            b.MouseRightButtonUp+=(s,e)=>{if(!busy){Pin(n);Info((pins.stars.Contains(n)?"已收藏 ":"已取消收藏 ")+n);}};
            b.ToolTip="右键收藏，在 Ctrl+K 中查看";menu[n]=b;nav.Children.Add(b);
        }
        Wire("CloseInfo",()=>Info(""));Wire("Reload",RefreshData);
        Wire("Preview",Preview);Wire("Clear",()=>{if(Abandon()){ResetOrders();Page(page);}});
        Wire("Only",()=>{only=!only;current=0;Render();});
        Wire("Prev",()=>{if(current>0){current--;Render();}});
        Wire("Next",()=>{if((current+1)*pageSize<total){current++;Render();}});
        Wire("Batch",Batch);Wire("Pictures",SwitchPictures);
        F<ScrollViewer>("Scroll").ScrollChanged+=(s,e)=>{foreach(var action in visiblePictures.ToArray())action();};
        Users.SelectionChanged+=(s,e)=>{
            if(suppressed||busy||d==null||Users.SelectedValue==null)return;
            var name=(string)Users.SelectedValue;if(d.who==name)return;
            if(Abandon())Load(name);else{suppressed=true;Users.SelectedValue=d.who;suppressed=false;}
        };
        Search.TextChanged+=(s,e)=>{if(!suppressed&&!busy){current=0;Render();}};
        Groups.SelectionChanged+=(s,e)=>{if(!suppressed&&!busy){current=0;Render();}};
        w.PreviewKeyDown+=(s,e)=>{if(view.IsVisible&&!busy&&e.Key==Key.K&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Run(Finder);}};
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control && Search.IsVisible){Search.Focus();Search.SelectAll();e.Handled=true;}};
        Status();
    }
    async void Load(string who,string message=""){
        Wait(true,"正在读取本地规则与仓库");
        try{
            var data=await Task.Run(()=>Call(new{cmd="load",who}));Set(data);if(message!="")Info(message);
        }catch(Exception ex){if(d!=null){suppressed=true;Users.SelectedValue=d.who;suppressed=false;}Fail(ex);}
        finally{Wait(false);}
    }
    class ViewState {public string query,category;public int index;public bool changed;}
    readonly Dictionary<string,ViewState> filters=new Dictionary<string,ViewState>();
    bool remember;
    void Locate(string target,string id){
        filters[target]=new ViewState{query=id};
        Page(target);
    }
    void Set(Data data){
        if(d==null||data.who!=d.who||data.pending){filters.Clear();remember=false;reportTab="概览";}
        bool first=d==null;
        stale=false;d=data;ResetOrders();fields=(d.fields??new Field[0]).ToDictionary(x=>x.id);
        suppressed=true;Users.ItemsSource=d.users==null?null:d.users.Select(x=>new ProfileOption{Key=x.Key,Value=x.Value}).ToList();Users.SelectedValue=d.who;suppressed=false;
        if(d.pending || (d.databaseFiles!=null && d.databaseFiles.Length>0))page="历史与还原";
        Page(page);Status();if(!String.IsNullOrEmpty(d.warning))Info(d.warning);
        if(first&&pins.updates)CheckUpdate(true);
    }
    string[] Tags(){return fields.Values.Where(f=>f.page==page&&!String.IsNullOrEmpty(f.tag)).Select(f=>f.tag).Distinct().ToArray();}
    void Page(string n){
        if(d==null)return;
        if(d.pending)n="历史与还原";
        if(remember && (page=="仓库管理"||page=="仓库移除"||page=="智能概览"||page=="智能仓库"||page=="任务管理"||page=="技能专精"||page=="玩家 Scav"||page=="通行证与声望"||page=="物品模板"||page=="物品目录"))
            filters[page]=new ViewState{query=Search.Text,category=Groups.SelectedItem as string,index=current,changed=only};
        remember=true;
        templateId=null;focusQuest=null;page=n;current=0;only=false;Info("");
        foreach(var kv in menu){
            kv.Value.Foreground=Col(kv.Key==n?mint:"#BAC5C8");kv.Value.Background=Col(kv.Key==n?"#3D3326":"Transparent");
            kv.Value.FontWeight=kv.Key==n?FontWeights.Bold:FontWeights.Normal;
        }
        raidTimer.Stop();
        if(n=="战局统计"&&view.IsVisible){raidTimer.Start();ReadRaids();}
        if(!check&&!busy&&!d.pending){
            pins.recent.Remove(n);pins.recent.Insert(0,n);pins.recent=pins.recent.Take(8).ToList();SavePins();
        }
        L("Heading").Text=n;
        bool items=n=="物品模板"||n=="物品目录"||n=="物资邮件"||n=="仓库移除",special=n=="可视化仓库"||n=="个性化"||n=="快捷方案"||n=="历史与还原";
        V("Filter",!special);
        B("Only").Content=n=="智能仓库"?"只看缺料":"仅看改动";
        B("Batch").Content=n=="藏身处设施"?"一键满级":"批量设置";
        V("Batch",!items && Tags().Length>0);V("Only",n!="战局统计"&&n!="任务管理"&&n!="智能概览"&&(!items||n=="仓库移除"));V("Pictures",n!="物品模板"&&items||n=="仓库管理");
        L("Placeholder").Text=n=="战局统计"?"搜索日期、地图、撤离状态或出口":n=="任务管理"?"搜索任务名称、ID 或商人":n=="智能仓库"?"搜索物品、任务、设施或模板 ID":(items||n=="智能概览")?"搜索物品名、简称或模板 ID":"搜索名称、说明或字段";
        if(!special){
            suppressed=true;Search.Clear();
            IEnumerable<string> categories=n=="战局统计"?new[]{"PMC","Scav","未知"}:n=="任务管理"?questStates.Concat(new[]{"未入档","记录异常"}):n=="智能仓库"?new[]{"任务","藏身处","手动核对"}:n=="智能概览"?new[]{"物品","现金","无报价"}:items?(n=="仓库移除"?d.stock:d.catalog).Select(x=>x.cat):fields.Values.Where(x=>x.page==n).Select(x=>x.group);
            Groups.ItemsSource=new[]{"全部分类"}.Concat(categories.Distinct()).ToList();Groups.SelectedIndex=0;
            ViewState state;
            if(filters.TryGetValue(n,out state)){
                Search.Text=state.query;
                if(state.category!=null && Groups.Items.Contains(state.category))Groups.SelectedItem=state.category;
                current=state.index;only=state.changed;
            }
            suppressed=false;
        }
        Render();
    }
    bool Matches(string group,string data){
        string q=Search.Text.Trim();
        return (Groups.SelectedIndex<=0||group==(string)Groups.SelectedItem)&&data.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
    }
    List<Field> Filtered(){
        return d.fields.Where(f=>f.page==page && (!only||draft.ContainsKey(f.id)) && Matches(f.group,f.title+" "+f.note+" "+f.group+" "+f.source+" "+f.tpl)).ToList();
    }
    readonly System.Windows.Threading.DispatcherTimer raidTimer=new System.Windows.Threading.DispatcherTimer();
    bool readingRaids;string lastRaidStamp;Data lastRaidOwner;int raidTicks;
    async void ReadRaids(){
        if(page!="战局统计"||!view.IsVisible||busy||readingRaids||check||d==null)return;
        var owner=d;readingRaids=true;
        try{
            string path=Path.Combine(engine.Game,@"SPT_Runtime\user\raid-reports",owner.who??"");
            Fs.Guard(path);var file=new FileInfo(path);
            string stamp=file.Exists?file.Length+"-"+file.LastWriteTimeUtc.Ticks:"missing";
            if(lastRaidOwner==owner&&lastRaidStamp==stamp&&++raidTicks<30)return;
            var result=await Task.Run(()=>Call(new{cmd="reports",who=owner.who}));
            if(d!=owner||page!="战局统计"||busy)return;
            lastRaidOwner=owner;lastRaidStamp=stamp;raidTicks=0;
            if(owner.raidKey==result.raidKey){L("Intro").Text=owner.raidInfo;return;}
            owner.raids=result.raids;owner.raidInfo=result.raidInfo;owner.raidKey=result.raidKey;
            var scroll=F<ScrollViewer>("Scroll");double offset=scroll.VerticalOffset;
            Render();scroll.ScrollToVerticalOffset(offset);
        }catch(Exception ex){if(page=="战局统计"&&owner==d)L("Intro").Text="读取失败，稍后重试    "+ex.Message;}
        finally{readingRaids=false;}
    }
    void RaidList(){
        L("Intro").Text=d.raidInfo??"正在读取战报…";
        var rows=(d.raids??new RaidEntry[0]).Where(r=>Matches(r.side,r.title)).ToList();
        var priced=rows.Where(r=>r.net.HasValue).ToList();
        total=rows.Count;if(current*pageSize>=total)current=0;
        Head("筛选结果 "+total+" 局    已估价 "+priced.Count+" 局    带回减损失 "+(priced.Count==0?"—":priced.Sum(r=>r.net.Value).ToString("N0")+" ₽"));
        AddHelp("每 10 秒只读更新。需自行安装并启用 5.0战局统计同步，战局结束后读取 user/raid-reports。估价可能缺少部分物品，不含后续保险、治疗或交易。");
        var recent=rows.Take(30).Reverse().ToArray();
        if(recent.Length>1){
            var graph=new UniformGrid{Rows=1,Height=84};
            decimal peak=Math.Max(1m,recent.Max(x=>Math.Abs(x.net??0m)));
            foreach(var point in recent){
                decimal value=point.net??0m;
                var bar=new Grid{ToolTip=point.title+"\n"+point.detail,Background=Brushes.Transparent};
                double height=point.net.HasValue?Math.Max(2.0,41*(double)(Math.Abs(value)/peak)):2;
                bar.Children.Add(new Border{Height=height,VerticalAlignment=VerticalAlignment.Top,
                    Margin=new Thickness(1,value>0?42-height:value<0?42:41,1,0),
                    Background=Col(!point.net.HasValue?"#515B61":value>0?"#59C6A4":value<0?"#E98876":white)});
                graph.Children.Add(bar);
            }
            Body.Children.Add(Card(graph));
            AddHelp("最近 "+recent.Length+" 局，左旧右新。绿色为收益，红色为亏损，灰色为缺价。悬停查看明细。");
        }
        foreach(var row in rows.Skip(current*pageSize).Take(pageSize))Body.Children.Add(Card(Label(row.title,row.detail)));
    }
    public class Pins {
        public List<string> stars=new List<string>(),recent=new List<string>();
        public bool updates;
    }
    Pins pins=new Pins();
    readonly string pinFile=Path.Combine(baseDir,"favorites.json");
    void SavePins(){
        if(check)return;
        try{Fs.AtomicRecord(pinFile,pins);}catch(Exception ex){Info("偏好设置未保存 "+ex.Message);}
    }
    void Pin(string id){
        if(!pins.stars.Remove(id))pins.stars.Add(id);
        SavePins();
    }
    class Hit {
        public string page,query,label,key;
        public override string ToString(){return label;}
    }
    IEnumerable<Hit> FindAll(string term){
        string q=term.Trim();
        var marks=new HashSet<string>(pins.stars);
        foreach(string n in menu.Keys.OrderByDescending(k=>marks.Contains(k)).ThenBy(k=>pins.recent.Contains(k)?pins.recent.IndexOf(k):100)){
            if(n.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                yield return new Hit{page=n,key=n,label=(marks.Contains(n)?"★  ":pins.recent.Contains(n)?"最近    ":"")+n};
        }
        if(q.Length>0){
            foreach(var f in d.fields){
                if(!menu.ContainsKey(f.page)||f.page=="物品模板")continue;
                if((f.title+" "+f.group+" "+f.source+" "+f.note).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                    yield return new Hit{page=f.page,key=f.page,query=f.title,label=f.page+"   ›   "+f.group+"    "+f.title};
            }
        }
        foreach(var item in d.catalog??new Item[0]){
            if(q.Length==0?!marks.Contains(item.id):(item.name+" "+item.keyword+" "+item.id).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
            yield return new Hit{page="物品目录",key=item.id,query=item.id,label=(marks.Contains(item.id)?"★  ":"")+"物品   ›   "+item.name};
        }
    }
    void Finder(){
        if(d==null||d.pending)return;
        var panel=new StackPanel();var dialog=Popup("搜索功能和物品    Ctrl + K",panel,640);
        var input=new TextBox{Height=34,Margin=new Thickness(0,0,0,8)};
        var list=new ListBox{Height=Math.Min(360,SystemParameters.WorkArea.Height*0.45),Background=Col("#162023"),Foreground=Col(white),Padding=new Thickness(6)};
        Action refresh=()=>{list.ItemsSource=FindAll(input.Text).Take(200).ToList();list.SelectedIndex=0;};
        input.TextChanged+=(s,e)=>refresh();
        panel.Children.Add(input);panel.Children.Add(list);
        var line=new WrapPanel{Margin=new Thickness(0,9,0,0)};
        Action go=()=>{
            var hit=list.SelectedItem as Hit;if(hit==null)return;
            dialog.Close();Page(hit.page);
            if(hit.query!=null){
                suppressed=true;Groups.SelectedIndex=0;only=false;current=0;Search.Text=hit.query;
                suppressed=false;Render();
            }
        };
        line.Children.Add(Btn("打开",go));
        line.Children.Add(Btn("收藏或取消收藏页面 / 物品",()=>{
            var hit=list.SelectedItem as Hit;if(hit==null)return;
            Pin(hit.key);refresh();
        }));
        panel.Children.Add(line);
        list.MouseDoubleClick+=(s,e)=>Run(go);
        dialog.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;Run(go);}
            else if(e.Key==Key.Escape)dialog.Close();
            else if(e.Key==Key.Down&&input.IsFocused)list.Focus();
        };
        dialog.Loaded+=(s,e)=>input.Focus();refresh();dialog.ShowDialog();
    }
    static Version ReleaseVersion(string json){
        var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        string tag=(string)data["tag_name"];
        Fs.Check(System.Text.RegularExpressions.Regex.IsMatch(tag,@"^v[0-9]+\.[0-9]+\.[0-9]+$"),"版本标签无效。");
        return new Version(tag.Substring(1));
    }
    bool checkingRelease;
    async void CheckUpdate(bool silent){
        if(check||checkingRelease)return;
        checkingRelease=true;
        try{
            Version remote=await Task.Run(()=>{
                var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://api.github.com/repos/l610128078/SPT-Workshop/releases/latest");
                req.UserAgent="SPT-Workshop";req.Timeout=8000;req.ReadWriteTimeout=8000;req.AllowAutoRedirect=false;
                using(var response=req.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream()))return ReleaseVersion(reader.ReadToEnd());
            });
            var local=Assembly.GetExecutingAssembly().GetName().Version;
            if(remote.CompareTo(new Version(local.Major,local.Minor,local.Build))>0){
                if(!silent&&Ask("发现 v"+remote+"，打开本项目 GitHub 发布页？"))
                    Process.Start(new ProcessStartInfo("https://github.com/l610128078/SPT-Workshop/releases/tag/v"+remote){UseShellExecute=true});
                else Info("发现新版 v"+remote+"，请到个性化页点击检查更新。");
            }else if(!silent)Info("已是最新正式版 v"+remote+"。");
        }catch(Exception ex){if(!silent)Info("无法查询 GitHub 发布信息 "+ex.Message);}
        finally{checkingRelease=false;}
    }
    void Palette(DependencyObject node){
        var card=node as Border;
        var panel=node as Panel;
        var text=node as TextBlock;
        if(text!=null){
            text.Foreground=Col(text.FontWeight==FontWeights.Bold?"#104F53":"#19383A");
            return;
        }
        if(card!=null){
            card.Background=Col("#F4FAFA");card.BorderBrush=Col("#A3BFC0");
            if(card.Child!=null)Palette(card.Child);
        }
        if(panel!=null)foreach(UIElement child in panel.Children)Palette(child);
    }
    public class Appearance{
        public string theme="深色",tint="#101618";
        public string image="",font="Microsoft YaHei UI";
        public int dim=70,zoom=100;
    }
    Appearance look=new Appearance();
    static readonly string appearanceFile=Path.Combine(baseDir,"appearance.json");
    void SetLook(Appearance next,bool save){
        Fs.Check(next!=null&&next.dim>=30&&next.dim<=100&&next.zoom>=85&&next.zoom<=115,"界面参数超出范围。");
        var font=Fonts.SystemFontFamilies.FirstOrDefault(f=>f.Source==next.font)??new FontFamily("Microsoft YaHei UI");
        Fs.Check(System.Text.RegularExpressions.Regex.IsMatch(next.tint??"",@"^#[0-9A-Fa-f]{6}$"),"请填写 # 和六位十六进制颜色值。");
        ImageBrush brush=null;
        if(!String.IsNullOrEmpty(next.image)){
            Fs.Check(Path.IsPathRooted(next.image)&&!next.image.StartsWith(@"\\")&&new[]{".png",".jpg",".jpeg"}.Contains(Path.GetExtension(next.image),StringComparer.OrdinalIgnoreCase),"请选择本机 PNG 或 JPEG 图片。");
            Fs.Guard(next.image);
            Fs.Check(new FileInfo(next.image).Length<=24*1024*1024,"背景图片不能超过 24 MB。");
            var bitmap=new BitmapImage();
            using(var file=File.OpenRead(next.image)){
                bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=file;
                bitmap.DecodePixelWidth=1920;bitmap.EndInit();bitmap.Freeze();
            }
            brush=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill,Opacity=1-next.dim/100.0};
        }
        if(save){Fs.Check(!check,"检查模式不可保存。");if(brush!=null){
                string folder=Path.Combine(baseDir,"Backgrounds");Fs.Guard(folder);Directory.CreateDirectory(folder);
                string digest=Fs.Digest(next.image);
                string local=Path.Combine(folder,digest+Path.GetExtension(next.image));Fs.Guard(local);
                if(!File.Exists(local))File.Copy(next.image,local);
                Fs.Check(Fs.Digest(local)==digest,"背景副本校验失败");next.image=local;
            }
            Fs.AtomicRecord(appearanceFile,next);}
        view.Background=Col(next.theme=="浅色"?"#DDE9EA":next.theme=="自定义"?next.tint:"#101618");
        L("Intro").Foreground=Col(next.theme=="浅色"?"#29494D":"#A9B7BA");
        L("Heading").Foreground=Col(next.theme=="浅色"?"#122F37":white);
        F<Grid>("Surface").Background=brush;
        view.FontFamily=font;
        view.LayoutTransform=new ScaleTransform(next.zoom/100.0,next.zoom/100.0);
        look=next;
    }
    Slider Percent(StackPanel panel,string title,int min,int max,int value){
        var row=new DockPanel{Margin=new Thickness(0,9,0,9)};
        var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Value=value};
        var label=Txt(title+"    "+value+" %");label.Width=155;
        slider.ValueChanged+=(s,e)=>label.Text=title+"    "+(int)slider.Value+" %";
        row.Children.Add(label);row.Children.Add(slider);panel.Children.Add(row);return slider;
    }
    void Personalize(){
        L("Intro").Text="外观仅作用于存档编辑区，独立保存，不影响修改草稿。";
        Head("编辑区外观");
        string image=look.image;
        var panel=new StackPanel();var row=new DockPanel();
        var name=Txt(String.IsNullOrEmpty(image)?"默认背景":Path.GetFileName(image));
        Right(row,Btn("清除",()=>{image="";name.Text="默认背景";}));
        Right(row,Btn("选择背景",()=>{
            var pick=new OpenFileDialog{Filter="本地背景|*.png;*.jpg;*.jpeg"};
            if(pick.ShowDialog(w)==true){image=pick.FileName;name.Text=Path.GetFileName(image);}
        }));
        row.Children.Add(name);panel.Children.Add(row);
        var themes=new ComboBox{SelectedIndex=-1,ItemsSource=new[]{"深色","浅色","自定义"},SelectedItem=look.theme,Width=140};
        var tint=new TextBox{Text=look.tint,Width=110,MaxLength=7};
        var palette=new WrapPanel{Margin=new Thickness(0,10,0,6)};
        palette.Children.Add(Txt("编辑区主题    "));palette.Children.Add(themes);palette.Children.Add(Txt("    自定义底色    "));palette.Children.Add(tint);panel.Children.Add(palette);
        var dim=Percent(panel,"背景暗化",30,100,look.dim);
        var zoom=Percent(panel,"界面缩放",85,115,look.zoom);
        var fonts=new ComboBox{Width=245,ItemsSource=Fonts.SystemFontFamilies.Select(f=>f.Source).Distinct().OrderBy(x=>x).ToArray(),SelectedItem=look.font};
        var controls=new DockPanel();
        Right(controls,Btn("保存外观",()=>{
            SetLook(new Appearance{theme=themes.SelectedItem as string,tint=tint.Text,image=image,dim=(int)dim.Value,zoom=(int)zoom.Value,font=fonts.SelectedItem as string??look.font},true);
            Render();Info("已保存外观。自定义图片已在工坊内保留副本。");
        }));
        Right(controls,Btn("恢复默认",()=>{SetLook(new Appearance(),true);Render();}));
        controls.Children.Add(fonts);panel.Children.Add(controls);Body.Children.Add(Card(panel));
        Head("版本更新");
        var updates=new WrapPanel();updates.Children.Add(Btn("检查更新",()=>CheckUpdate(false)));
        updates.Children.Add(Btn(pins.updates?"关闭自动检查":"开启自动检查",()=>{
            pins.updates=!pins.updates;SavePins();Render();
        }));
        Body.Children.Add(updates);
        AddHelp("开启后，每次启动工坊并首次加载修改器时检查本项目 GitHub 发布。仅发送版本查询，下载和安装由你决定。");
        Head("游戏主菜单音乐");
        AddHelp("需自行安装 5.0自定义主菜单音乐。退出游戏、启动器及服务端后可调整曲目顺序、音量和循环。恢复旧版时，请先移出当前 music- 曲目，再将备份目录内的文件复制回插件目录。");
        Body.Children.Add(Btn("管理本地歌单",MusicDialog));
    }
    static bool AudioFile(string file){
        return new[]{".wav",".ogg",".mp3"}.Contains(Path.GetExtension(file),StringComparer.OrdinalIgnoreCase);
    }
    static string[] MusicFiles(string dir){
        Fs.Guard(dir);
        return Directory.GetFiles(dir,"music-*.*").Where(AudioFile).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static string MusicVersion(string dir){
        return String.Join("|",MusicFiles(dir).Concat(new[]{Path.Combine(dir,"settings.txt")}).Select(path=>{
            Fs.Guard(path);var f=new FileInfo(path);
            return path+(f.Exists?":"+f.Length+":"+f.LastWriteTimeUtc.Ticks:"");
        }));
    }
    static string SaveMusic(string dir,string backups,string version,string[] tracks,int volume,bool loop,Action ready){
        Fs.Check(volume>=0&&volume<=100&&tracks.Length<=999,"最多 999 首，音量为 0 到 100。");
        ready();
        Fs.Check(version==MusicVersion(dir),"音乐目录有变化，请重新打开列表。");
        string backup=Path.Combine(backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Fs.Id().Substring(0,8));
        string stage=backup+".new";
        Fs.Guard(backup);Fs.Guard(stage);Directory.CreateDirectory(stage);
        var moved=new List<string>();var added=new List<string>();
        try{
            bool same=tracks.SequenceEqual(MusicFiles(dir),StringComparer.OrdinalIgnoreCase);
            for(int i=0;!same&&i<tracks.Length;i++){
                string src=tracks[i];Fs.Guard(src);
                Fs.Check(AudioFile(src)&&new FileInfo(src).Length>0,"无效音乐文件 "+src);
                string name=System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(src),"^music-[0-9]{3}-?","",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                string dst=Path.Combine(stage,"music-"+(i+1).ToString("000")+"-"+name);
                File.Copy(src,dst);File.SetAttributes(dst,FileAttributes.Normal);
                Fs.Check(Fs.Digest(dst)==Fs.Digest(src),"音乐复制校验失败。");
            }
            string settings=Path.Combine(dir,"settings.txt");
            File.WriteAllLines(Path.Combine(stage,"settings.txt"),new[]{(volume/100.0).ToString(System.Globalization.CultureInfo.InvariantCulture),loop?"true":"false"},new UTF8Encoding(false));
            ready();
            Fs.Check(version==MusicVersion(dir),"音乐目录有变化，请重试。");
            Directory.CreateDirectory(backup);
            foreach(string file in (same?new string[0]:MusicFiles(dir)).Concat(new[]{settings}).Where(File.Exists)){
                File.Move(file,Path.Combine(backup,Path.GetFileName(file)));moved.Add(file);
            }
            foreach(string file in Directory.GetFiles(stage)){
                string target=Path.Combine(dir,Path.GetFileName(file));
                File.Move(file,target);added.Add(target);
            }
            return backup;
        }catch{
            foreach(string file in added)File.Move(file,Path.Combine(stage,Path.GetFileName(file)));
            foreach(string file in moved)File.Move(Path.Combine(backup,Path.GetFileName(file)),file);
            throw;
        }finally{
            try{Fs.Tree(stage);Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    void MusicDialog(){
        Fs.Check(!check,"检查模式不可修改音乐。");
        string dir=Path.Combine(engine.Game,@"BepInEx\plugins\5.0自定义主菜单音乐");
        string dll=Path.Combine(dir,"5.0自定义主菜单音乐.dll");
        Action ready=()=>{engine.Ready();Fs.Guard(dll);Fs.Check(File.Exists(dll),"请先安装并启用 5.0自定义主菜单音乐 插件。");};
        ready();
        var version=MusicVersion(dir);var tracks=MusicFiles(dir).ToList();
        string settings=Path.Combine(dir,"settings.txt");
        var lines=File.Exists(settings)?File.ReadAllLines(settings):new string[0];
        double level=0.65;
        if(lines.Length>0)Fs.Check(Double.TryParse(lines[0],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out level)&&level>=0&&level<=1,"settings.txt 音量格式无效。");
        var body=new StackPanel();var dialog=Popup("主菜单音乐",body,660);
        var list=new ListBox{Height=220,Background=Col("#192225"),Foreground=Col(white)};
        var loop=new CheckBox{Content="循环歌单",Foreground=Col(white),IsChecked=lines.Length<2||!String.Equals(lines[1].Trim(),"false",StringComparison.OrdinalIgnoreCase)};
        body.Children.Add(Txt("仅选择你有权使用的本地音乐。移除曲目只影响插件目录中的副本。"));
        body.Children.Add(list);
        Action<int> update=i=>{list.ItemsSource=tracks.Select((f,j)=>(j+1)+"    "+Path.GetFileName(f)).ToArray();list.SelectedIndex=Math.Min(i,tracks.Count-1);if(list.SelectedIndex>=0)list.ScrollIntoView(list.SelectedItem);};
        update(0);
        Action<int> move=delta=>{int i=list.SelectedIndex,j=i+delta;if(i<0||j<0||j>=tracks.Count)return;var path=tracks[i];tracks.RemoveAt(i);tracks.Insert(j,path);update(j);};
        var buttons=new WrapPanel{Margin=new Thickness(0,8,0,8)};
        buttons.Children.Add(Btn("添加音乐",()=>{
            var pick=new OpenFileDialog{Filter="音乐|*.mp3;*.wav;*.ogg",Multiselect=true};
            if(pick.ShowDialog(dialog)==true){tracks.AddRange(pick.FileNames);update(tracks.Count-1);}
        }));
        buttons.Children.Add(Btn("上移",()=>move(-1)));buttons.Children.Add(Btn("下移",()=>move(1)));
        buttons.Children.Add(Btn("移除",()=>{int i=list.SelectedIndex;if(i>=0){tracks.RemoveAt(i);update(i);}}));
        buttons.Children.Add(Btn("清空歌单",()=>{tracks.Clear();update(-1);}));
        body.Children.Add(buttons);body.Children.Add(loop);
        var volume=Percent(body,"音量",0,100,(int)Math.Round(level*100));
        body.Children.Add(Btn("备份并保存",()=>{
            if(MessageBox.Show(dialog,"曲目有变动时会重排插件目录中的 music- 文件。将更新 settings.txt。旧文件将移至 Tuner\\MusicBackups。"+(tracks.Count==0?"列表为空，将移出全部曲目。":"")+"继续吗？","主菜单音乐",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)dialog.DialogResult=true;
        }));
        if(dialog.ShowDialog()==true)WriteMusic(dir,version,tracks.ToArray(),(int)volume.Value,loop.IsChecked==true,ready);
    }
    async void WriteMusic(string dir,string version,string[] tracks,int volume,bool loop,Action ready){
        Wait(true,"正在校验曲目并备份原文件");
        try{
            string backup=await Task.Run(()=>SaveMusic(dir,Path.Combine(baseDir,"MusicBackups"),version,tracks,volume,loop,ready));
            Info("音乐设置已保存，重启游戏生效。原文件位于 "+backup);
        }catch(Exception ex){Fail(ex);}finally{Wait(false);}
    }
    Dictionary<string,int[]> moves=new Dictionary<string,int[]>();
    int[] Position(Tile t){return moves.ContainsKey(t.uid)?moves[t.uid]:new[]{t.x,t.y};}
    bool CanPlace(Tile t,int x,int y){
        if(x<0||y<0||x+t.w>d.cols||y+t.h>d.lines)return false;
        foreach(var other in d.tiles){
            if(other==t)continue;
            var pos=Position(other);
            if(x<pos[0]+other.w&&x+t.w>pos[0]&&y<pos[1]+other.h&&y+t.h>pos[1])return false;
        }
        return true;
    }
    void Board(){
        L("Intro").Text="仓库外层    "+d.cols+" × "+d.lines+"    拖到空位后预览。配件按保守尺寸估算。";
        if(d.tiles==null){AddHelp("无法核对当前角色仓库尺寸、模板或特殊槽位。");return;}
        var tools=new WrapPanel();
        tools.Children.Add(Btn("自动排列",()=>PreviewChanges(new{organize="sort"})));
        tools.Children.Add(Btn("合并堆叠",()=>PreviewChanges(new{organize="merge"})));
        tools.Children.Add(Btn("预览移动",Preview));
        tools.Children.Add(Btn("重置布局",()=>{moves.Clear();Render();}));
        Body.Children.Add(tools);
        const int unit=42;
        var board=new Canvas{Width=unit*d.cols,Height=unit*d.lines,Background=Col("#141D20"),AllowDrop=true,HorizontalAlignment=HorizontalAlignment.Left};
        for(int i=0;i<=d.cols;i++)board.Children.Add(new System.Windows.Shapes.Line{X1=i*unit,X2=i*unit,Y2=board.Height,Stroke=Col("#39484D")});
        for(int i=0;i<=d.lines;i++)board.Children.Add(new System.Windows.Shapes.Line{Y1=i*unit,Y2=i*unit,X2=board.Width,Stroke=Col("#39484D")});
        Tile dragging=null;Vector offset=new Vector();
        var cards=new Dictionary<Tile,Border>();
        foreach(var tile in d.tiles){
            var pos=Position(tile);
            var card=Card(Txt((tile.qty>1?tile.qty+"× ":"")+tile.title,12),2);
            card.Width=tile.w*unit-2;card.Height=tile.h*unit-2;card.Padding=new Thickness(3);card.Margin=new Thickness(0);
            card.ToolTip=tile.title+"    "+tile.w+" × "+tile.h+"    "+tile.uid;card.Cursor=Cursors.Hand;
            card.Background=Col(moves.ContainsKey(tile.uid)?"#675337":"#28414A");
            Canvas.SetLeft(card,pos[0]*unit+1);Canvas.SetTop(card,pos[1]*unit+1);board.Children.Add(card);cards[tile]=card;
            card.MouseLeftButtonDown+=(s,e)=>{
                var point=e.GetPosition(card);offset=new Vector(point.X,point.Y);dragging=tile;
                try{DragDrop.DoDragDrop(card,new DataObject("Workshop.Tile",tile.uid),DragDropEffects.Move);}
                finally{dragging=null;}
            };
        }
        board.Drop+=(s,e)=>{
            if(dragging==null)return;
            e.Handled=true;var pt=e.GetPosition(board)-offset;
            int x=(int)Math.Round(pt.X/unit),y=(int)Math.Round(pt.Y/unit);
            if(!CanPlace(dragging,x,y)){Info("目标位置已占用或超出仓库边界。");return;}
            var card=cards[dragging];
            if(x==dragging.x&&y==dragging.y)moves.Remove(dragging.uid);else moves[dragging.uid]=new[]{x,y};
            card.Background=Col(moves.ContainsKey(dragging.uid)?"#675337":"#28414A");
            Canvas.SetLeft(card,x*unit+1);Canvas.SetTop(card,y*unit+1);
            Status();Info("已移动 "+moves.Count+" 件，尚未写入。");
        };
        Body.Children.Add(new ScrollViewer{Content=board,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,AllowDrop=true});
    }
    void Render(){
        if(d==null)return;
        visiblePictures.Clear();B("Pictures").Content=onlinePictures?"关闭联网图":"开启实物图";
        Body.Children.Clear();total=0;V("Pager",false);
        V("Placeholder",Search.Text.Length==0);F<ScrollViewer>("Scroll").ScrollToTop();
        B("Only").Foreground=Col(only?mint:secondary);
        if(page=="仓库管理"){
            var batch=new WrapPanel();
            Action<string,bool> stage=(suffix,on)=>{
                int count=0;
                foreach(var f in Filtered().Where(x=>x.id.EndsWith(suffix)).ToList()){
                    Change(f.id,suffix=="Durability"?f.max.ToString(System.Globalization.CultureInfo.InvariantCulture):on?"开启":"关闭");count++;
                }
                Render();Info("已处理当前筛选的 "+count+" 项，预览后写入。");
            };
            batch.Children.Add(Btn("筛选项修至上限",()=>stage("Durability",true)));
            batch.Children.Add(Btn("标为战局发现",()=>stage("SpawnedInSession",true)));
            batch.Children.Add(Btn("取消战局发现",()=>stage("SpawnedInSession",false)));
            Body.Children.Add(batch);
        }
        if(page=="快捷方案")Presets();
        else if(page=="可视化仓库")Board();
        else if(page=="个性化")Personalize();
        else if(page=="战局统计")RaidList();
        else if(page=="物品模板")TemplateList();
        else if(page=="任务管理")QuestList();
        else if(page=="智能仓库")Materials();
        else if(page=="智能概览")Report();
        else if(page=="历史与还原")History();
        else if(page=="物品目录"||page=="物资邮件")Catalog();
        else if(page=="仓库移除")Removals();
        else{
            var rows=Filtered();total=rows.Count;
            L("Intro").Text=page=="仓库管理"?d.stash:total+" 项设置    ·    可按名称和配置字段搜索    ·    右侧箭头可重置单项";
            if(page=="藏身处设施")L("Intro").Text="下拉选择目标等级，或一键升满当前筛选结果（含所有分页）。预览并应用后生效。";
            if(current*pageSize>=total)current=0;
            if(page=="空间扩展")AddHelp("实验功能。将工坊目录下 Optional 文件夹导入模组库并启用，重读后可编辑。仅扩大现有网格，重启服务端生效。停用或撤销前务必先移出扩展区域的物品。");
            ProgressTools(rows);
            string last=null;
            foreach(var f in rows.Skip(current*pageSize).Take(pageSize)){
                if(last!=f.group){Head(f.group);last=f.group;}
                Row(f);
            }
            if(total==0)AddHelp("没有符合当前筛选条件的项目。");
        }
        if(look.theme=="浅色")Palette(Body);
        V("Pager",total>pageSize);
        L("Index").Text=(current+1)+"   /   "+Math.Max(1,(total+pageSize-1)/pageSize);
        B("Prev").IsEnabled=current>0;B("Next").IsEnabled=(current+1)*pageSize<total;
        Status();
    }
    void Change(string id,string val){
        var f=fields[id];
        if(val==f.value)draft.Remove(id);else draft[id]=val;
        Status();
    }
    void ProgressTools(List<Field> rows){
        var tools=new WrapPanel{Margin=new Thickness(0,0,0,10)};
        Action<string,Action> add=(name,action)=>{
            var button=Btn(name,action);button.Margin=new Thickness(0,0,8,4);tools.Children.Add(button);
        };
        if(page=="通行证与声望"){
            L("Intro").Text="只调整已选 PMC，奖励仍需在游戏中领取。所有联动变化请在预览中核对。";
            foreach(string hint in d.progressNotes??new string[0])AddHelp(hint);
            var balance=rows.FirstOrDefault(f=>f.group=="通用文件");
            if(d.passCost>=0 && balance!=null)add("补足通用文件",()=>{
                int currentValue;
                if(!Int32.TryParse(draft.ContainsKey(balance.id)?draft[balance.id]:balance.value,out currentValue)||currentValue<0){
                    Info("请先输入有效的通用文件余额。");return;
                }
                Change(balance.id,Math.Max(Math.Max(currentValue,Int32.Parse(balance.value)),d.passCost).ToString());
                Render();
            });
            if(fields.ContainsKey("p/characters.pmc.TarCoinBalance"))add("编辑 TarCoin",()=>Locate("仓库管理","TarCoinBalance"));
        }else if(page=="技能专精"){
            var skills=rows.Where(f=>f.tag=="技能点数").ToList();
            if(skills.Count>0)add("筛选技能升至 51 级 · "+skills.Count,()=>{
                foreach(var field in skills)Change(field.id,"5100");
                Render();Info("已暂存当前筛选的常规技能（含全部分页），不改变武器专精。");
            });
        }else if(page=="角色属性"||page=="玩家 Scav"){
            var status=rows.Where(f=>f.group=="生存状态"||f.group=="当前状态").ToList();
            if(status.Count>0)add("恢复筛选项至上限",()=>{
                foreach(var field in status)Change(field.id,field.max.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Render();
            });
            if(page=="玩家 Scav"){
                L("Intro").Text="编辑当前存档的玩家 Scav。重新生成角色时，游戏可能重置昵称和状态。";
                string cooldown="p/characters.pmc.Info.SavageLockTime";
                if(fields.ContainsKey(cooldown))add(draft.ContainsKey(cooldown)?"撤下冷却重置":"重置 Scav 冷却",()=>{
                    Change(cooldown,draft.ContainsKey(cooldown)?"关闭":"开启");Render();
                });
            }
        }
        if(tools.Children.Count>0)Body.Children.Add(tools);
    }
    void Row(Field f){
        var row=new DockPanel();var outer=Card(row);
        string val=draft.ContainsKey(f.id)?draft[f.id]:f.value;
        Action<string> set=null;
        var reset=Btn("\uE7A7",()=>{if(!only&&set!=null){set(f.value);return;}draft.Remove(f.id);double y=F<ScrollViewer>("Scroll").VerticalOffset;Render();F<ScrollViewer>("Scroll").ScrollToVerticalOffset(y);});
        reset.FontFamily=new FontFamily("Segoe MDL2 Assets");reset.ToolTip="还原为 "+f.value;reset.MinWidth=30;reset.Padding=new Thickness(4,0,4,0);Right(row,reset,32);
        if(f.group=="获取额度" && page=="通行证与声望")
            Right(row,Btn("恢复额度",()=>{set(f.max.ToString());}));
        Action mark=()=>{bool on=draft.ContainsKey(f.id);outer.BorderBrush=Col(on?"#B38851":"#2A3639");reset.Foreground=Col(on?mint:secondary);reset.IsEnabled=on;};
        if(f.kind=="bool"){
            var b=Btn(val,null);Action style=()=>{bool on=(string)b.Content=="开启";b.Foreground=Col(on?"#86E1BA":secondary);b.Background=Col(on?"#203D35":"#283236");};
            set=value=>{b.Content=value;Change(f.id,value);style();mark();};
            b.Click+=(o,e)=>{b.Content=(string)b.Content=="开启"?"关闭":"开启";Change(f.id,(string)b.Content);style();mark();};style();Right(row,b,100);
        }else if(f.kind=="enum"){
            var cb=new ComboBox{ItemsSource=f.options,SelectedItem=val};
            set=value=>cb.SelectedItem=value;
            cb.SelectionChanged+=(o,e)=>{if(cb.SelectedItem!=null){Change(f.id,(string)cb.SelectedItem);mark();}};Right(row,cb,150);
        }else{
            var tb=new TextBox{Text=val,TextAlignment=TextAlignment.Right,FontFamily=new FontFamily("Consolas"),FontSize=14};
            set=value=>tb.Text=value;
            tb.TextChanged+=(o,e)=>{Change(f.id,tb.Text.Trim());mark();};tb.GotKeyboardFocus+=(o,e)=>tb.SelectAll();Right(row,tb,128);
        }
        bool tc=f.id=="p/characters.pmc.TarCoinBalance";
        string caption=tc && f.original==null?"当前值  ":"原值  ";
        var orig=Txt(caption+(f.original??f.value),12,secondary);
        if(tc)orig.ToolTip="当前存档余额 "+f.value+"。原值取自当前角色首次未撤销的 TC 修改。右侧箭头只重置草稿。";
        orig.TextAlignment=TextAlignment.Right;Right(row,orig,118);
        string range=f.kind=="int"||f.kind=="float"?(f.min+" – "+f.max+(f.kind=="int"?"  整数":"")):"";
        var label=Label(f.title,String.Join("   ·   ",new[]{f.note,range}.Where(x=>!String.IsNullOrEmpty(x))));
        if(f.tpl!=null)Picture(row,f.tpl,f.icon);
        label.ToolTip=f.source;row.Children.Add(label);mark();Body.Children.Add(outer);
    }


    Window Popup(string title,StackPanel content,int width=470){
        var p=new Window{Title=title,Width=width,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Owner=w,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Foreground=w.Foreground,Background=w.Background,FontFamily=w.FontFamily,FontSize=14};
        content.Margin=new Thickness(22);p.Content=content;p.Resources.MergedDictionaries.Add(view.Resources);return p;
    }
    void Batch(){
        var list=Filtered().Where(f=>!String.IsNullOrEmpty(f.tag)).ToList();
        if(!list.Any()){Info("当前筛选条件下没有可批量设置的字段。");return;}
        if(page=="藏身处设施"){
            foreach(var f in list)Change(f.id,f.options.Last());
            Info("已将筛选出的 "+list.Count+" 个设施设为各自的最高等级，请预览并应用。");
            Render();return;
        }
        var box=new StackPanel();var dlg=Popup("批量修改当前筛选结果",box);
        var keys=new ComboBox{ItemsSource=list.Select(f=>f.tag).Distinct().ToList(),SelectedIndex=0};
        var val=new TextBox{Margin=new Thickness(0,10,0,10)};var toggle=new ComboBox{ItemsSource=new[]{"开启","关闭"},SelectedIndex=0,Margin=val.Margin};
        var desc=Txt("",13,secondary);
        Func<List<Field>> targets=()=>list.Where(f=>f.tag==(string)keys.SelectedItem).ToList();
        Action refresh=()=>{
            var target=targets();var f=target[0];bool flag=f.kind=="bool";
            val.Visibility=flag?Visibility.Collapsed:Visibility.Visible;toggle.Visibility=flag?Visibility.Visible:Visibility.Collapsed;
            desc.Text="匹配 "+target.Count+" 项"+(flag?"":"   ·   范围 "+f.min+" – "+f.max);val.Text=f.value;
        };
        keys.SelectionChanged+=(s,e)=>refresh();refresh();
        foreach(var ctrl in new FrameworkElement[]{keys,val,toggle,desc})box.Children.Add(ctrl);
        var ok=Btn("加入待应用列表",()=>{string str=val.IsVisible?val.Text.Trim():(string)toggle.SelectedItem;
            foreach(var f in targets())Change(f.id,str);dlg.Close();Render();},"Primary");ok.Margin=new Thickness(0,16,0,0);box.Children.Add(ok);dlg.ShowDialog();
    }
    string reportTab="概览";
    string valueSort="总价";
    readonly HashSet<Need> marked=new HashSet<Need>();
    readonly Dictionary<Need,Order> queued=new Dictionary<Need,Order>();
    bool Planned(Need n){return queued.ContainsKey(n)&&cart.Contains(queued[n]);}
    bool CanFill(Need n){return n.missing>0&&!Planned(n);}
    bool MaterialConflict(){
        return remove.Count>0 || draft.Keys.Any(k=>fields[k].page=="仓库管理"||fields[k].page=="藏身处设施")
            || cart.Any(x=>!queued.ContainsValue(x));
    }
    void Fill(IEnumerable<Need> selection){
        var list=selection.Where(CanFill).ToList();
        if(list.Count==0){Info("没有可补齐的缺料。");return;}
        if(MaterialConflict()){Info("请先应用或撤下手动添加、移除、仓库编辑和设施等级草稿，再补齐材料。");return;}
        foreach(var n in list){
            var order=new Order{id=n.id,qty=n.missing,fir=n.fir};
            cart.Add(order);queued[n]=order;marked.Remove(n);
        }
        Info("已暂存 "+list.Count+" 项。可在物品目录撤下，预览确认后才写入。");
        Render();
    }
    readonly string[] questStates="锁定 可接取 进行中 可交付 已完成 失败 失败后可重试 已标记失败 已过期 等待解锁".Split(' ');
    string focusQuest;
    void QuestList(){
        L("Intro").Text="仅修改已入档的固定任务   ·   未入档任务可查前后关系   ·   每次单独预览一项";
        var tasks=d.tasks??new QuestRow[0];
        var q=tasks.FirstOrDefault(x=>x.id==focusQuest);
        V("Filter",q==null);
        if(q!=null){
            var top=new DockPanel();
            Right(top,Btn("返回列表",()=>{focusQuest=null;Render();}));
            Right(top,Btn("查材料",()=>{focusQuest=null;Locate("智能仓库",q.title);}));
            top.Children.Add(Label(q.title+"    ·    "+q.state,q.trader+"    ·    "+q.id));
            Body.Children.Add(Card(top));
            if(q.fixedTask && q.code>=0 && !q.paid){
                var bar=new DockPanel();
                var choice=new ComboBox{ItemsSource=questStates,SelectedIndex=q.code,MinWidth=105};
                var sync=Btn("完成并同步奖励",()=>PreviewChanges(new{id=q.id,code=4,sync=true}),"Primary");
                sync.IsEnabled=q.code>=1&&q.code<=3;
                Right(bar,sync);
                Right(bar,Btn("仅改状态",()=>{
                    if(choice.SelectedIndex==q.code){Info("请先选择目标状态。");return;}
                    if(choice.SelectedIndex==4&&!Ask("仅标记已完成，不发奖励。之后不能再次补领，确定继续吗？"))return;
                    PreviewChanges(new{id=q.id,code=choice.SelectedIndex,sync=false});
                }));
                bar.Children.Add(choice);Body.Children.Add(Card(bar));
                AddHelp("同步会直接完成任务，跳过目标检查，不扣交付物。奖励直接进入仓库。仅改状态不结算奖励，也不重置目标计数。");
            }else AddHelp(q.paid?"已有完成记录，已锁定以防重复领取。工坊修改可在历史中撤销。":"未入档、重复任务、缺少模板或异常记录仅供查看。");
            Head("接取条件");
            if(q.conditions.Length==0)AddHelp("未列出接取条件。");
            foreach(var cond in q.conditions)AddHelp(cond);
            foreach(bool before in new[]{true,false}){
                string[] links=before?q.parents:q.children;
                Head((before?"前置任务":"后续任务")+"    "+links.Length);
                foreach(string id in links){
                    string key=id;
                    var link=tasks.FirstOrDefault(x=>x.id==key);
                    if(link==null){AddHelp(key);continue;}
                    var row=new DockPanel();
                    Right(row,Btn("查看",()=>{focusQuest=key;Render();}));
                    row.Children.Add(Label(link.title+"    ·    "+link.state,key));
                    Body.Children.Add(Card(row));
                }
            }
            Head("完成奖励   ·   模板清单，实际写入以预览为准");
            if(q.rewards.Length==0)AddHelp("未列出奖励。");
            foreach(var reward in q.rewards)AddHelp(reward);
            return;
        }
        var rows=tasks.Where(x=>Matches(x.state,x.title+" "+x.id+" "+x.trader)).ToList();
        total=rows.Count;if(current*pageSize>=total)current=0;
        Head("匹配 "+total+" 项    ·    可按状态筛选，点击详情查看任务链与奖励");
        if(total==0)AddHelp("没有匹配的任务，请检查筛选条件、所选角色和本地任务表。");
        foreach(var x in rows.Skip(current*pageSize).Take(pageSize)){
            string key=x.id;
            var line=new DockPanel();
            Right(line,Btn("详情",()=>{focusQuest=key;Render();}));
            Right(line,Txt(x.state,13,x.code==2||x.code==3?mint:secondary),96);
            line.Children.Add(Label(x.title,x.trader+"    ·    "+key));
            Body.Children.Add(Card(line));
        }
    }
    string templateId;
    async void OpenTemplate(Item item){
        Wait(true,"正在核对物品模板");
        try{
            var info=await Task.Run(()=>Call(new{cmd="template",who=d.who,fp=d.fp,id=item.id}));
            if(info.fields.Length==0){Info("此物品没有受支持的属性。");return;}
            foreach(var f in info.fields)fields[f.id]=f;
            templateId=item.id;Render();
        }catch(Exception ex){Fail(ex);}finally{Wait(false);}
    }
    void TemplateList(){
        L("Intro").Text="实验功能 · 仅在服务端内存生效，影响所有使用同款物品的角色";
        V("Filter",templateId==null);
        if(!d.runtime){AddHelp("请导入并启用本版 Optional 扩展后重读。升级前备份 settings.json，保留已有设置。");return;}
        if(templateId!=null){
            var back=new DockPanel();
            Right(back,Btn("返回列表",()=>{templateId=null;Render();}));
            back.Children.Add(Label(d.catalog.First(x=>x.id==templateId).name,templateId));
            Body.Children.Add(Card(back));
            AddHelp("调整后重启服务端。堆叠、医疗资源和最大耐久只允许提高，还原前先整理超出原版上限的物品。");
            foreach(var field in fields.Values.Where(f=>f.page=="物品模板"&&f.id.StartsWith("settings/items."+templateId+".")))Row(field);
            return;
        }
        var rows=d.catalog.Where(x=>x.cat!="货币" && x.cat!="仅供查询" && Matches(x.cat,x.id+" "+x.name+" "+x.keyword)).ToList();
        total=rows.Count;if(current*pageSize>=total)current=0;
        Head("可查询 "+total+" 种 · 按当前模板实际字段提供编辑项");
        foreach(var item in rows.Skip(current*pageSize).Take(pageSize)){
            var bar=new DockPanel();var selected=item;
            Right(bar,Btn("属性",()=>OpenTemplate(selected)));
            if(draft.Keys.Any(k=>k.StartsWith("settings/items."+item.id+".")))Right(bar,Txt("待应用",13,mint));
            bar.Children.Add(Label(item.name,item.cat+" · "+item.id));Body.Children.Add(Card(bar));
        }
    }
    void Materials(){
        L("Intro").Text="当前存档的材料预留   ·   先分带勾需求，同等条件任务优先   ·   不含随身装备";
        var report=d.materials;
        if(report==null){AddHelp("请先选择可读取的角色，并在智能概览检查库存。");return;}
        var rows=report.rows.Where(x=>Matches(x.kind,x.name+" "+x.source+" "+x.id)&&(!only||x.missing>0)).ToList();
        var issues=report.issues.Where(x=>(Groups.SelectedIndex==0||Groups.SelectedIndex==3)&&
            (x.title+" "+x.detail).IndexOf(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToList();
        total=rows.Count+issues.Count;if(current*pageSize>=total)current=0;
        var bar=new DockPanel();
        var list=rows.Where(CanFill).ToList();
        Right(bar,Btn("待添加",()=>Page("物品目录")));
        var all=Btn("补齐筛选 "+list.Count,()=>Fill(list));all.IsEnabled=list.Count>0;Right(bar,all);
        var selected=Btn("补齐选中",()=>Fill(rows.Where(n=>marked.Contains(n))));
        Right(bar,selected);
        Action update=()=>{int count=list.Count(n=>marked.Contains(n));selected.IsEnabled=count>0;selected.Content="补齐选中 "+count;};
        update();
        bar.Children.Add(Txt("缺料 "+rows.Count(x=>x.missing>0)+"   ·   待核对 "+issues.Count,13,mint,true));
        Body.Children.Add(Card(bar));
        AddHelp("补齐仅暂存当前筛选下的缺料（含其他分页），不交任务、不升级设施。手动核对项不参与预留和补齐。");
        if(total==0)AddHelp("没有符合条件的记录。只统计已接任务交付和设施下一级。");
        int start=current*pageSize;
        foreach(var n in rows.Skip(start).Take(pageSize)){
            var line=new DockPanel();
            var checkBox=new CheckBox{IsChecked=marked.Contains(n),IsEnabled=CanFill(n),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
            var item=n;
            checkBox.Click+=(s,e)=>{if(checkBox.IsChecked==true)marked.Add(item);else marked.Remove(item);update();};
            line.Children.Add(checkBox);
            if(Planned(n))Right(line,Btn("撤下",()=>{cart.Remove(queued[item]);queued.Remove(item);Render();}));
            else if(CanFill(n))Right(line,Btn("补齐",()=>Fill(new[]{item})));
            Right(line,Txt((Planned(n)?"待添加 ":n.missing>0?"缺 ":"已齐")+(n.missing>0?n.missing.ToString("N0"):""),14,n.missing>0&&!Planned(n)?"#F2B26D":mint,true));
            line.Children.Add(Label(n.name+(n.fir?"   ·   战局中找到":"")+"    "+n.allocated.ToString("N0")+" / "+n.required.ToString("N0"),n.kind+"    ·    "+n.source+"    ·    "+n.id));
            Body.Children.Add(Card(line));
        }
        foreach(var issue in issues.Skip(Math.Max(0,start-rows.Count)).Take(Math.Min(pageSize,Math.Max(0,start+pageSize-rows.Count))))
            Body.Children.Add(Card(Label("手动核对   ·   "+issue.title,issue.detail)));
    }
    void Report(){
        L("Intro").Text="当前角色的已读取存档   ·   不含未应用草稿   ·   点击重读可更新";
        var report=d.overview;
        if(report==null){AddHelp(String.IsNullOrEmpty(d.who)?"请先选择一个已初始化的角色。":"无法读取概览，请核对存档和模板。");return;}
        var tabs=new WrapPanel();
        foreach(string name in new[]{"概览","存档体检","仓库估值"}){
            string target=name;
            var b=Btn(name=="存档体检"?name+"  "+report.issues.Length:name,()=>{
                reportTab=target;current=0;suppressed=true;Groups.SelectedIndex=0;Search.Clear();suppressed=false;Render();
            });
            b.Margin=new Thickness(0,0,8,10);b.Foreground=Col(name==reportTab?mint:secondary);
            tabs.Children.Add(b);
        }
        Body.Children.Add(tabs);
        V("Filter",reportTab=="仓库估值");
        if(reportTab=="概览"){
            Head("角色与进度");
            for(int i=0;i<report.summary.Length;i++){
                if(i==3)Head("仓库价值");
                Body.Children.Add(Card(Txt(report.summary[i],14,i>=3?mint:white,true)));
            }
            if(d.materials!=null)Body.Children.Add(Btn("智能仓库    ·    缺料 "+d.materials.rows.Count(n=>n.missing>0)+" 项    ·    手动核对 "+d.materials.issues.Length+" 项",()=>Page("智能仓库")));
            AddHelp("体检发现 "+report.issues.Length+" 条待核对记录。统计缺失时显示 — 。估值仅计算有报价的仓库物品。");
            return;
        }
        if(reportTab=="存档体检"){
            AddHelp("仅检查等级经验、任务编号、商人忠诚值格式、物品关系、堆叠与主仓库基础占格。折叠与配件尺寸请在游戏内核对。");
            total=report.issues.Length;if(current*pageSize>=total)current=0;
            if(total==0)Head("已检查项目未发现异常");
            foreach(var issue in report.issues.Skip(current*pageSize).Take(pageSize))
                Body.Children.Add(Card(Label(issue.title,issue.detail)));
            return;
        }
        AddHelp("含仓库与箱包，不含随身装备、安装配件和装填弹药。定位可查看容器路径，不会勾选移除。GP 币计入物品。无报价不计入合计。");
        var rows=report.values.Where(v=>(Groups.SelectedIndex<=0||v.cat==(string)Groups.SelectedItem||
            (Groups.SelectedIndex==3&&v.unit==0)) && (v.name+" "+v.id).IndexOf(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToList();
        total=rows.Count;if(current*pageSize>=total)current=0;
        var bar=new DockPanel();
        foreach(string sort in new[]{"数量","单价","总价"}){
            string key=sort;
            Right(bar,Btn((sort==valueSort?"↓ ":"")+sort,()=>{valueSort=key;current=0;Render();}));
        }
        bar.Children.Add(Txt("已知小计  ₽ "+rows.Sum(v=>v.amount).ToString("N0")+"    ·    "+total+" 种",14,mint,true));
        Body.Children.Add(Card(bar));
        if(total==0)AddHelp(report.values.Length==0?"没有可估值的记录，请核对体检结果。":"当前条件没有匹配项。");
        foreach(var v in rows.OrderByDescending(x=>valueSort=="数量"?x.qty:valueSort=="单价"?x.unit:x.amount).Skip(current*pageSize).Take(pageSize)){
            var line=new DockPanel();
            string tid=v.id;
            Right(line,Btn("定位",()=>Locate("仓库移除",tid)));
            if(fields.Values.Any(f=>f.page=="仓库管理"&&f.tpl==tid))
                Right(line,Btn("编辑",()=>Locate("仓库管理",tid)));
            Right(line,Txt(v.unit==0?"无报价":"₽ "+v.amount.ToString("N0"),14,v.unit==0?secondary:mint,true));
            line.Children.Add(Label(v.name+"   × "+v.qty.ToString("N0"),v.source+(v.unit==0?"":"  ₽ "+v.unit.ToString("N0"))+"    ·    "+v.id));
            Body.Children.Add(Card(line));
        }
    }
    void Presets(){
        L("Intro").Text="可叠加方案，也可逐项微调。后选的方案会覆盖同一项的待应用值。";
        var top=new DockPanel();
        Right(top,Btn("载入方案",LoadPlan,null));Right(top,Btn("保存方案",SavePlan,null));
        top.Children.Add(Label("本地规则  ·  "+d.fields.Count(f=>!f.id.StartsWith("p/"))+" 项","自定义方案只保存待应用的服务端设置，不包含角色和物品。"));
        Body.Children.Add(Card(top,16));
        Head("快捷方案");
        var desc=new Dictionary<string,string>{{"快速成交","新报价成交率上下限设为 100%，不强制结算旧单"},{"免费维修","商人维修倍率归零，关闭随机耐久损失"},{"完整快速回保","返还率及配件保留率 100%，等待 60 秒"},{"满耐久报价","提高新生成商品的成色范围至满值"},{"开放常规交易","解锁已有常规商人，不修改对话权限"},{"提升商人关系","忠诚度调至上限，低于 2 的好感提升至 2"},{"无损修复","仓库与箱包中的装备恢复至现有耐久上限"},{"轻松搜刮","散落和容器物资翻倍，保留搜刮标记"},{"新手练习","降低 AI 数量与难度，关闭首领"},{"首领挑战","开启战局中的首领选项"},{"慢速探索","将游戏时间倍率调至 2"},{"保留装备","关闭死亡时的装备和任务物品丢失"},{"省心保险","提高返还率，缩短保险返还时间"},{"极速建造","建造与制作时间调到 30 秒"},{"晴日出击","只保留晴天天气权重"},{"恢复状态","离线免费治疗，补满水分、能量与生命值"}};
        var grid=new UniformGrid{Columns=3,Margin=new Thickness(0,0,-10,0)};
        int num=0;
        foreach(var kv in d.presets){
            num++;var preset=kv;
            var b=Btn("",()=>{foreach(var edit in preset.Value)Change(edit.Key,edit.Value);Info("已选择「"+preset.Key+"」。数值与当前一致的项目会自动跳过。");},null);
            b.Margin=new Thickness(0,0,10,10);b.Height=96;b.Padding=new Thickness(14,9,14,8);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Background=Col("#192326");b.BorderBrush=Col("#2D3B40");
            var v=new StackPanel();var line=new DockPanel();
            var plus=Txt("＋",18,mint);Right(line,plus);
            line.Children.Add(Txt(num.ToString("00")+"    "+kv.Key,15,white,true));v.Children.Add(line);
            var help=Txt(desc[kv.Key],12,secondary);help.TextWrapping=TextWrapping.Wrap;help.LineHeight=19;help.Margin=new Thickness(0,4,0,0);help.Height=38;
            v.Children.Add(help);b.Content=v;grid.Children.Add(b);
        }
        Body.Children.Add(grid);
        AddHelp("SPT 启动时会校验数据库。工坊仅编辑角色、configs 和可选扩展设置，旧版数据库修改可在「历史与还原」中单独撤销。");
    }
    void SavePlan(){
        var values=draft.Where(k=>!k.Key.StartsWith("p/")&&!k.Key.StartsWith("settings/")).ToDictionary(k=>k.Key,k=>k.Value);
        Fs.Check(values.Count>0,"请先调整服务端规则。角色数值和物品不写入方案。");
        var panel=new StackPanel();var dlg=Popup("保存自定义方案",panel);
        var name=new TextBox{Text="我的方案 "+DateTime.Now.ToString("MMdd-HHmmss"),Margin=new Thickness(0,12,0,16)};
        panel.Children.Add(Txt("保存 "+values.Count+" 项到工坊的 Plans 目录"));panel.Children.Add(name);
        panel.Children.Add(Btn("保存",()=>{
            string filename=name.Text.Trim()+".sptplan";Fs.Name(filename);
            string path=Fs.Safe(baseDir,"Plans\\"+filename);Fs.Guard(path);Directory.CreateDirectory(Path.GetDirectoryName(path));
            Fs.Check(!Fs.Exists(path),"已存在同名方案，请换一个名字。");Fs.Write(path,values);dlg.Close();Info("已保存 "+filename);},"Primary"));
        dlg.ShowDialog();
    }
    void LoadPlan(){
        var dlg=new OpenFileDialog{Title="载入工坊方案",Filter="SPT 方案|*.sptplan",InitialDirectory=Directory.Exists(baseDir+"\\Plans")?baseDir+"\\Plans":baseDir};
        if(dlg.ShowDialog(w)!=true)return;
        var plan=Fs.Read<Dictionary<string,string>>(dlg.FileName);
        Fs.Check(plan.Count>0 && plan.All(x=>fields.ContainsKey(x.Key)&&!x.Key.StartsWith("p/")&&x.Value!=null&&x.Value.Length<48),"方案包含不支持或不匹配的字段。");
        foreach(var kv in plan)Change(kv.Key,kv.Value);Info("已载入 "+plan.Count+" 个设置。请预览确认。");
    }
    bool onlinePictures;
    readonly SemaphoreSlim requests=new SemaphoreSlim(4);
    readonly Dictionary<string,BitmapSource> pictures=new Dictionary<string,BitmapSource>();
    readonly Dictionary<string,Task<BitmapSource>> loading=new Dictionary<string,Task<BitmapSource>>();
    readonly HashSet<string> misses=new HashSet<string>();
    readonly List<Action> visiblePictures=new List<Action>();
    static BitmapSource DecodeIcon(Stream stream){
        var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
        image.DecodePixelWidth=154;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
    }
    BitmapSource LocalImage(string path){
        BitmapSource seen;if(pictures.TryGetValue(path,out seen))return seen;
        try{
            Fs.Guard(path);var info=new FileInfo(path);
            if(!info.Exists || info.Length>1048576)return null;
            using(var stream=File.OpenRead(path))return pictures[path]=DecodeIcon(stream);
        }catch(Exception){return null;}
    }
    static BitmapSource FetchImage(string id){
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[0-9a-f]{24}\z"))return null;
        try{
            var q=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://assets.tarkov.dev/"+id+"-base-image.png");
            q.AllowAutoRedirect=false;q.Timeout=6000;q.ReadWriteTimeout=6000;q.UserAgent="SPT-Workshop/3.3.0";
            q.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var reply=(System.Net.HttpWebResponse)q.GetResponse()){
                if(reply.StatusCode!=System.Net.HttpStatusCode.OK || reply.ContentLength>1048576)return null;
                using(var source=reply.GetResponseStream())using(var data=new MemoryStream()){
                    var buf=new byte[8192];int n;
                    while((n=source.Read(buf,0,buf.Length))>0){if(data.Length+n>1048576)return null;data.Write(buf,0,n);}
                    if(data.Length<32)return null;
                    var bytes=data.GetBuffer();
                    if(BitConverter.ToString(bytes,0,8)!="89-50-4E-47-0D-0A-1A-0A")return null;
                    for(int off=16;off<=20;off+=4){
                        int side=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes,off));
                        if(side<=0||side>2048)return null;
                    }
                    data.Position=0;return DecodeIcon(data);
                }
            }
        }catch(Exception){return null;}
    }
    async Task<BitmapSource> RequestImage(string id,Image target){
        await requests.WaitAsync();
        try{
            if(!onlinePictures||!target.IsLoaded)return null;
            var pic=await Task.Run(()=>FetchImage(id));
            if(pic==null)misses.Add(id);
            else{
                if(pictures.Count>=320)pictures.Clear();
                pictures[id]=pic;
            }
            return pic;
        }finally{requests.Release();}
    }
    void ShowImage(Image img,BitmapSource bmp,string note){
        img.Source=bmp;img.Opacity=1;
        var placeholder=img.Parent as Grid;
        if(placeholder!=null && placeholder.Children.Count==2 && placeholder.Children[0] is TextBlock)
            placeholder.Children[0].Visibility=Visibility.Collapsed;
        img.ToolTip=new ToolTip{Content=new StackPanel{Children={new Image{Source=bmp,Width=160,Height=106,Stretch=Stretch.Uniform},
            new TextBlock{Text=note,Foreground=Col("#F2DFC6"),HorizontalAlignment=HorizontalAlignment.Center,FontSize=12}}},Background=Col("#202B2E"),BorderBrush=Col("#485C60")};
    }
    async void LoadImage(Image img,string id){
        if(!onlinePictures||misses.Contains(id))return;
        try{
            BitmapSource value;
            if(!pictures.TryGetValue(id,out value)){
                Task<BitmapSource> work;
                if(!loading.TryGetValue(id,out work))loading[id]=work=RequestImage(id,img);
                value=await work;
                if(loading.ContainsKey(id)&&loading[id]==work)loading.Remove(id);
            }
            if(onlinePictures&&img.IsLoaded&&value!=null)ShowImage(img,value,"物品参考图 · Tarkov.dev");
        }catch(Exception){misses.Add(id);}
    }
    void Picture(DockPanel row,string id,string icon,bool popup=false){
        if(id==null||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[0-9a-f]{24}\z"))return;
        var img=new Image{Stretch=Stretch.Uniform,Margin=new Thickness(3)};
        var frame=new Border{Background=Col("#313D40"),Width=popup?108:68,Height=popup?74:46,CornerRadius=new CornerRadius(5),Child=img,Margin=new Thickness(0,0,13,0)};
        DockPanel.SetDock(frame,Dock.Left);row.Children.Add(frame);
        var custom=LocalImage(Path.Combine(baseDir,"Icons",id+".png"));
        if(custom!=null){ShowImage(img,custom,"本地物品图");return;}
        BitmapSource category=null;
        if(icon!=null && System.Text.RegularExpressions.Regex.IsMatch(icon,@"\A[0-9a-f]{24}\.png\z"))
            category=LocalImage(Path.Combine(engine.Game,@"SPT_Runtime\SPT_Data\images\handbook",icon));
        if(category!=null){ShowImage(img,category,"物品分类图");img.Opacity=.77;}
        else{frame.Child=null;frame.Child=new Grid{Children={Txt("   暂无图",11,secondary),img}};}
        if(!onlinePictures)return;
        bool started=false;
        Action activate=()=>{
            if(started || !img.IsLoaded || !img.IsVisible || !onlinePictures)return;
            if(!popup){
                var scroll=F<ScrollViewer>("Scroll");
                if(!scroll.IsAncestorOf(img))return;
                double y=img.TranslatePoint(new Point(0,0),scroll).Y;
                if(y>scroll.ActualHeight+40 || y < -90)return;
            }
            started=true;LoadImage(img,id);
        };
        if(!popup)visiblePictures.Add(activate);
        img.Loaded+=(s,e)=>activate();
    }
    void SwitchPictures(){
        if(!onlinePictures&&!Ask("开启本次使用的联网实物图？\n\n将按需向 assets.tarkov.dev 请求可见物品的模板 ID 对应的图片。不会上传存档、角色名或本地路径。图片仅在内存中保留，网络不可用或缺图时仍可用分类图。"))return;
        onlinePictures=!onlinePictures;misses.Clear();Render();
    }
    void ResetOrders(){
        moves.Clear();marked.Clear();queued.Clear();draft.Clear();cart.Clear();mailCart.Clear();remove.Clear();mailText=defaultText;mailHours=48;
    }
    object Mail(){return mailCart.Count==0?null:new{text=mailText,hours=mailHours,items=mailCart};}
    object Query(string cmd,string digest=null,object task=null){
        return new{cmd,who=d.who,fp=d.fp,values=draft,cart,remove,mail=Mail(),digest,task};
    }
    void Letter(){
        var line=new DockPanel();
        var hours=new ComboBox{ItemsSource=new[]{"24 小时","48 小时","72 小时","7 天","30 天"},SelectedIndex=Array.IndexOf(new[]{24,48,72,168,720},mailHours)};
        hours.SelectionChanged+=(sender,args)=>{if(hours.SelectedIndex>=0){mailHours=new[]{24,48,72,168,720}[hours.SelectedIndex];Status();}};
        Right(line,hours,104);Right(line,Txt("领取期限",12,secondary));
        var body=new TextBox{Text=mailText,MaxLength=240,ToolTip="邮件正文，最多 240 字，添加附件后可预览"};
        body.TextChanged+=(sender,args)=>{mailText=body.Text;Status();};
        line.Children.Add(body);
        var head=new DockPanel{Margin=new Thickness(0,0,0,9)};
        Right(head,Btn("重置邮件",()=>{
            if((UnattachedLetter || mailCart.Any()) && Ask("仅清空这封邮件的正文、期限设置和附件？")){
                mailCart.Clear();mailText=defaultText;mailHours=48;Render();
            }
        }));
        Right(head,Btn("随机补给",()=>{
            var pool=d.catalog.Where(i=>String.IsNullOrEmpty(i.reason)&&new[]{"急救包","食物","饮品","贵重品","针剂","电子产品","医疗物资","收藏玩偶"}.Contains(i.cat)).OrderBy(i=>Guid.NewGuid()).Take(3).ToList();
            if(!pool.Any()){Info("当前资料库没有匹配的补给物资。");return;}
            foreach(var gift in pool)mailCart.Add(new Order{id=gift.id,qty=1});
            Render();
        },null));
        head.Children.Add(Label("系统来信    /    "+mailCart.Count+" 组附件","先写正文，再从下方添加附件。随机补给会追加三件物品，可逐项撤下。"));
        var panel=new StackPanel();panel.Children.Add(head);panel.Children.Add(line);
        Body.Children.Add(Card(panel));
    }
    void Catalog(){
        bool mail=page=="物资邮件";var basket=mail?mailCart:cart;
        if(String.IsNullOrEmpty(d.stash)){L("Intro").Text="请先创建并选择可编辑的 PMC。";return;}
        L("Intro").Text=mail?"给所选 PMC 留一封离线系统邮件，启动游戏后领取。发信时不占仓库格。":d.stash;
        if(mail)Letter();
        var choices=d.catalog.Where(i=>Matches(i.cat,i.name+" "+i.cat+" "+i.id+" "+i.keyword)).ToList();total=choices.Count;
        if(current*pageSize>=total)current=0;
        if(basket.Any()){
            var basketHead=new DockPanel();
            Right(basketHead,Btn(mail?"清空附件":"清空待添加",()=>{if(Ask("撤下这页所有待添加物品？")){basket.Clear();Render();}}));
            basketHead.Children.Add(Txt(mail?"邮件附件":"待添加物品",13,mint,true));
            Body.Children.Add(basketHead);
            foreach(var order in basket){
                var item=d.catalog.First(i=>i.id==order.id);var line=new DockPanel();
                Right(line,Btn("撤下",()=>{basket.Remove(order);Render();}));
                Picture(line,item.id,item.icon);
                line.Children.Add(Txt(item.name+"    × "+order.qty.ToString("N0")+(order.fir?"    战局内发现":""),13,mint));Body.Children.Add(Card(line));
            }
        }
        Head("匹配 "+total+" 种    /    可"+(mail?"附加 ":"添加 ")+choices.Count(i=>String.IsNullOrEmpty(i.reason))+" 种    ·    "+(mail?"单封邮件最多 80 堆":"仅使用底部完整空行，按上限拆堆")+"    ·    "+(onlinePictures?"缺图时显示分类图":"当前显示本地图片和分类图"));
        foreach(var x in choices.Skip(current*pageSize).Take(pageSize)){
            var item=x;var r=new DockPanel();bool allowed=String.IsNullOrEmpty(x.reason);
            var add=Btn(allowed?(mail?"＋ 附件":"＋ 添加"):"仅查询",()=>OrderItem(item,mail),null);
            add.IsEnabled=allowed;Right(r,add,90);
            var star=Btn(pins.stars.Contains(x.id)?"★":"☆",null);star.Padding=new Thickness(0);star.MinWidth=28;
            star.ToolTip="收藏到 Ctrl+K";star.Click+=(s,e)=>{Pin(x.id);star.Content=pins.stars.Contains(x.id)?"★":"☆";};
            Right(r,star,32);
            Right(r,Txt(x.cat,12,secondary),96);Picture(r,x.id,x.icon);
            var label=Label(x.name,allowed?(x.w+" × "+x.h+" 格    ·    单堆上限 "+x.stack.ToString("N0")+(String.IsNullOrEmpty(x.note)?"":"    ·    "+x.note)):x.reason);
            label.ToolTip=x.id;label.Children[0].SetValue(FrameworkElement.ToolTipProperty,x.name+"\n"+x.id);
            r.Children.Add(label);Body.Children.Add(Card(r));
        }
    }
    void OrderItem(Item item,bool mail){
        var panel=new StackPanel();var dlg=Popup(mail?"添加邮件附件":"添加仓库物品",panel,525);
        var top=new DockPanel();Picture(top,item.id,item.icon,true);
        top.Children.Add(Label(item.name,"单堆上限 "+item.stack.ToString("N0")+"，超出后自动拆堆。"));
        panel.Children.Add(top);
        var tb=new TextBox{Text=item.cat=="货币"?item.stack.ToString():"1",Margin=new Thickness(0,15,0,12)};
        var fir=new CheckBox{Content="标记为战局内发现",Foreground=Col(white),Visibility=item.cat=="货币"?Visibility.Collapsed:Visibility.Visible};
        panel.Children.Add(tb);panel.Children.Add(fir);
        var ok=Btn(mail?"加入邮件附件":"加入待应用列表",()=>{
            int qty;int limit=mail?80:300;Fs.Check(int.TryParse(tb.Text.Trim(),out qty)&&qty>0&&qty<=(long)item.stack*limit,"请输入正整数，单次最多 "+limit+" 堆。");
            (mail?mailCart:cart).Add(new Order{id=item.id,qty=qty,fir=fir.IsChecked==true});dlg.Close();Render();},"Primary");
        ok.Margin=new Thickness(0,18,0,0);panel.Children.Add(ok);dlg.ContentRendered+=(s,e)=>{tb.Focus();tb.SelectAll();};dlg.ShowDialog();
    }
    void Removals(){
        L("Intro").Text="删除整件或整堆，含配件和容器内容。只减少数量请到「仓库管理」。装备栏不参与。";
        var choices=d.stock.Where(i=>(!only||remove.Contains(i.uid))&&Matches(i.cat,i.name+" "+i.id+" "+i.pos)).ToList();
        total=choices.Count;if(current*pageSize>=total)current=0;
        Head("匹配 "+total+" 组    ·    已选 "+remove.Count+" 组    ·    确认前请核对预览中的全部内容");
        foreach(var x in choices.Skip(current*pageSize).Take(pageSize)){
            var r=new DockPanel();var item=x;bool active=remove.Contains(x.uid);
            var b=Btn(active?"撤下":"移除",()=>{
                double offset=F<ScrollViewer>("Scroll").VerticalOffset;
                if(active)remove.Remove(item.uid);
                else{
                    if(item.children>0&&!Ask("选择移除「"+item.name+"」及其 "+item.children+" 项配件或内容物？\n\n预览会列出每一项，确认写入后才生效。"))return;
                    remove.Add(item.uid);
                }
                Render();F<ScrollViewer>("Scroll").ScrollToVerticalOffset(offset);
            },null);
            b.Foreground=Col(active?mint:"#FAB6AA");b.IsEnabled=String.IsNullOrEmpty(x.reason);Right(r,b,86);
            Right(r,Txt("× "+x.qty.ToString("N0"),13,secondary),86);
            Picture(r,x.id,x.icon);
            r.Children.Add(Label(x.name,x.pos+(x.children>0?"    ·    内含 "+x.children+" 项":"")+(b.IsEnabled?"":"    ·    "+x.reason)));
            var box=Card(r);if(active)box.BorderBrush=Col("#C47859");Body.Children.Add(box);
        }
    }
    void History(){
        L("Intro").Text="以下显示仍可追溯的批次。同一批次中的角色和服务端规则可分开撤销。";
        if(!String.IsNullOrEmpty(d.warning))AddHelp(d.warning);
        if(d.pending){
            AddHelp("检测到尚未完成的文件操作。请退出游戏、启动器和服务端，再在本页恢复。");
            Body.Children.Add(Btn("处理上次中断",()=>Undo("recovery",false),"Primary"));return;
        }
        if(d.databaseFiles!=null && d.databaseFiles.Length>0){
            var repair=new DockPanel();
            Right(repair,Btn("仅还原数据库",()=>Undo("database",true),"Primary"));
            repair.Children.Add(Label("修复 SPT 数据库校验失败","还原旧版修改的 "+d.databaseFiles.Length+" 个数据库文件，保留 configs 设置与角色进度。"));
            Body.Children.Add(Card(repair));
            AddHelp(String.Join("  ·  ",d.databaseFiles));
        }
        foreach(string n in new[]{"服务端","角色"}){
            var r=new DockPanel();bool server=n=="服务端";int count=d.history.Count(x=>x.side==n);string target=server?"rules":d.who;
            if(server){
                var all=Btn("还原全部规则",()=>Undo(target,true),null);all.IsEnabled=count>0;Right(r,all);
            }else Right(r,Btn("查看存档备份",()=>openSaves(SelectedUser),null));
            var one=Btn("撤销最近一次",()=>Undo(target,false),null);one.IsEnabled=count>0;Right(r,one);
            r.Children.Add(Label(n+"   ·   "+count+" 次",server?"只还原本工具改动过的服务端规则。":"有新进度时可在「模组管理 → 还原与存档」中选择还原点。"));Body.Children.Add(Card(r));
        }
        AddHelp("还原前会逐个核对文件。文件被游戏或其他工具改写后，工坊会停止覆盖。还原规则不会撤销已经结算的物品或任务奖励。");
        if(!d.history.Any()){Head("尚无已应用的修改");return;}
        foreach(var x in d.history){
            var r=new DockPanel();Right(r,Txt(x.count+" 项  /  "+x.files+" 个文件",12,mint));r.Children.Add(Label(x.side+"     "+x.when,x.info));Body.Children.Add(Card(r));
        }
    }
    async void Undo(string side,bool whole){
        if(PendingCount>0){Info("请先处理修改和邮件草稿。");return;}
        string desc=side=="database"?"仅撤销旧版工坊的数据库修改，保留配置和角色进度":side=="recovery"?"处理上次中断操作":side=="rules"?(whole?"还原本工具对服务端的全部改动":"撤销最近一次服务端修改"):"撤销当前角色最近一次工坊修改";
        if(!Ask("确认"+desc+"？\n\n请先退出游戏、启动器和服务端。遇到外部改动时会停止写入。"))return;
        Wait(true,"正在核对并还原");
        try{
            await Task.Run(()=>Call(new{cmd=side=="database"?"restore_database":side=="recovery"?"recover":"undo",who=d.who??"",side,whole},true,null,side=="recovery"));
        }catch(Exception ex){Wait(false);Fail(ex);if(File.Exists(baseDir+"\\pending.json"))Load("");return;}
        Wait(false);Load(d.who??"","已完成操作。");
    }
    Window Review(Data plan){
        var box=new StackPanel();var dialog=Popup("预览修改",box,780);
        box.Children.Add(Label("确认 "+plan.changes.Length+" 项修改  ·  "+plan.count+" 个文件",plan.character?"角色  "+d.users[d.who]+"    ·    添入 "+plan.stacks+" 堆    ·    移除 "+plan.removed+" 项（含配件）    ·    邮件 "+plan.mailed+" 堆":"左侧为当前值，右侧为待写入值。"));
        var stack=new StackPanel();var sv=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Min(340,SystemParameters.WorkArea.Height-275),Margin=new Thickness(0,15,0,12)};
        foreach(var change in plan.changes){
            var r=new DockPanel();Right(r,Txt(change.@new,13,mint,true),133);Right(r,Txt("→",13,secondary),20);
            Right(r,Txt(change.old,13,secondary),88);
            var title=Txt(change.name,13,change.name.StartsWith("移除")||change.name.Contains("└")?"#F8B9AB":white);
            title.TextWrapping=TextWrapping.Wrap;
            r.Children.Add(title);r.ToolTip=change.file;stack.Children.Add(Card(r,10));
        }
        box.Children.Add(sv);
        var explain=Txt(plan.character?"将先为当前角色创建一个小型存档还原点，相同内容不会重复备份。只修改列表所示的规则和角色数据。":"只修改列表所示服务端规则。撤销记录保存改动片段，不复制游戏目录。",13,secondary);
        explain.TextWrapping=TextWrapping.Wrap;explain.LineHeight=21;box.Children.Add(explain);
        var panel=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        panel.Children.Add(Btn("返回编辑",()=>dialog.Close()));
        var ok=Btn("确认写入",()=>dialog.DialogResult=true,"Primary");ok.Margin=new Thickness(12,0,0,0);
        panel.Children.Add(ok);box.Children.Add(panel);return dialog;
    }
    void Preview(){PreviewChanges(null);}
    async void PreviewChanges(object task){
        if(moves.Count>0){
            if(task!=null||PendingCount!=moves.Count){Info("仓库移动需要单独应用，请先重置布局或清除其他草稿。");return;}
            task=new{moves};
        }else if(task!=null && PendingCount>0){Info("请先应用或清空其他草稿，此操作需要单独预览。");return;}
        if(queued.Keys.Any(Planned)&&MaterialConflict()){Info("补齐材料请与手动增删、仓库编辑和藏身处升降级分开应用。");return;}
        if(UnattachedLetter && !Ask("这封邮件没有附件。继续应用其他修改将丢弃邮件草稿，确认继续？"))return;
        Wait(true,"正在验证修改和还原记录");
        try{
            Data plan=await Task.Run(()=>Call(Query("preview",null,task)));
            Wait(false);
            if(Review(plan).ShowDialog()!=true)return;
            Wait(true,"正在写入并逐项校验");
            await Task.Run(()=>Call(Query("apply",plan.digest,task),true,plan.character?d.who:null));
            string recipient=d.who;
            ResetOrders();stale=true;
            Page(page);
            Wait(false);Load(recipient,"已写入 "+plan.changes.Length+" 项修改。下次启动 SPT 时生效，可在「历史与还原」中撤销。");
        }catch(Exception ex){Wait(false);Fail(ex);if(File.Exists(baseDir+"\\pending.json"))Load("");}
    }


    internal void Verify(Action<string> frame){
        Fs.Check(check,"非检查模式不可执行检查");
        Set(Call(new{cmd="load",who=""}));
        Fs.Check(!d.pending,"有未处理的中断");
        foreach(var name in menu.Keys.ToArray()){
            Page(name);
            if(name=="快捷方案")frame("studio");
            if(name=="角色属性")frame("character");
            if(name=="物品目录")frame("catalog");
            if(name=="物资邮件")frame("mail");
            if(name=="仓库移除")frame("remove");
        }
        var target=d.fields.First(x=>x.id=="weather/acceleration");
        Change(target.id,target.value=="2"?"3":"2");
        Page("时间与天气");frame("draft");
        var plan=Call(Query("preview"));
        Fs.Check(plan.changes.Length>0 && plan.digest!=null,"预览验证失败");
        w.ShowInTaskbar=false;w.ShowActivated=false;w.Opacity=0;w.Show();
        var review=Review(plan);review.Opacity=0;review.ShowActivated=false;review.Show();review.UpdateLayout();review.Close();w.Hide();
        File.WriteAllText(Path.Combine(home,@"checks\editor.txt"),"Fields="+d.fields.Length+", catalog="+d.catalog.Length+", preset count="+d.presets.Count+", preview changes="+plan.changes.Length);
    }
 }
}
