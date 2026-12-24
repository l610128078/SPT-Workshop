# Download only at build time. Ship the unmodified shared library and its matching sources.
$ErrorActionPreference='Stop'
$base='https://github.com/ip7z/7zip/releases/download/26.06'
function Get-WorkshopDependency([string]$FileName,[string]$Expected){
    Invoke-WebRequest -Uri "$base/$FileName" -OutFile $FileName -MaximumRetryCount 2
    if((Get-FileHash -LiteralPath $FileName).Hash -ne $Expected){ throw "Unexpected checksum for $FileName" }
}
Get-WorkshopDependency '7z2606-x64.exe' '9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec'
Get-WorkshopDependency '7z2606-src.tar.xz' 'a4e374c8f864f51df48c2cfd0e1413ec3b2ea030deae852d6a655402ebb61ac4'
$seven=(Get-Command 7z.exe -CommandType Application | Select-Object -First 1).Source
& $seven e -y -otemp 7z2606-x64.exe 7z.dll License.txt
if($LASTEXITCODE){throw 'Failed extracting 7-Zip runtime'}
if((Get-FileHash temp/7z.dll).Hash -ne '500db9eb17f3c21b729ba41dd02ecfe1823da05028c7e4ba129084cc74cc364e'){throw 'Unexpected 7z.dll'}
Copy-Item temp/7z.dll .
Copy-Item temp/7z.dll checks
Copy-Item temp/License.txt 7-Zip-License.txt
