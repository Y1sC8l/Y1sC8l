$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wm=Join-Path $env:WINDIR 'System32\WinMetadata'
$ref=@("/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll")
$ref+=@('Foundation','Media','Graphics','AI','Globalization','Storage','System') | ForEach-Object { "/r:$wm\Windows.$_.winmd" }
$ref+=@('System.Runtime','System.Runtime.InteropServices','System.Threading.Tasks','System.Collections','System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','System.Xml.Linq','System.Xaml','System.Windows.Forms','System.Web.Extensions') | ForEach-Object { "/r:$fx\$_.dll" }
$ref+=@('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$sources=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName)
$params=@('/target:winexe','/resource:work\v231\catalog.json,catalog.json','/resource:work\v231\Guide.txt,Guide.txt','/resource:deliverable\DeskHan.otf,DeskHan.otf','/resource:deliverable\OfficeDesk-4.0.html,OfficeDesk-4.0.html','/win32manifest:work\v231\app.manifest','/win32icon:work\app.ico','/resource:work\v231\Main.xaml,Table.Main.xaml','/resource:work\rec10.onnx,rec','/resource:work\det10.onnx,det','/resource:work\characters.txt,chars','/resource:work\LICENSE.txt,license')
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..\..')
try {
    & "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /out:work\ImageToExcelV40.exe $params $ref $sources
    if ($LASTEXITCODE) { throw 'Compilation failed' }
} finally { Pop-Location }
