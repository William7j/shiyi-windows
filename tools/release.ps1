param([Parameter(Mandatory=$true)][string]$OutputRoot,[switch]$Unsigned,[switch]$TestFeed,[string]$TestVersion,
    [string]$Notes="新版统一了阅读记录、设置、教程和练习，保留独立阅读浮窗，新增应用内更新与草稿保护。")
$ErrorActionPreference='Stop'
. "$PSScriptRoot\compiler.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$OutputRoot=[IO.Path]::GetFullPath($OutputRoot)
$version=(Get-Content -Raw -Encoding UTF8 package.json | ConvertFrom-Json).version
if($TestVersion){if(!$TestFeed){throw 'Version override is only for QA'};$version=$TestVersion}
. "$PSScriptRoot\signing.ps1"
$label="拾义独立版-$version-win-x64"
$sourceLabel="拾义独立版-$version-源码"
$program=Join-Path $OutputRoot $label
$bundle=Join-Path $OutputRoot "$label.zip"
$srcZip=Join-Path $OutputRoot "$sourceLabel.zip"
$handbook=Join-Path $OutputRoot '拾义新手教程.html'
$hashes=Join-Path $OutputRoot "拾义独立版-$version-SHA256.txt"
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
foreach($name in @("shiyi-windows-$version-x64.exe","shiyi-windows-$version-x64.zip","shiyi-windows-$version-source.zip","shiyi-guide-zh-CN.html","shiyi-update.json","SHA256SUMS.txt","test-build.flag")){
    if(Test-Path -LiteralPath (Join-Path $OutputRoot $name)){throw "Please use a fresh release directory. Found $name"}
}
foreach ($target in @($program,$bundle,$srcZip,$hashes)) {
    if (Test-Path -LiteralPath $target) {throw "Release output already exists: $target"}
}
$stage=Join-Path $Root ("build\package-" + [guid]::NewGuid().ToString('N'))
$srcDir=Join-Path $stage $sourceLabel
New-Item -ItemType Directory -Path $srcDir -Force | Out-Null
# Source archives should never pick up arbitrary fixtures, logs or local state.
$include=[ordered]@{
    'native'='^(?:[\w-]+\.cs|App\.config|app\.manifest)$'
    'ui'='^[\w-]+\.(?:js|html|css)$'
    'ui\guide'='^(?:\d\d-[a-z]+\.gif|timing\.json)$'
    'ui\icons'='^(?:16|32|48|128)\.png$'
    'tools'='^[\w-]+\.(?:ps1|mjs|nsi)$'
    'updater'='^[\w-]+\.cs$'
    'docs'='^[\w.-]+\.md$'
    'vendor'='^(?:[\w.-]+\.dll|[\w.-]+-(?:LICENSE|NOTICE)\.txt)$'
    'tests'='^[\w.-]+\.(?:cs|py|mjs|html)$'
}
foreach($folder in $include.Keys) {
    $paths=Get-ChildItem -File -LiteralPath (Join-Path $Root $folder) | Where-Object {
        $_.Name -match $include[$folder] -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    }
    foreach($file in $paths){
        $rel=$file.FullName.Substring($Root.Length+1)
        $to=Join-Path $srcDir $rel
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Copy($file.FullName,$to)
    }
}
Copy-Item -LiteralPath 'README.md','package-lock.json','package.json','.gitignore','.gitattributes','LICENSE','NOTICE' -Destination $srcDir
& "$PSScriptRoot\build.ps1" -Destination $program -TestFeed:$TestFeed -TestVersion $TestVersion
if ((Get-Item -LiteralPath "$program\拾义.exe").VersionInfo.FileVersion -ne "$version.0") {throw 'Version mismatch'}
node tools\handbook.mjs "$program\ui" "$stage\拾义新手教程.html"
if ($LASTEXITCODE) {throw 'Standalone tutorial build failed'}
if ((Test-Path -LiteralPath $handbook) -and ((Get-FileHash -LiteralPath $handbook).Hash -ne (Get-FileHash -LiteralPath "$stage\拾义新手教程.html").Hash)) {
    throw 'Standalone tutorial with different content already exists. Use a new folder.'
}
if (!(Test-Path -LiteralPath $handbook)){Copy-Item -LiteralPath "$stage\拾义新手教程.html" -Destination $handbook}
[IO.Compression.ZipFile]::CreateFromDirectory($program,$bundle,[IO.Compression.CompressionLevel]::Optimal,$true,[Text.Encoding]::UTF8)
[IO.Compression.ZipFile]::CreateFromDirectory($srcDir,$srcZip,[IO.Compression.CompressionLevel]::Optimal,$true,[Text.Encoding]::UTF8)
$installer=& "$PSScriptRoot\installer.ps1" -Program $program -OutputRoot $OutputRoot -Version $version -TestFeed:$TestFeed
$portable=Join-Path $OutputRoot "shiyi-windows-$version-x64.zip"
Copy-Item -LiteralPath $bundle -Destination $portable
$assets=@($bundle,$srcZip,$handbook,"$program\拾义.exe",$portable,(Join-Path $OutputRoot "shiyi-windows-$version-x64.exe"))
if(!$Unsigned){
    Write-ShiyiManifest -Version $version -Folder $OutputRoot -Notes $Notes -TestKey:$TestFeed
    $assets+=Join-Path $OutputRoot 'shiyi-update.json'
}
$manifest=foreach($f in $assets) {
    $hash=Get-FileHash -LiteralPath $f -Algorithm SHA256
    $hash.Hash.ToLowerInvariant()+'  '+$hash.Path.Substring($OutputRoot.Length+1)
}
[IO.File]::WriteAllLines($hashes,[string[]]$manifest,[Text.UTF8Encoding]::new($false))
$publicFiles=@("shiyi-windows-$version-x64.exe","shiyi-windows-$version-x64.zip","shiyi-windows-$version-source.zip","shiyi-guide-zh-CN.html")
Copy-Item -LiteralPath $srcZip -Destination (Join-Path $OutputRoot $publicFiles[2])
Copy-Item -LiteralPath $handbook -Destination (Join-Path $OutputRoot $publicFiles[3])
if(!$Unsigned){$publicFiles+="shiyi-update.json"}
$publicFiles | ForEach-Object {
    (Get-FileHash -LiteralPath (Join-Path $OutputRoot $_)).Hash.ToLowerInvariant()+'  '+$_
} | Set-Content -LiteralPath (Join-Path $OutputRoot 'SHA256SUMS.txt') -Encoding utf8NoBOM
if($TestFeed){Set-Content -LiteralPath (Join-Path $OutputRoot 'test-build.flag') -Value 'qa-only'}
Write-Output $manifest
