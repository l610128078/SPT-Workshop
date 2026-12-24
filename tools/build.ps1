param([switch]$Test)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$net=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $net 'csc.exe'
$common=@('/nologo','/platform:x64','/optimize+','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','src\Version.cs','src\Engine.cs','src\Import.cs','src\Archives.cs','src\Saves.cs')
if($Test) {
    & $csc /define:TEST /out:checks\Tests.exe @common src\Test.cs
    if($LASTEXITCODE){throw 'Tests did not compile'}
    & '.\checks\Tests.exe' | Tee-Object -FilePath '.\checks\tests.log'
    if($LASTEXITCODE){throw 'Tests failed'}
    & $csc /define:TEST /out:checks\Regression.exe /r:System.Windows.Forms.dll @common src\Install.cs src\Regression.cs
    if($LASTEXITCODE){throw 'Regression tests did not compile'}
    & '.\checks\Regression.exe' | Tee-Object -FilePath '.\checks\regression.log'
    if($LASTEXITCODE){throw 'Regression tests failed'}
    return
}
$refs=@('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/r:$net\WPF\$_.dll"}
& $csc /target:winexe /out:SPT-ModManager.exe /win32manifest:src\app.manifest /win32icon:src\app.ico /resource:src\Main.xaml,Main.xaml /resource:Tuner\src\Studio.xaml,Studio.xaml /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll @refs @common src\Install.cs src\App.cs Tuner\src\Studio.cs
if($LASTEXITCODE){throw 'Build failed'}

& $csc /target:winexe /out:应急停用.exe /win32manifest:src\app.manifest /win32icon:src\app.ico /r:System.Windows.Forms.dll @common src\Install.cs src\Emergency.cs
if($LASTEXITCODE){throw 'Emergency build failed'}

& $csc /target:exe /define:INTEGRATED /main:Harbor.SingleWindowTest /out:checks\IntegratedTests.exe /resource:src\Main.xaml,Main.xaml /resource:Tuner\src\Studio.xaml,Studio.xaml /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll @refs @common src\Install.cs src\App.cs Tuner\src\Studio.cs src\Integrated.cs
if($LASTEXITCODE){throw 'Integrated test compilation failed'}
