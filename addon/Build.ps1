# Minimal compile-time interfaces matching SPT 5.0.0. Only the Workshop DLL ships.
param([string]$OutDir)
$ErrorActionPreference='Stop'
$work=Join-Path $OutDir 'sdk'
function Project([string]$name,[string]$body,[string]$version,[string]$refs='',[string]$type='Library'){
    $dir=Join-Path $work $name
    New-Item -Type Directory -Path $dir -Force|Out-Null
    "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Version>$version</Version><OutputType>$type</OutputType><DebugType>none</DebugType></PropertyGroup><ItemGroup>$refs</ItemGroup></Project>"|Set-Content "$dir/$name.csproj"
    $body|Set-Content "$dir/Source.cs"
}
Project SemanticVersioning 'namespace SemanticVersioning; public class Version(string v,bool b){} public class Range(string v,bool b){}' '3.0.0'
Project SPTarkov.DI 'namespace SPTarkov.DI.Annotations; public enum InjectionType { X } public class Injectable(InjectionType a,int b):Attribute { public int TypePriority{get;set;} }' '5.0.0'
Project SPTarkov.Server.Core 'namespace SPTarkov.Server.Core.Models.Spt.Mod { public interface IModMetadata {} } namespace SPTarkov.Server.Core.DI {public interface IOnLoad { Task OnLoadAsync(CancellationToken t); }}' '5.0.0'
$refs=(@('SemanticVersioning','SPTarkov.DI','SPTarkov.Server.Core')|ForEach-Object{"<ProjectReference Include='../$_/$_.csproj'/>"}) -join ''
Project SPTWorkshop.Rules (Get-Content "$PSScriptRoot/Plugin.cs" -Raw) '2.4.0' $refs
Project Check (Get-Content "$PSScriptRoot/Test.cs" -Raw) '1.0.0' "<ProjectReference Include='../SPTWorkshop.Rules/SPTWorkshop.Rules.csproj'/>" 'Exe'
dotnet run --project "$work/Check" -c Release
if($LASTEXITCODE){throw 'Rules contract test failed'}
$folder=Join-Path $OutDir 'Optional/user/mods/SPTWorkshop.Rules'
New-Item -Type Directory -Path $folder -Force|Out-Null
Copy-Item "$work/SPTWorkshop.Rules/bin/Release/net10.0/SPTWorkshop.Rules.dll" $folder
'{"grids":{},"items":{}}'|Set-Content "$folder/settings.json" -Encoding utf8NoBOM
