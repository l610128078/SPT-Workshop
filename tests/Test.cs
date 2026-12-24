using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
namespace Harbor
{
    static class Test
    {
        static int count=0;
        static void ok(bool yes,string msg){if(!yes)throw new Exception(msg);Console.WriteLine("PASS  "+msg);count++;}
        static void no(Action action,string msg){try{action();}catch(IOException){ok(true,msg);return;}throw new Exception("Not blocked: "+msg);}
        static void put(string path,string data="demo"){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,data);}
        static string zip(string path,params string[] names){
            using(var z=ZipFile.Open(path,ZipArchiveMode.Create))foreach(var name in names){
                var file=z.CreateEntry(name);using(var sw=new StreamWriter(file.Open()))sw.Write("data-"+name);
            }
            return path;
        }
        // Small solid archives generated with RAR 7.30 and 7-Zip 26.06.
        // The files named .dll contain only the text server-test and client-test.
        static void TestArchives(Engine e,string temp,string game,Func<string[]> tree,string[] baseline){
            var fixtures=new Dictionary<string,string>{
                {"dual.rar","UmFyIRoHAQAJ78hvCwEFBwQGAQGAgIAA9JRXxDUCAwugAASJAKSDAqP+zQaAHQEXQmVwSW5FeC9jb25maWcvUmFpbi5jZmcKAxOQGy1rHvsbDMGGHSVUMvozyJocAcaThICSh747/VAmP+o9tTQRPNZAwG/1T0YCAwuIAASLAKSDAkO87dDAHQEoU1BUX1J1bnRpbWUvdXNlci9tb2RzL1JhaW4vU2VydmVyTW9kLmRsbAoDE5AbLWse+xsMQxwFa9+mBMA4GoEYOAIDC4cABIsApIMCwQ7xisAdARpCZXBJbkV4L3BsdWdpbnMv6Zuq6IqxLmRsbAoDE5AbLWse+xsMRRsE32FJeF6SMNgyAgMLAAEA7YMBwAABGlNQVF9SdW50aW1lL3VzZXIvbW9kcy9SYWluCgMTkBsta1WP1wvJJbMhLQIDCwABAO2DAcAAARVTUFRfUnVudGltZS91c2VyL21vZHMKAxOQGy1rVY/XC3JR6ucmAgMLAAEA7YMBwAABDkJlcEluRXgvY29uZmlnCgMTkBstax77GwyonHRrJwIDCwABAO2DAcAAAQ9CZXBJbkV4L3BsdWdpbnMKAxOQGy1rHvsbDLDJ4uYoAgMLAAEA7YMBwAABEFNQVF9SdW50aW1lL3VzZXIKAxOQGy1rVY/XC7l9zMEfAgMLAAEA7YMBwAABB0JlcEluRXgKAxOQGy1rVY/XCwvYHucjAgMLAAEA7YMBwAABC1NQVF9SdW50aW1lCgMTkBsta1WP1wsdd1ZRAwUEAA=="},
                {"dual.7z","N3q8ryccAATAfSSoBAEAAAAAAAAiAAAAAAAAAJxnD5QBAB5zZXR0aW5nPTFjbGllbnQtdGVzdHNlcnZlci10ZXN0AAAAgTMHrg/QPBb8nz9HQQcKvruEq6uj1gH3N3xjfKOQdSZoyDLR3mC2J6hkAAxzrNTMGmouht4KSBmP59Fr0gwrxC/61FmLNLS3pPP1DYFxWX59GWTUPlH3SxLsWIQb831bFklGlXgJTllSwH4NjnBQQR4nq94z1pQS4XY8pIZqtDroPY+Z12GvCKkr5+f+opLm95jbcdIz7jgh5nSGwYamB2yS48IesshV1SfPeRDxD9ioI4sqQ0bliOXyEIwiyqxiZqY13nF23SifCRhpc3R2/NTyUHH1Npzyy5yXzAAAABcGIwEJgOEABwsBAAEjAwEBBV0AEAAADIJeCgEZV3FjAAA="},
                {"locked.rar","UmFyIRoHAQAzkrXlCgEFBgAFAQGAgABCOep/ZgIDPKAABIkApIMCo+RtVYADARdCZXBJbkV4L2NvbmZpZy9SYWluLmNmZzABAAMPFbWLWP3L8ZZ/lvmZ8KMgSFtoxQpzUhsD+nlkpJJm1Pt7QEbITRpAFrt+wSwKAxOQGy1rHvsbDPLmGjw6cfCb/vxwtd2fyY5lJm+IxyFUeCO4dGQusxuDTb6UdWkCAzygAASLAKSDAs4clnGAAwEaQmVwSW5FeC9wbHVnaW5zL+mbquiKsS5kbGwwAQADDxW1i1j9y/GWf5b5mfCjIEhYpqXEzGCvxqdNNAsBrZPOe0BGyE0aQBa7fsEsCgMTkBstax77GwyOXLEK6dMHX3OGGn3p8LVvdzgy9Fg/mliU8Ix4glTj8KVvW5EmAgMLAAEA7YMBgAABDkJlcEluRXgvY29uZmlnCgMTkBstax77GwzharVzJwIDCwABAO2DAYAAAQ9CZXBJbkV4L3BsdWdpbnMKAxOQGy1rHvsbDH5eggsfAgMLAAEA7YMBgAABB0JlcEluRXgKAxOQGy1rVY/XCx13VlEDBQQA"},
                {"locked.7z","N3q8ryccAASnF7Uu1wAAAAAAAAAiAAAAAAAAAKwxzDaOMpOCOpdWiz3VIhARmZSkDIpi8QsF/PEkpmfC5b5qfgAAgTMHrg/QDrA8nzkQnJ+m1TPasi6w5vLyAWP90xW3SdbbsuF4IjgE1BM8CdQMn8Gb8PGw2YRX/VA958G5UYSCHQWG79dke70FPgEaNkGD+K2cI5dMKeK4gTIlqv5iqszec8K+rQOw3JTHezZh1VtaNNz7QCI8N/7AnP7Q2W+mJkeiDUiweRqZuHcQTYTc6Cm2GQB3LrYuDNEFP6iGp9n/scsBn1Q6erXXYYfdwkKx8XQBYOAAABcGIAEJgLcABwsBAAEjAwEBBV0AEAAADIFCCgG35cLwAAA="},
                {"simple.7z","N3q8ryccAASqldo4DgAAAAAAAABiAAAAAAAAAAI6FXgBAAlzdGFuZGFsb25lAAEEBgABCQ4ABwsBAAEhIQEADAoACAoBQFeZVwAABQEZDAAAAAAAAAAAAAAAABEXAFMAaQBtAHAAbABlAC4AZABsAGwAAAAZBAAAAAAUCgEAtaitN6mT3QEVBgEAIICkgQAA"},
                {"blocked.rar","UmFyIRoHAQAzkrXlCgEFBgAFAQGAgABGMNcAKAIDC4oABIoApIMCQFeZV4AAAQpTaW1wbGUuZGxsCgMTkBsta7VGDBdzdGFuZGFsb25lHCVYtykCAwuCAASCAKSDAh8oqmeAAAELQmxvY2tlZC5leGUKAxOQGy1rZ1mGF25vHXdWUQMFBAA="},
            };
            foreach(var pair in fixtures)File.WriteAllBytes(Path.Combine(temp,pair.Key),Convert.FromBase64String(pair.Value));
            foreach(string name in new[]{"dual.rar","dual.7z"}){
                string path=Path.Combine(temp,name);
                var p=e.Import(path);
                ok(p.Count==3 && p.Parts.Count==3 && !e.Inspect(p).Active && baseline.SequenceEqual(tree()),name+" mixed import stays disabled");
                e.Change(new[]{p.Id},true);
                ok(File.ReadAllText(game+@"\BepInEx\plugins\雪花.dll")=="client-test" &&
                   File.ReadAllText(game+@"\SPT_Runtime\user\mods\Rain\ServerMod.dll")=="server-test" &&
                   File.ReadAllText(game+@"\BepInEx\config\Rain.cfg")=="setting=1",name+" solid Unicode archive bytes");
                e.Change(new[]{p.Id},false);
                e.Retire(p.Id,true);
                ok(baseline.SequenceEqual(tree()),name+" disable and archive");
                var bad=File.ReadAllBytes(path);
                File.WriteAllBytes(path,bad.Take(bad.Length/2).ToArray());
                no(()=>e.Import(path),name+" truncated archive");
            }
            foreach(string name in new[]{"locked.rar","locked.7z","blocked.rar"})
                no(()=>e.Import(Path.Combine(temp,name),"client"),name+" refused");
            string simple=Path.Combine(temp,"simple.7z");
            bool chose=false;
            try{e.Import(simple);}catch(ChooseSide){chose=true;}
            ok(chose,"7z manual side prompt");
            var single=e.Import(simple,"client");
            e.Retire(single.Id,true);
            ok(!e.Scan().Any() && baseline.SequenceEqual(tree()) && !Directory.EnumerateFileSystemEntries(Path.Combine(e.Home,"Inbox")).Any(),"archive cleanup");
        }
        public static void Main(){
            var here=AppDomain.CurrentDomain.BaseDirectory;
            var temp=Fs.Safe(here,"test-"+Fs.Id().Substring(0,8));
            Fs.Check(!Fs.Exists(temp),"test folder exists");
            Directory.CreateDirectory(temp);
            try{
            string g=temp+"\\fake",h=temp+"\\mgr";
            foreach(var path in new[]{@"SPT_Runtime\Server.exe",@"SPT_Runtime\Launcher.exe","EscapeFromTarkov.exe",
                @"BepInEx\plugins\sptushonka\SPTushonka.Core.dll",@"BepInEx\config\BepInEx.cfg"})put(g+"\\"+path);
            foreach(string dir in Engine.Areas.Values)Directory.CreateDirectory(g+"\\"+dir);
            var e=new Engine(h,g);e.Ready();
            Func<string[]> tree=()=>Directory.GetFiles(g,"*",SearchOption.AllDirectories).OrderBy(x=>x).Select(x=>x+":"+Fs.Digest(x)).ToArray();
            var baseline=tree();
            TestArchives(e,temp,g,tree,baseline);
            string path1=zip(temp+"\\Dual.zip","root/SPT_Runtime/user/mods/Storm/A.dll","root/BepInEx/plugins/Snow.dll","root/BepInEx/config/Test.cfg","readme.md");
            var p=e.Import(path1);
            var ids=new[]{p.Id};
            ok(p.Parts.Count==3 && !e.Scan()[0].Active && baseline.SequenceEqual(tree()),"mixed import stays outside game");
            e.FailAt=2;
            no(()=>e.Change(ids,true),"injected failure");
            ok(!e.Interrupted && !e.Scan().Single().Active && baseline.SequenceEqual(tree()),"automatic rollback preserves initial bytes");
            e.FailAt=-1;e.Change(ids,true);
            ok(e.Scan()[0].Active && e.External(e.Scan()).Count==0 && File.Exists(g+@"\SPT_Runtime\user\mods\Storm\A.dll"),"server/client/config deployment");
            var part=p.Parts.Single(x=>x.Area=="client");
            var file=e.Target(part);
            ok(Fs.Identity(file)==part.Key,"same file on disk after enable");
            no(()=>e.Retire(p.Id,true),"active archive refused");
            var q=e.Import(zip(temp+"\\Conflict.zip","BepInEx/plugins/Snow.dll"));
            no(()=>e.Change(new[]{q.Id},true),"conflicting mod blocked");
            File.Move(file,file+".old");put(file,"foreign");
            no(()=>e.Change(ids,false),"replaced file not removed");
            ok(File.ReadAllText(file)=="foreign","foreign file unchanged");
            File.Delete(file);File.Move(file+".old",file);
            put(g+@"\SPT_Runtime\user\mods\Storm\new.json","user");
            e.Change(ids,false);ok(File.Exists(e.Stored(p,p.Parts.Single(x=>x.Area=="server"))+"\\new.json") && baseline.SequenceEqual(tree()),"config travels with mod and game returns to baseline");
            var op=new Journal{Label="test",Steps=p.Parts.Select(u=>new Step{PackId=p.Id,Key=u.Key,Relative=u.Relative,Enable=true}).ToList()};
            Fs.Write(e.Pending,op);File.Move(e.Stored(p,part),file);
            var next=new Engine(h,g);
            no(()=>next.Ready(),"interrupted transaction locks changes");next.Recover();
            ok(!next.Interrupted && baseline.SequenceEqual(tree()),"resume rollback across process restarts");
            e.Retire(p.Id,true);ok(e.Scan().Count==1,"archive without delete");
            e.Retire(p.Id,false);ok(e.Scan().Count==2,"restore archived mod");
            no(()=>e.Import(zip(temp+"\\bad.zip","BepInEx/plugins/../x.dll")),"ZIP traversal blocked");
            no(()=>e.Import(zip(temp+"\\core.zip","BepInEx/plugins/SPTushonka/X.dll")),"bundled components protected");
            no(()=>e.Import(zip(temp+"\\cfg.zip","BepInEx/plugins/X.dll","BepInEx/config/BepInEx.cfg")),"core configuration protected");
            no(()=>e.Import(zip(temp+"\\extra.zip","BepInEx/plugins/X.dll","GameAssembly.dll")),"unsupported extra files rejected");
            no(()=>e.Import(zip(temp+"\\same.zip","BepInEx/plugins/Foo.dll","BepInEx/plugins/foo.dll")),"case insensitive collision");
            no(()=>e.Import(zip(temp+"\\script.zip","BepInEx/plugins/Foo.dll","BepInEx/plugins/start.exe")),"embedded executables blocked");
            no(()=>e.Import(zip(temp+"\\abs.zip","C:/outside.dll")),"absolute paths rejected");
            no(()=>e.Import(g),"game folder rejected as input");
            var raw=temp+"\\Standalone.dll";put(raw);
            bool asked=false;try{e.Import(raw);}catch(ChooseSide){asked=true;}ok(asked,"loose DLL needs manual choice");
            var r=e.Import(raw,"client");put(temp+@"\Folder\user\mods\Blue\Blue.dll");
            var b=e.Import(temp+@"\Folder");
            e.Change(new[]{p.Id,r.Id,b.Id},true);
            ok(e.Scan().Count(x=>x.Active)==3,"loose DLL, folder and ZIP enabled together");
            e.Change(e.Scan().Where(x=>x.Active).Select(x=>x.P.Id),false);
            ok(tree().SequenceEqual(baseline),"return all managed mods to library");
            e.Change(ids,true);
            File.Move(file,file+".old");put(file,"foreign");
            string report=e.Emergency();
            ok(File.ReadAllText(file)=="foreign" && report.Contains("跳过") && p.Parts.Where(x=>x.Area!="client").All(x=>Fs.Exists(e.Stored(p,x))),"emergency mode withdraws verified parts only");
            File.Delete(file);File.Move(file+".old",file);
            e.Emergency();
            ok(tree().SequenceEqual(baseline) && e.Scan().All(x=>!x.Blocked && !x.Active),"emergency mode recovers remaining partial deployment");
            ok(e.Emergency().Contains(" 0 ") && tree().SequenceEqual(baseline),"repeated emergency action is inert");
            var name="0123456789abcdef01234567.json"; var save=Path.Combine(e.ProfileDir,name);
            put(save,"one");var snap=e.Backup(name,"test");
            ok(e.Backup(name,"test").Id==snap.Id && e.Points().Count==1,"identical save deduplicated");
            put(save,"two");e.RestoreSave(snap.Id);
            ok(File.ReadAllText(save)=="one" && e.Points().Count==2,"manual save restore preserves later progress");
            e.RestoreSave(e.Points().Single(x=>x.Id!=snap.Id).Id);
            ok(File.ReadAllText(save)=="two","undo save restore");
            put(e.Saves+"\\"+snap.Id+"\\"+name,"bad");
            no(()=>e.RestoreSave(snap.Id),"corrupted save backup blocked");
            ok(File.ReadAllText(save)=="two","save unchanged on failed check");
            Console.WriteLine(count+" checks passed");
            }finally{
            if(Path.GetDirectoryName(temp)==here.TrimEnd('\\') && Path.GetFileName(temp).StartsWith("test-")){Fs.Tree(temp);Directory.Delete(temp,true);}
            }
        }
    }
}
