param(
    [string]$Python = 'python.exe',
    [switch]$Test,
    [string]$DatabaseGame
)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$initial=Get-Location
$prev=@{}
if(!$IsWindows -or $PSVersionTable.PSVersion.Major -lt 7){throw 'Use PowerShell 7 on Windows x64.'}
if($Test -and (Get-Process -Name Server,Launcher,SPT.Server,SPT.Launcher,EscapeFromTarkov,SPT-ModManager,应急停用,TestHost -ErrorAction SilentlyContinue)){throw 'Close SPT and Workshop before testing.'}
if($DatabaseGame -and !$Test){throw 'Use -DatabaseGame with -Test.'}
if($DatabaseGame){
    $databasePath=(Resolve-Path -LiteralPath $DatabaseGame).ProviderPath
    if(!(Test-Path -LiteralPath (Join-Path $databasePath 'SPT_Runtime\SPT_Data\database\templates\items.json'))){throw 'Missing SPT database.'}
}
$interpreter=(Get-Command $Python -CommandType Application | Select-Object -First 1).Source
$work=Join-Path $root ('.build-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$dist=Join-Path $root 'dist'
foreach($key in 'TEMP','TMP','TMPDIR','PYTHONDONTWRITEBYTECODE'){
    $prev[$key]=[Environment]::GetEnvironmentVariable($key,'Process')
}
function Invoke-WorkshopPython([string]$task){
    & $interpreter -I -B -X utf8 $task
    if($LASTEXITCODE){throw "Failed: $task"}
}
if((Get-Item -LiteralPath $root).LinkType){throw 'Use a working tree without junctions.'}
New-Item -ItemType Directory -Path $work | Out-Null
try{
    foreach($name in 'src','Tuner\src','checks','Tuner\checks','temp'){
        New-Item -ItemType Directory -Path (Join-Path $work $name) | Out-Null
    }
    $env:TEMP=$env:TMP=$env:TMPDIR=Join-Path $work 'temp'
    $env:PYTHONDONTWRITEBYTECODE='1'
    $inputs=[ordered]@{
        'src\manager'='src'
        'src\editor'='Tuner\src'
        'tools'='src'
        'tests'='src'
    }
    foreach($folder in $inputs.Keys){
        foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $folder) -File){
            if($file.LinkType){throw 'Unexpected link in build inputs'}
            if($file.Extension -notin '.cs','.py','.ps1','.xaml','.manifest'){continue}
            $destination=if($file.Extension -eq '.py'){'Tuner\src'}else{$inputs[$folder]}
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $work $destination)
        }
    }
    Copy-Item -LiteralPath (Join-Path $root 'docs\guide.txt') -Destination (Join-Path $work '使用和还原说明.txt')
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $work
    Set-Location -LiteralPath $work
    & (Join-Path $root 'addon/Build.ps1') -OutDir $work
    & .\src\Icon.ps1
    & .\src\ArchiveRuntime.ps1
    Invoke-WorkshopPython '.\Tuner\src\runtime.py'
    if($Test){& .\src\build.ps1 -Test}
    & .\src\build.ps1
    if($Test){
        & .\src\smoke.ps1
        if($DatabaseGame){
            @{game=$databasePath} | ConvertTo-Json -Compress | Set-Content -LiteralPath '.\game.json' -Encoding utf8NoBOM
            & $interpreter -B -X utf8 '.\Tuner\src\test_studio.py'
            if($LASTEXITCODE){throw 'Database tests failed'}
        }
    }
    Invoke-WorkshopPython '.\Tuner\src\package.py'
    if($Test){Invoke-WorkshopPython '.\Tuner\src\portable_test.py'}
    $archive=Get-Item -LiteralPath '.\SPT-Workshop-v3.1.0-5.0.0-48982-Win64.zip'
    if(!(Test-Path -LiteralPath $dist)){New-Item -ItemType Directory -Path $dist | Out-Null}
    if((Get-Item -LiteralPath $dist).LinkType){throw 'Unexpected output link'}
    $target=Join-Path $dist $archive.Name
    if(Test-Path -LiteralPath $target){
        if((Get-Item -LiteralPath $target).LinkType){throw 'Unexpected archive link'}
        [IO.File]::Replace($archive.FullName,$target,(Join-Path $work 'old.zip'))
    }else{[IO.File]::Move($archive.FullName,$target)}
    Get-FileHash -LiteralPath $target
}finally{
    Set-Location -LiteralPath $initial.Path
    foreach($key in $prev.Keys){[Environment]::SetEnvironmentVariable($key,$prev[$key],'Process')}
    $resolved=(Resolve-Path -LiteralPath $work).ProviderPath
    if($resolved -cne $work -or [IO.Path]::GetDirectoryName($resolved) -cne $root -or
        [IO.Path]::GetFileName($resolved) -cnotmatch '^\.build-[a-f0-9]{10}$' -or
        (Get-Item -LiteralPath $resolved -Force).LinkType -or
        (Get-ChildItem -LiteralPath $resolved -Recurse -Force -Attributes ReparsePoint)){throw 'Unexpected staging path'}
    Remove-Item -LiteralPath $resolved -Recurse
}
