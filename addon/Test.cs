using System.Text.Json;
using Workshop;
var dims=new Size();
var db=new Dictionary<string,object>{{"box",new {Properties=new {Grids=new[]{new {Name="main",Properties=dims}}}}}};
int Apply(int n)=>Rules.Apply(db,JsonDocument.Parse("{\"grids\":{\"box\":{\"main\":{\"CellsH\":12,\"CellsV\":"+n+"}}}}").RootElement);
try{Apply(1);throw new Exception("shrink allowed");}catch(InvalidDataException){}
if(dims.CellsH!=10 || Apply(80)!=2 || dims.CellsV!=80 || dims.CellsH!=12)throw new Exception("grid test");
Console.WriteLine("PASS Workshop runtime grid expansion and preflight");
var items=new Dictionary<string,object>{{"a",new {Properties=dims}}};
Rules.Apply(items,JsonDocument.Parse("""{"grids":{},"items":{"a":{"Weight":1.75,"StackMaxSize":80}}}""").RootElement);
if(dims.Weight!=1.75 || dims.StackMaxSize!=80)throw new Exception("Template test");
Console.WriteLine("PASS item overrides");
class Size { public double? Weight{get;set;}=3;public int? StackMaxSize{get;set;}=50; public int? CellsH{get;set;}=10;public int? CellsV{get;set;}=30; }
