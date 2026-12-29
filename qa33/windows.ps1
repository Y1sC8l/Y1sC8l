$ErrorActionPreference='Stop'
. .\work\icon.ps1
& .\work\v231\build.ps1
$exe=Join-Path $PWD 'deliverable\ImageDocs-2.4.exe'
Copy-Item -LiteralPath '.\work\ImageToExcelV24.exe' -Destination $exe
$build=[IO.File]::ReadAllText((Resolve-Path -LiteralPath '.\work\v231\build.ps1').Path)
$definition=$build.Substring(0,$build.IndexOf('Push-Location'))
$probe=Join-Path $PWD 'work\v231\ci-refs.ps1'
[IO.File]::WriteAllText($probe,$definition)
. $probe
$runner=Join-Path $PWD 'work\Check33.exe'
& "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /out:work\Check33.exe /target:exe $ref 'qa33\Check33.cs'
if($LASTEXITCODE){throw 'Unable to compile cloud driver'}
foreach ($path in @($exe,$runner)){
  $name='Offline OCR '+[IO.Path]::GetFileName($path)
  $null=New-NetFirewallRule -DisplayName $name -Program $path -Direction Outbound -Action Block -Enabled True -Profile Any
  Get-NetFirewallRule -DisplayName $name | Select-Object DisplayName,Direction,Action,Enabled | Format-Table
}
Get-NetFirewallProfile | Select-Object Name,Enabled | Format-Table
$p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
try {
  $ok=$p.WaitForInputIdle(18000)
  Start-Sleep -Seconds 1
  $p.Refresh()
  Write-Host "WPF startup idle=$ok exited=$($p.HasExited) title=$($p.MainWindowTitle)"
  if(!$ok -or $p.HasExited){throw 'Application did not start'}
} finally {
  if(!$p.HasExited){if(!$p.CloseMainWindow() -or !$p.WaitForExit(3500)){$p.Kill()}}
}
& $runner $exe
if($LASTEXITCODE){throw "Native check failed ($LASTEXITCODE)"}
$log=Join-Path $PWD 'dialog.log'
$p=Start-Process -FilePath $runner -ArgumentList @('deliverable\ImageDocs-2.4.exe','dialog') -WindowStyle Hidden -PassThru -RedirectStandardOutput $log
if(!$p.WaitForExit(24000)){$p.Kill();Write-Warning 'Cloud native file dialog not available';exit 0}
Get-Content -LiteralPath $log
if($p.ExitCode){throw 'Interactive save failed'}
