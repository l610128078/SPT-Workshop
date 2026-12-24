using System.Text.Json;
using Workshop;
var dims=new Size();
var db=new Dictionary<string,object>{{"box",new {Properties=new {Grids=new[]{new {Name="main",Properties=dims}}}}}};
int Apply(int n)=>Rules.Apply(db,JsonDocument.Parse("{\"grids\":{\"box\":{\"main\":{\"CellsH\":12,\"CellsV\":"+n+"}}}}").RootElement);
try{Apply(1);throw new Exception("shrink allowed");}catch(InvalidDataException){}
if(dims.CellsH!=10 || Apply(80)!=2 || dims.CellsV!=80 || dims.CellsH!=12)throw new Exception("grid test");
Console.WriteLine("PASS Workshop runtime grid expansion and preflight");
class Size { public int? CellsH{get;set;}=10;public int? CellsV{get;set;}=30; }
