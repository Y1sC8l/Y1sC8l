$ErrorActionPreference='Stop'
. .\work\icon.ps1
& .\work\v23\build.ps1
Copy-Item -LiteralPath '.\work\ImageToExcelV23.exe' -Destination '.\deliverable\ImageDocs-2.3.exe'
$build=[IO.File]::ReadAllText((Resolve-Path -LiteralPath '.\work\v23\build.ps1').Path)
$definition=$build.Substring(0,$build.IndexOf('Push-Location'))
$probe=Join-Path $PWD 'work\v23\ci-refs.ps1'
[IO.File]::WriteAllText($probe,$definition)
. $probe
$params=$params | Where-Object { $_ -ne '/target:winexe' }
& "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /out:work\Check32.exe /target:exe /main:Check32 $params $ref $sources 'qa32\Check32.cs'
if($LASTEXITCODE){throw 'Unable to compile the cloud harness'}
& '.\work\Check32.exe'
if($LASTEXITCODE){throw "Native check failed ($LASTEXITCODE)"}
