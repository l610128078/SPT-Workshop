using System.Collections;
using System.Reflection;
using System.Text.Json;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Workshop;
public sealed class Metadata : IModMetadata {
    public string ModGuid { get; init; } = "cn.sptworkshop.rules";
    public string Name { get; init; } = "Workshop Rules";
    public string Author { get; init; } = "SPT Workshop";
    public string License { get; init; } = "MIT";
    public string Url { get; init; } = "https://github.com/l610128078/SPT-Workshop";
    public bool HasPrepatcher { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("2.5.0",false);
    public SemanticVersioning.Range SptVersion { get; init; } = new("5.0.0",false);
    public List<string> Contributors { get; init; } = new();
    public List<string> Incompatibilities { get; init; } = new();
    public Dictionary<string,SemanticVersioning.Range> ModDependencies { get; init; } = new();
}

[Injectable((InjectionType)1,int.MaxValue,TypePriority=100000)]
public sealed class Rules(IServiceProvider services) : IOnLoad {
    public Task OnLoadAsync(CancellationToken token) {
        try {
            var dir=Path.GetDirectoryName(typeof(Rules).Assembly.Location)!;
            using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"settings.json")));
            var core=typeof(IOnLoad).Assembly;
            var type=core.GetTypes().Single(t=>t.Name=="DatabaseService");
            var db=services.GetService(type)??throw new InvalidOperationException("DatabaseService unavailable");
            var items=(IDictionary)type.GetMethod("GetItems",Type.EmptyTypes)!.Invoke(db,null)!;
            var count=Apply(items,doc.RootElement);
            Console.WriteLine($"[Workshop] applied {count} runtime overrides");
        }catch(Exception ex){Console.WriteLine("[Workshop] Rules skipped: "+ex.Message);}
        return Task.CompletedTask;
    }
    static object Get(object target,string key)=>target.GetType().GetProperty(key)?.GetValue(target)
        ?? throw new InvalidDataException("Missing "+key);
    public static int Apply(IDictionary items,JsonElement settings){
        var byId=items.Keys.Cast<object>().ToDictionary(x=>x.ToString()!,x=>items[x]!);
        var edits=new List<Action>();
        foreach(var row in settings.GetProperty("grids").EnumerateObject()){
            var props=Get(byId[row.Name],"Properties");
            var grids=((IEnumerable)Get(props,"Grids")).Cast<object>().ToList();
            foreach(var grid in row.Value.EnumerateObject()){
                var target=Get(grids.Single(x=>Get(x,"Name").ToString()==grid.Name),"Properties");
                foreach(var param in grid.Value.EnumerateObject()){
                    if(param.Name!="CellsH"&&param.Name!="CellsV")throw new InvalidDataException("Unexpected grid field");
                    int n=param.Value.GetInt32();
                    if(n<Convert.ToInt32(Get(target,param.Name))||n>200)throw new InvalidDataException("Invalid grid size");
                    var prop=target.GetType().GetProperty(param.Name)!;
                    if(!prop.CanWrite|| (Nullable.GetUnderlyingType(prop.PropertyType)??prop.PropertyType)!=typeof(int))throw new InvalidDataException("Unsupported grid type");
                    edits.Add(()=>prop.SetValue(target,n));
                }
            }
        }
        if(settings.TryGetProperty("items",out var overrides)){
            foreach(var row in overrides.EnumerateObject()){
                var props=Get(byId[row.Name],"Properties");
                foreach(var entry in row.Value.EnumerateObject()){
                    var name=entry.Name=="armorClass"?"ArmorClass":entry.Name;
                    (double min,double max)=name switch {
                        "Weight" or "ArmorDamage" => (0,1000),
                        "Ergonomics" => (-200,200),
                        "RecoilForceUp" or "RecoilForceBack" => (0,3000),
                        "MaxDurability" or "MaxHpResource" => (1,10000),
                        "Damage" => (1,2000),
                        "PenetrationPower" => (0,200),
                        "BaseMalfunctionChance" => (0,1),
                        "ArmorClass" => (1,6),
                        "StackMaxSize" => (2,1000000),
                        _=> throw new InvalidDataException("Unknown item property")
                    };
                    double n=entry.Value.GetDouble();
                    double current=Convert.ToDouble(Get(props,name));
                    if(!double.IsFinite(n)||n<min||n>max||((name is "MaxDurability" or "MaxHpResource" or "StackMaxSize")&&n<current))
                        throw new InvalidDataException("Invalid value for "+name);
                    var prop=props.GetType().GetProperty(name)!;
                    var type=Nullable.GetUnderlyingType(prop.PropertyType)??prop.PropertyType;
                    if(!prop.CanWrite||!(type==typeof(int)||type==typeof(double)||type==typeof(float))||
                       (type==typeof(int)&&n!=Math.Truncate(n)))throw new InvalidDataException("Unsupported numeric field");
                    var value=Convert.ChangeType(n,type);
                    edits.Add(()=>prop.SetValue(props,value));
                }
            }
        }
        foreach(var apply in edits)apply();
        return edits.Count;
    }
}
