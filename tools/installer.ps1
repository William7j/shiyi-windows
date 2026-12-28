param([Parameter(Mandatory=$true)][string]$Program,[Parameter(Mandatory=$true)][string]$OutputRoot,[string]$Version,[switch]$TestFeed)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Version){$Version=(Get-Content "$root\package.json" -Raw|ConvertFrom-Json).version}
$nsis=if($env:SHIYI_NSIS){$env:SHIYI_NSIS}else{"$env:LOCALAPPDATA\electron-builder\Cache\nsis\nsis-3.0.4.1\makensis.exe"}
if(!(Test-Path -LiteralPath $nsis)){throw 'Set SHIYI_NSIS to the full path to makensis.exe'}
$expected=if($env:SHIYI_NSIS){$env:SHIYI_NSIS_SHA256}else{'F2B2B7726AC0D4E720DFF52BFCA11A5518D550FC75ED34A48DC47921527293F0'}
if((Get-FileHash -LiteralPath $nsis).Hash -ne $expected){throw 'NSIS digest mismatch. Verify SHIYI_NSIS_SHA256.'}
$program=(Resolve-Path -LiteralPath $Program).Path
$target=Join-Path ([IO.Path]::GetFullPath($OutputRoot)) "shiyi-windows-$Version-x64.exe"
if(Test-Path -LiteralPath $target){throw 'Choose a fresh output directory.'}
$cleanup=Join-Path $root ("build\remove-"+[guid]::NewGuid().ToString('N')+'.nsh')
$uninstall=@(foreach($file in Get-ChildItem -LiteralPath $program -File -Recurse){
    $part=$file.FullName.Substring($program.Length+1)
    if($part.Contains('$')){throw 'Invalid installer path'}
    'Delete "$INSTDIR\'+$part+'"'
})
$uninstall+=@(foreach($sub in (Get-ChildItem -LiteralPath $program -Directory -Recurse | Sort-Object FullName -Descending)){
    'RMDir "$INSTDIR\'+$sub.FullName.Substring($program.Length+1)+'"'
})
$uninstall|Set-Content -LiteralPath $cleanup -Encoding utf8BOM
$params=@('/INPUTCHARSET','UTF8','/V2',"/DLOGO=$root\build\shiyi.ico","/DVERSION=$Version","/DPROGRAM=$program","/DCLEANUP=$cleanup","/DOUTPUT=$target")
if($TestFeed){$params+='/DTEST_BUILD'}
& $nsis @params "$PSScriptRoot\installer.nsi"
if($LASTEXITCODE -or !(Test-Path -LiteralPath $target)){throw 'NSIS build failed'}
Write-Output $target
