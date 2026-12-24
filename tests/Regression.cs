using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace Harbor {
 static class Regression {
    static int count;
    static void OK(bool yes,string msg){
        if(!yes)throw new Exception("FAILED: "+msg);
        count++;Console.WriteLine("PASS  "+msg);
    }
    static void Refuse(Action act,string msg){
        try{act();}catch(IOException){OK(true,msg);return;}
        throw new Exception("accepted "+msg);
    }
    static void Put(string file,string v="demo"){
        Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,v);
    }
    static void Fake(string game){
        foreach(string f in new[]{"EscapeFromTarkov.exe",@"SPT_Runtime\Server.exe",@"SPT_Runtime\Launcher.exe",@"BepInEx\plugins\sptushonka\SPTushonka.Core.dll"})Put(Path.Combine(game,f));
    }
    static string Archive(string root,string name,params string[] entries){
        string path=Path.Combine(root,name+".zip");
        using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create))
            foreach(string entry in entries)using(var writer=new StreamWriter(zip.CreateEntry(entry).Open()))writer.Write("replacement");
        return path;
    }
    static void ManualMods(string root){
        string game=root+@"\manual-game",home=root+@"\manual-tool";
        Fake(game);Directory.CreateDirectory(home);
        var engine=Install.ValidateAt(home,game,null);
        string server=game+@"\SPT_Runtime\user\mods",client=game+@"\BepInEx\plugins";
        string left=server+@"\Shared",right=client+@"\Shared",single=client+@"\Single.dll";
        Put(left+@"\Server.dll");Put(left+@"\config.json","custom");
        Put(right+@"\Nested\Client.dll");Put(single);
        Put(server+@"\order.json");Put(server+@"\README.txt");Put(client+@"\images\not-a-mod.png");
        Put(game+@"\BepInEx\config\Shared.cfg","separate");
        string before=Fs.Identity(left),second=Fs.Identity(right);
        var list=engine.External(engine.Scan());
        var pair=list.Single(r=>r.P.Category=="双端");
        OK(list.Count==2 && pair.P.Count==3 && list.All(r=>r.Manual && r.Problem==null)
            && !engine.Scan().Any(),"read-only manual discovery groups matching folders and filters non-mod files");
        engine.Emergency();
        OK(Fs.Identity(left)==before && Fs.Identity(right)==second && File.Exists(single),"unmanaged files survive emergency disable");
        var one=list.Single(r=>r.P.Category=="客户端");
        string both=Archive(root,"Shared-original","user/mods/Shared/Server.dll","BepInEx/plugins/Shared/Nested/Client.dll",
            "BepInEx/config/Shared.cfg","user/mods/Shared/new.json");
        string loose=Archive(root,"single-original","Single.dll");
        Refuse(()=>engine.AdoptBatch(new[]{pair},new string[0]),"original archive required");
        Refuse(()=>engine.AdoptBatch(new[]{pair},new[]{single}),"raw DLL cannot adopt");
        Refuse(()=>engine.AdoptBatch(new[]{pair},new[]{loose}),"wrong archive refused");
        File.Move(single,single+".old");Put(single);
        Refuse(()=>engine.AdoptBatch(new[]{pair,one},new[]{both,loose}),"stale batch refused");
        OK(!engine.Scan().Any(),"stale manual selection registers nothing");
        Refuse(()=>engine.AdoptBatch(new[]{one},new[]{loose}),"replaced manual DLL refused after scan");
        File.Move(left+@"\Server.dll",root+@"\oldServer.dll");
        Put(left+@"\Server.dll");
        Refuse(()=>engine.AdoptBatch(new[]{pair},new[]{both}),"same-size DLL replaced inside a manual folder refused");
        pair=engine.External(engine.Scan(),"Shared").Single();
        OK(pair.P.Category=="双端" && pair.P.Count==3,"targeted rescan checks both loaders");
        before=Fs.Identity(left);second=Fs.Identity(right);
        engine.FailAt=2;
        Refuse(()=>engine.AdoptBatch(new[]{pair},new[]{both}),"interrupted archive adoption");
        engine.FailAt=-1;
        OK(!engine.Interrupted && !engine.Scan().Any() && Fs.Identity(left)==before && Fs.Identity(right)==second &&
            File.ReadAllText(left+@"\Server.dll")=="demo","failed replacement restores originals");
        engine.AdoptBatch(new[]{pair},new[]{both});
        var adopted=engine.Scan().Single();
        OK(adopted.Active && Fs.Identity(left)!=before && Fs.Identity(right)!=second &&
            File.ReadAllText(left+@"\Server.dll")=="replacement" && File.ReadAllText(right+@"\Nested\Client.dll")=="replacement" &&
            File.ReadAllText(game+@"\BepInEx\config\Shared.cfg")=="replacement" && File.Exists(left+@"\new.json") &&
            File.ReadAllText(left+@"\config.json")=="custom" && engine.External(engine.Scan()).Count==1 &&
            File.ReadAllText(Path.Combine(home,"AdoptBackup",adopted.P.Id,@"server\Shared\Server.dll"))=="demo",
            "archive adoption replaces conflicts, preserves extras and backs up originals");
        before=Fs.Identity(left);second=Fs.Identity(right);
        Refuse(()=>engine.AdoptBatch(new[]{pair},new[]{both}),"same mod cannot be adopted twice");
        var ids=new[]{adopted.P.Id};
        engine.FailAt=1;
        Refuse(()=>engine.Change(ids,false),"interrupted adopted mod disable rolls back");
        engine.FailAt=-1;
        OK(Fs.Identity(left)==before && Fs.Identity(right)==second,"both manual sides recovered together");
        engine.Change(ids,false);
        OK(!Directory.Exists(left) && !Directory.Exists(right) && File.Exists(single)
            && !File.Exists(game+@"\BepInEx\config\Shared.cfg"),"adopted disable includes packaged settings");
        Put(left+@"\foreign.dll");
        var conflict=engine.External(engine.Scan()).Single(x=>x.P.Title=="Shared");
        Refuse(()=>engine.AdoptBatch(new[]{conflict},new[]{both}),"conflicting unowned folder is not adopted");
        Directory.Move(left,root+@"\parked");
        engine.Change(ids,true);
        OK(Fs.Identity(left)==before && Fs.Identity(right)==second && File.ReadAllText(left+@"\config.json")=="custom",
            "adopted pair re-enabled with its original config");
        engine.AdoptBatch(new[]{engine.External(engine.Scan()).Single()},new[]{loose});
        OK(engine.Scan().Count(r=>r.Active)==2 && !engine.External(engine.Scan()).Any(),"loose client DLL adopted");
        Put(server+@"\Unsupported\mod.dll");Put(server+@"\Unsupported\setup.exe");Put(server+@"\BadLayout.dll");
        var problems=engine.External(engine.Scan());
        OK(problems.Count==2 && problems.All(r=>r.Problem!=null),"unsupported scripts and misplaced server DLL flagged");
        Refuse(()=>engine.AdoptBatch(new[]{problems.First()},new[]{both}),"unsafe entry cannot be adopted");
    }
    public static void Main(){
        string root=Fs.Safe(AppDomain.CurrentDomain.BaseDirectory,"cases-"+Fs.Id().Substring(0,8));
        Fs.Check(!Fs.Exists(root),"test folder exists");
        Directory.CreateDirectory(root);
        try{
        ManualMods(root);
        string g=root+@"\新 游戏 [甲] #1",h=root+@"\工具 版本 β",b=root+@"\游戏 B";
        Directory.CreateDirectory(h);Fake(g);Fake(b);
        Refuse(()=>Install.ValidateAt(h,@"C:game",null),"drive-relative binding refused");
        Refuse(()=>Install.ValidateAt(h,@"\game",null),"root-relative binding refused");
        Refuse(()=>Install.ValidateAt(h,root+@"\..\游戏 B",null),"unresolved parent path refused");
        Refuse(()=>Install.ValidateAt(g+@"\tools",g,null),"app inside game refused");
        Refuse(()=>Install.ValidateAt(root,g,null),"game inside app refused");
        Refuse(()=>Install.ValidateAt(g,g,null),"same root refused");
        Refuse(()=>Install.ValidateAt(h,b,new string('0',48)),"incorrect installation rejected");
        var e=Install.ValidateAt(h,g,null);Install.Save(e);var pin=e.InstallKey;
        Refuse(()=>Fs.Write(Path.Combine(h,"game.json"),"duplicate"),"existing configuration not overwritten");
        OK(!Directory.EnumerateFiles(h,"*.tmp").Any(),"failed record write leaves no temporary files");
        OK(Install.Open(h,true).Game==g && Install.Pin(h)==pin,"Unicode selection persisted with NTFS identities");
        OK(!Directory.Exists(e.Runtime+@"\user") && !e.External(e.Scan()).Any(),"fresh empty game accepted with no writes");
        var raw=root+@"\压缩 内容\套装";
        Put(raw+@"\BepInEx\plugins\Alpha.dll");Put(raw+@"\SPT_Runtime\user\mods\Server Pack\A.dll");Put(raw+@"\BepInEx\config\新.cfg");
        var mod=e.Import(raw);var ids=new[]{mod.Id};e.Change(ids,true);
        OK(e.Scan().Single().Active && File.Exists(e.Runtime+@"\user\mods\Server Pack\A.dll"),"missing target folders created only on deploy");
        string prior=g;g=root+@"\移 动后 Ω";
        Directory.Move(prior,g);
        Refuse(()=>Install.Open(h,true),"stale game path refused");
        Fake(prior);
        Refuse(()=>Install.Open(h,true),"different install reusing old path refused");
        Refuse(()=>e.Validate(),"directory replaced during live session refused");
        Refuse(()=>Install.ValidateAt(h,b,pin),"other same-version install cannot inherit old library");
        e=Install.ValidateAt(h,g,pin);Install.Save(e);
        e=Install.Open(h,true);
        OK(e.Game==g && e.Scan().Single().Active,"same-volume game rename preserves deployed identity");
        var saved=File.ReadAllBytes(h+@"\game.json");
        File.Delete(h+@"\game.json");
        Refuse(()=>Install.Open(h,true),"missing config detected");
        OK(Install.Pin(h)==pin,"installation pin survives missing config");
        Refuse(()=>Install.ValidateAt(h,b,Install.Pin(h)),"missing config cannot redirect existing records");
        e=Install.ValidateAt(h,g,Install.Pin(h));Install.Save(e);
        string moved=root+@"\重命名后的工具";Directory.Move(h,moved);h=moved;e=Install.Open(h,true);
        e.Change(ids,false);
        OK(!e.Scan().Single().Active && !File.Exists(g+@"\BepInEx\plugins\Alpha.dll"),"moved tool still withdraws renamed game installation");
        var pkg=e.Get(mod.Id);
        e.Change(ids,true);
        Fs.Write(e.Pending,new Journal{Label="pending",Steps=pkg.Parts.Select(u=>new Step{PackId=pkg.Id,Enable=true,Key=u.Key,Relative=u.Relative}).ToList()});
        var conflict=e.Stored(pkg,pkg.Parts.First());
        Put(conflict,"outside");
        Refuse(()=>e.Recover(),"late rollback conflict refused before first move");
        OK(e.Interrupted && pkg.Parts.All(x=>Fs.Exists(e.Target(x))) && File.ReadAllText(conflict)=="outside","conflict leaves every component and foreign file intact");
        File.Delete(conflict);e.Recover();
        OK(!e.Interrupted && !e.Scan().Single().Active,"interrupted deployment retried after conflict removed");
        var tuner=h+@"\Tuner\pending.json";Put(tuner,"{}");
        Refuse(()=>e.Change(ids,true),"tuner pending blocks mod writes");
        Refuse(()=>e.CheckWorkshop(),"tuner pending blocks game launch");
        File.Delete(tuner);
        var name="0123456789abcdef01234567.json";var other="001111111111111111111111.json";
        var profile=Path.Combine(e.ProfileDir,name);
        Put(profile,"before");Put(Path.Combine(e.ProfileDir,other),"other");
        var snap=e.Backup(name,"manual");
        Put(Path.Combine(e.Saves,Fs.Id(),"info.json"),"broken");
        string broken=Fs.Id();Put(Path.Combine(e.Library,broken,"manifest.json"),"broken");
        OK(e.Scan().Count(x=>x.Blocked)==1 && e.Scan().Count==2,"invalid manifest does not hide remaining mods");
        e.Isolate(broken);
        OK(e.Scan().Count==1 && File.ReadAllText(Directory.GetFiles(Path.Combine(h,"Quarantine"),"manifest.json",SearchOption.AllDirectories).Single())=="broken","quarantine keeps bad manifest without touching game");
        Refuse(()=>e.Isolate(pkg.Id),"healthy mod cannot be quarantined");
        Put(Path.Combine(e.Archive,Fs.Id(),"manifest.json"),"broken");
        e.Retire(mod.Id,true);
        OK(e.Archived().Count(x=>x.Blocked)==1 && e.Archived().Count==2,"corrupt archive does not hide healthy archives");
        e.Retire(mod.Id,false);
        OK(e.Points().Count==1 && e.InvalidPoints==1,"invalid metadata isolated from healthy snapshots");
        Put(profile,"");
        e.RestoreSave(snap.Id);
        OK(File.ReadAllText(profile)=="before" && File.ReadAllText(Path.Combine(e.ProfileDir,other))=="other","zero-byte current save can be restored without touching other users");
        File.Delete(profile);e.RestoreSave(snap.Id);
        OK(File.ReadAllText(profile)=="before","missing profile file reconstructed");
        var movedProfiles=Path.Combine(root,"parked profiles");Directory.Move(e.ProfileDir,movedProfiles);
        e.RestoreSave(snap.Id);
        OK(File.ReadAllText(profile)=="before" && File.Exists(Path.Combine(movedProfiles,other)),"missing profile directory handled");
        var backup=Path.Combine(e.Saves,snap.Id,name);
        Put(profile,"current");Put(backup,"modify");
        Refuse(()=>e.RestoreSave(snap.Id),"same-size corrupt backup cannot replace current progress");
        OK(File.ReadAllText(profile)=="current","failed restore does not touch destination");
        Fs.AtomicRecord(Path.Combine(h,"game.json"),new BindingInfo{game=b,build=Install.Build});
        Refuse(()=>Install.Open(h,true),"edited game.json cannot override existing pin");
        Console.WriteLine(count+" regression checks passed");
        }finally{
        Fs.Check(Path.GetDirectoryName(root)==AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') && Path.GetFileName(root).StartsWith("cases-"),"cleanup path");
        Fs.Tree(root);Directory.Delete(root,true);
        }
    }
 }
}
