// Compiled only into checks/IntegratedTests.exe and run in a disposable fixture.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
namespace Harbor {
    class SingleWindowTest {
        [STAThread]
        static int Main(){
            Console.OutputEncoding=new UTF8Encoding(false);
            bool owner;
            using(var gate=new Mutex(true,@"Local\SPTLocalManager-48982",out owner)){
                if(!owner)return 2;
                var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                application.DispatcherUnhandledException+=(s,e)=>{
                    Console.Error.WriteLine(e.Exception);e.Handled=true;application.Shutdown(1);
                };
                application.Dispatcher.BeginInvoke(new Action(()=>App.Exercise(application)));
                return application.Run();
            }
        }
    }
    partial class App {
        async Task TestAdoptions(Row[] targets,string root){
            var archives=targets.Select(row=>{
                string path=Path.Combine(root,row.P.Title+".zip");
                using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create))
                using(var writer=new StreamWriter(zip.CreateEntry("BepInEx/plugins/"+row.P.Title).Open()))writer.Write("replacement");
                return path;
            }).Reverse().ToArray();
            await ApplyAdoptions(targets,archives);
        }
        async Task CheckModList(string parent){
            string src=Path.Combine(parent,"archive-input");
            Directory.CreateDirectory(src);
            for(int i=0;i<14;i++){
                string path=Path.Combine(src,"ListMod"+i.ToString("00")+".dll");
                File.WriteAllText(path,"test");
                e.Import(path,"client");
            }
            Reload();
            w.Opacity=0;w.Height=580;w.Show();w.UpdateLayout();
            var list=Find<StackPanel>("Rows");
            var scroll=Find<ScrollViewer>("ListScroll");
            scroll.ScrollToVerticalOffset(310);w.UpdateLayout();
            double y=scroll.VerticalOffset;
            var cards=list.Children.OfType<Border>().ToArray();
            var contents=cards.Select(b=>b.Child).ToArray();
            Fs.Check(y>0 && choices.Count==14,"scroll fixture failed");
            var log=Path.Combine(e.Game,"BepInEx","LogOutput.log");
            Directory.CreateDirectory(Path.GetDirectoryName(log));
            File.WriteAllText(log,"ordinary entry\nNo Assemblies found in path test");
            Fs.Check(LogHints(log).Length==1&&Diagnostics().Contains("No Assemblies"),"diagnostic log");
            File.Delete(log);
            var target=rows[5];
            choices[target].IsChecked=true;choices[rows[6]].IsChecked=true;
            await ApplyRows(new[]{target},true);
            w.UpdateLayout();
            Fs.Check(target.Active && scroll.VerticalOffset==y && cards[5].Child!=contents[5],"single row toggle reset scroll");
            for(int i=0;i<cards.Length;i++)if(i!=5)
                Fs.Check(cards[i]==list.Children[i] && cards[i].Child==contents[i],"unrelated row recreated");
            Fs.Check(BatchTargets(true).Single()==rows[6] && BatchTargets(false).Single()==target,"mixed selection");
            await ApplyRows(BatchTargets(true),true);
            Fs.Check(rows.Count(r=>r.Active)==2 && SelectedRows().Length==2,"batch enable mismatch");
            await ApplyRows(BatchTargets(false),false);
            w.UpdateLayout();
            Fs.Check(rows.All(r=>!r.Active) && scroll.VerticalOffset==y,"batch disable reset scroll");
            Find<TextBox>("Search").Text="ListMod1";
            SelectVisible(true);
            Fs.Check(SelectedRows().Length==4 && SelectedRows().All(r=>r.P.Title.StartsWith("ListMod1")),"filtered select all");
            SelectVisible(false);
            Fs.Check(SelectedRows().Length==0 && !B("BatchOn").IsEnabled,"clear selection");
            Find<TextBox>("Search").Clear();
            string plugins=Path.Combine(e.Game,@"BepInEx\plugins");
            for(int i=0;i<16;i++)File.WriteAllText(Path.Combine(plugins,"Manual"+i.ToString("00")+".dll"),"fixture");
            filter=4;Reload();w.UpdateLayout();
            scroll.ScrollToVerticalOffset(260);w.UpdateLayout();
            y=scroll.VerticalOffset;
            cards=list.Children.OfType<Border>().ToArray();
            contents=cards.Select(b=>b.Child).ToArray();
            Fs.Check(y>0 && choices.Count==16,"manual fixture");
            var manual=outside[5];var neighbour=outside[6];
            choices[neighbour].IsChecked=true;UpdateSelection();
            Fs.Check(B("BatchAdopt").IsEnabled && !BatchTargets(true).Any(),"manual selection leaked to toggle");
            await TestAdoptions(new[]{manual},src);w.UpdateLayout();
            Fs.Check(filter==4 && manual.Active && !manual.Manual && scroll.VerticalOffset==y && SelectedRows().Single()==neighbour,"manual scroll or selection lost");
            for(int i=0;i<cards.Length;i++)if(i!=5)
                Fs.Check(list.Children.Contains(cards[i]) && cards[i].Child==contents[i],"manual neighbour recreated");
            Find<TextBox>("Search").Text="Manual1";SelectVisible(true);
            Fs.Check(SelectedRows().Length==6,"filtered manual select");
            await TestAdoptions(SelectedRows(),src);w.UpdateLayout();
            Fs.Check(filter==4 && Find<TextBox>("Search").Text=="Manual1" && list.Children.Count==0 && outside.Count==9,"manual empty search");
            filter=0;Find<TextBox>("Search").Clear();w.UpdateLayout();
            var mixed=outside.First();
            choices[mixed].IsChecked=true;choices[manual].IsChecked=true;UpdateSelection();
            Fs.Check(BatchTargets(false).Single()==manual && !BatchTargets(true).Any(),"mixed adoption");
            var old=list.Children.OfType<Border>().Single(b=>b.Tag==mixed);
            var child=old.Child;
            await TestAdoptions(new[]{mixed},src);
            Fs.Check(list.Children.Contains(old) && old.Child!=child && mixed.Active && SelectedRows().Single()==manual,"inline adoption");
            filter=4;Render();SelectVisible(true);
            await TestAdoptions(SelectedRows(),src);
            Fs.Check(outside.Count==0 && choices.Count==0 && T("EmptyTitle").Text=="没有未接管的模组" && e.Scan().Count(r=>r.Active)==16,"manual completion");
            var states=e.Scan().ToDictionary(x=>x.P.Id,x=>x.Active);
            states[manual.P.Id]=false;e.ApplySet(states);
            Fs.Check(!e.Inspect(manual.P).Active,"set application");
            e.RestoreOriginal(manual.P.Id);
            Fs.Check(File.ReadAllText(Path.Combine(plugins,manual.P.Parts.Single().Name))=="fixture","original restore");
            string folder=Path.Combine(home,"Optional");
            string extra=Path.Combine(folder,"unexpected.dll");
            File.WriteAllText(extra,"fixture");
            bool denied=false;
            try{e.Import(folder);}catch(Exception){denied=true;}
            Fs.Check(denied,"unrelated files in Optional accepted");
            File.Delete(extra);
            var rules=e.Import(folder);
            Fs.Check(rules.Parts.Single().Area=="server"&&!e.Inspect(rules).Active,"bundled rules import");
            e.Change(new[]{rules.Id},true);
            Fs.Check(File.Exists(Path.Combine(e.Runtime,@"user\mods\SPTWorkshop.Rules\settings.json")),"rules deployment");
            e.Change(new[]{rules.Id},false);
            e.Retire(rules.Id,true);
            filter=0;Render();w.Hide();
            Console.WriteLine("PASS manual adoption scroll, untouched neighbours, filtered batch, mixed selection and empty state");
            Console.WriteLine("PASS stable scroll, unchanged neighbours, mixed batch toggles and filtered selection");
        }
        internal static async void Exercise(Application app){
            var ui=new App();
            int result=1;
            try{
                string parent=Path.GetDirectoryName(ui.home);
                Fs.Check(Path.GetFileName(parent).StartsWith("工坊 首次运行 ") && File.ReadAllText(Path.Combine(parent,@"首发 游戏\BepInEx\plugins\sptushonka\SPTushonka.Core.dll"))=="fixture","mock fixture required");
                Console.WriteLine("Initializing fixture");
                ui.Init();
                Console.WriteLine("Opening editor");
                Fs.Check(ui.e.Game==Path.Combine(parent,"首发 游戏") && !File.Exists(Path.Combine(ui.home,"SPT-Tuner.exe")),"wrong test path");
                ui.w.ShowInTaskbar=false;ui.w.ShowActivated=false;
                await ui.CheckModList(parent);
                ui.B("Workshop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int tick=0;tick<150 && ui.EditorBusy;tick++)await Task.Delay(100);
                Fs.Check(ui.studio!=null && !ui.EditorBusy && ui.editing,"editor failed to initialize");
                var instance=ui.studio;
                var id=new string('a',24)+".json";
                Fs.Check(instance.SelectedUser==id,"expected mock profile missing");
                var save=Path.Combine(ui.e.ProfileDir,id);
                string before=Fs.Digest(save);
                ui.e.BackupAll("启动前备份");
                Fs.Check(ui.e.ComparePoint(ui.e.Points().First(x=>x.File==id)).Contains("TarCoin")||ui.e.ComparePoint(ui.e.Points().First(x=>x.File==id)).Contains("变化区块    无"),"profile comparison");
                Fs.Check(ui.e.CleanAutomatic(false)==0,"unexpected cleanup");
                Console.WriteLine("Staging changes");
                instance.StageFixture();
                ui.B("ModMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Fs.Check(!ui.editing && ui.DraftCount==4,"draft, item cart or mail lost");
                ui.B("Workshop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Fs.Check(ui.studio==instance && ui.DraftCount==4 && Application.Current.Windows.Count==1,"not a shared window");
                Console.WriteLine("PASS same window preserves settings and item cart, no separate tuner present");
                await instance.ApplyFixture();
                Fs.Check(Fs.Digest(save)!=before,"fixture not written");
                ui.OpenSaves(id);
                Fs.Check(ui.PlayerId()==id && ui.page==2 && ui.points.Count==1 && ui.points[0].Hash==before,"backup missing from recovery");
                Console.WriteLine("PASS shared manager lock, profile write and pre-edit backup available on recovery page");
                ui.SwitchMode(true);
                await instance.UndoFixture();
                Fs.Check(Fs.Digest(save)==before && !ui.e.TunerInterrupted && !ui.e.Interrupted,"undo incomplete");
                Console.WriteLine("PASS independent profile and server undo from same application");
                result=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{
                Console.WriteLine("Closing fixture");
                ui.preview=true;
                app.Shutdown(result);
            }
        }
    }
    internal partial class Studio {
        internal void StageFixture(){
            Page("可视化仓库");
            Fs.Check(d.tiles!=null&&d.cols>0,"layout");
            Fs.Check(FindAll("可视化").Any(x=>x.page=="可视化仓库"),"global search");
            Fs.Check(ReleaseVersion(@"{""tag_name"":""v3.4.1""}").Minor==4,"version parsing");
            SetLook(new Appearance{theme="浅色"},false);
            Page("个性化");
            SetLook(new Appearance{zoom=105},false);
            Fs.Check(view.LayoutTransform.Value.M11==1.05,"zoom");
            SetLook(new Appearance(),false);
            string root=Path.Combine(Path.GetTempPath(),Fs.Id());
            string dir=Path.Combine(root,"playlist");
            Directory.CreateDirectory(dir);
            try{
                string first=Path.Combine(dir,"music-001-a.wav"),second=Path.Combine(root,"b.ogg");
                File.WriteAllText(first,"fixture1");File.WriteAllText(second,"fixture2");
                string stamp=MusicVersion(dir);
                string copy=SaveMusic(dir,root,stamp,new[]{second,first},42,false,()=>{});
                Fs.Check(File.Exists(Path.Combine(copy,"music-001-a.wav"))&&File.ReadAllText(MusicFiles(dir)[0])=="fixture2"&&File.ReadAllText(second)=="fixture2","music order");
                Fs.Check(File.ReadAllLines(Path.Combine(dir,"settings.txt")).SequenceEqual(new[]{"0.42","false"}),"music settings");
                string onlySettings=SaveMusic(dir,root,MusicVersion(dir),MusicFiles(dir),22,true,()=>{});
                Fs.Check(Directory.GetFiles(onlySettings).Length==1&&MusicFiles(dir).Length==2,"volume update copied tracks");
                bool refused=false;
                try{SaveMusic(dir,root,stamp,new string[0],0,true,()=>{});}catch(Exception){refused=true;}
                Fs.Check(refused&&MusicFiles(dir).Length==2,"stale playlist");
            }finally{Directory.Delete(root,true);}
            d.raids=new[]{new RaidEntry{net=1,title="PMC"},new RaidEntry{net=-2,title="Scav"},new RaidEntry{title="PMC"}};
            Page("战局统计");
            Fs.Check(total==3,"raid chart");
            d.raids=null;
            Page("通行证与声望");
            Fs.Check(d.passCost==7 && Filtered().Count==3,"season information missing");
            Page("玩家 Scav");
            Fs.Check(Filtered().Count==12,"scav health fields missing");
            Page("技能专精");
            Fs.Check(Filtered().Count==2 && Filtered().All(f=>f.tag=="技能点数"),"skill filter failed");
            Page("任务管理");
            Fs.Check(d.tasks.Length==1 && d.tasks[0].code==2 && d.tasks[0].fixedTask,"quest table missing");
            focusQuest="task";Render();
            var taskPreview=Call(Query("preview",null,new{id="task",code=4,sync=true}));
            Fs.Check(taskPreview.stacks==1 && PendingCount==0,"quest preview failed");
            Page("智能仓库");
            Fs.Check(d.materials.rows.Length==1 && d.materials.rows[0].missing==100,"incorrect material demand");
            Fill(d.materials.rows);Fill(d.materials.rows);
            Fs.Check(cart.Count==1 && cart[0].qty==100 && !cart[0].fir,"repeated material order");
            Page("物品目录");
            Fs.Check(PendingCount==1,"lost pending materials");
            ResetOrders();
            Page("智能概览");
            Fs.Check(d.overview!=null,"overview missing");
            reportTab="存档体检";Render();
            reportTab="仓库估值";Render();
            Groups.SelectedIndex=3;Render();
            reportTab="概览";
            Page("物资邮件");
            mailText="附件待选";
            Status();
            Fs.Check(PendingCount==1 && !B("Preview").IsEnabled && B("Clear").IsEnabled && Mail()==null,"unattached draft was lost or sendable");
            ResetOrders();
            Fs.Check(PendingCount==0,"letter reset left a draft");
            Page("角色属性");
            Change("p/characters.pmc.Info.Level","3");
            Change("weather/acceleration","3");
            cart.Add(new Order{id="5449016a4bdc2d6f028b456f",qty=1100000});
            mailCart.Add(new Order{id="5449016a4bdc2d6f028b456f",qty=888});
            Page("物资邮件");
            Status();
        }
        internal async Task ApplyFixture(){
            Fs.Check(!check && Count==4 && page=="物资邮件","wrong shared page");
            var plan=await Task.Run(()=>Call(Query("preview")));
            Fs.Check(plan.character && plan.stacks==2 && plan.mailed==1,"missing changes");
            await Task.Run(()=>Call(Query("apply",plan.digest),true,d.who));
            Set(await Task.Run(()=>Call(new{cmd="load",who=d.who})));
            Fs.Check(Count==0 && d.history.Length==2 && d.stock.Length==2,"history excluded applied batch");
            Page("智能概览");
            reportTab="仓库估值";Render();
            Search.Text="卢布";
            Locate("仓库管理",d.stock.First().id);
            Fs.Check(Filtered().Count>0,"failed to find stack");
            Locate("仓库移除",d.stock.First().id);
            Fs.Check(total==2 && Count==0,"locate changed selection");
            Page("智能概览");
            Fs.Check(Search.Text=="卢布","lost overview filter");
            Page("仓库移除");
            remove.Add(d.stock.First().uid);
            plan=await Task.Run(()=>Call(Query("preview")));
            Fs.Check(plan.removed==1 && plan.mailed==0,"incorrect deletion or stale mail");
            ResetOrders();
            Fs.Check(Count==0,"fixture did not clear staged removal");
            Console.WriteLine("PASS mail with independent attachments, draft reset and removal preview");
        }
        internal async Task UndoFixture(){
            foreach(var side in new[]{d.who,"rules"}){
                await Task.Run(()=>Call(new{cmd="undo",who=d.who,side,whole=false},true));
            }
        }
    }
}
