$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $Root
$Framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$Compiler = if ($env:SHIYI_CSC) { $env:SHIYI_CSC } else {
    Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe' |
        Sort-Object -Property FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$Compiler) { throw 'Install Visual Studio Build Tools with Roslyn, or set SHIYI_CSC.' }
function Build-ShiyiBinary {
    param([string]$Output, [string[]]$Sources, [string[]]$Extra=@(), [switch]$Console)
    $targetType = if ($Console) {'exe'} else {'winexe'}
    $references = 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Net.Http','System.Security','System.Xml','System.IO.Compression','Accessibility' | ForEach-Object {"/r:$Framework\$_.dll"}
    if ($Sources | Where-Object { (Split-Path -Leaf $_) -eq 'ChatHighlight.cs' }) {
        # WinRT metadata for the local Windows OCR fallback. No SDK or runtime download.
        $references += 'System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime','System.Runtime.InteropServices','System.Runtime.Extensions','System.Threading.Tasks' | ForEach-Object {"/r:$Framework\$_.dll"}
        $references += 'Windows.Foundation','Windows.Media','Windows.Graphics','Windows.Globalization','Windows.Storage' | ForEach-Object {"/r:$env:WINDIR\System32\WinMetadata\$_.winmd"}
    }
    $references += Get-ChildItem -Path 'vendor\*.dll' -Exclude WebView2Loader.dll | ForEach-Object {"/r:$($_.FullName)"}
    New-Item -ItemType Directory -Path (Split-Path -Parent $Output) -Force | Out-Null
    & $Compiler /noconfig /nostdlib+ /nologo /deterministic+ /langversion:latest /utf8output /codepage:65001 /optimize+ /platform:x64 "/target:$targetType" /win32manifest:native\app.manifest "/out:$Output" $references $Extra $Sources
    if ($LASTEXITCODE) {throw "Compilation failed ($LASTEXITCODE)"}
}
