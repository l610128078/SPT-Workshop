$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $root 'src\Fake.cs') -PathType Leaf)){throw 'Expected source directory'}
Set-Location -LiteralPath $root
if (Get-Process -Name Server,Launcher,SPT.Server,SPT.Launcher,EscapeFromTarkov -ErrorAction SilentlyContinue) {throw 'Close related processes before using mock launch test'}
$net=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $net 'csc.exe'
$refs=@('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/r:$net\WPF\$_.dll"}
$dir=Join-Path $root ('checks\sim-'+[guid]::NewGuid().ToString('N').Substring(0,8))
$ui=Join-Path $dir 'app'
$runtime=Join-Path $dir 'fake-game\SPT_Runtime'
if (Test-Path -LiteralPath $dir){throw 'Fixture already exists'}
$process=$null
try{
New-Item -ItemType Directory -Path $ui,$runtime | Out-Null
& $csc /nologo /target:winexe /out:"$runtime\SPT.Server.exe" src\Fake.cs
if ($LASTEXITCODE){throw 'Fixture compilation failed'}
Copy-Item -LiteralPath "$runtime\SPT.Server.exe" -Destination "$runtime\SPT.Launcher.exe"
& $csc /nologo /target:winexe /define:SMOKE,TEST /main:Harbor.UiSmoke /platform:x64 /out:"$ui\Check.exe" /resource:src\Main.xaml,Main.xaml /resource:Tuner\src\Studio.xaml,Studio.xaml /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll @refs src\Engine.cs src\Import.cs src\Archives.cs src\Saves.cs src\Install.cs src\App.cs Tuner\src\Studio.cs src\Smoke.cs
if($LASTEXITCODE){throw 'UI test compilation failed'}
$process=Start-Process -FilePath "$ui\Check.exe" -WindowStyle Hidden -PassThru
if(!$process.WaitForExit(18000)){throw 'Mock test timed out'}
Get-Content -LiteralPath "$ui\result.txt" -Raw
if($process.ExitCode){throw 'UI test failed'}
}finally{
    if($process -and !$process.HasExited){$process.Kill();$process.WaitForExit()}
    if(Test-Path -LiteralPath $dir){
        $resolved=(Resolve-Path -LiteralPath $dir).ProviderPath
        if($resolved -cne $dir -or [IO.Path]::GetDirectoryName($resolved) -cne (Join-Path $root 'checks') -or
            [IO.Path]::GetFileName($resolved) -cnotmatch '^sim-[0-9a-f]{8}$' -or (Get-Item -LiteralPath $dir).LinkType -or
            (Get-ChildItem -LiteralPath $dir -Recurse -Force -Attributes ReparsePoint)){throw 'Unsafe mock cleanup path'}
        foreach($fixture in (Get-Process -Name SPT.Server,SPT.Launcher -ErrorAction SilentlyContinue)){
            if($fixture.Path -in @("$runtime\SPT.Server.exe","$runtime\SPT.Launcher.exe") -and !$fixture.WaitForExit(12500)){throw 'Mock application still active'}
        }
        Remove-Item -LiteralPath $resolved -Recurse
    }
}
