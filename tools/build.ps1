param(
    [string]$Destination = '',
    [switch]$Draft,
    [switch]$TestFeed,
    [string]$TestVersion
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\compiler.ps1"
$version=(Get-Content package.json -Raw|ConvertFrom-Json).version
if($version -notmatch '^\d+\.\d+\.\d+$' -or ([xml](Get-Content native\app.manifest -Raw)).assembly.assemblyIdentity.version -ne "$version.0" -or (Get-Content package-lock.json -Raw|ConvertFrom-Json -AsHashtable).version -ne $version){
    throw 'Expected the same version in package.json, package-lock.json and app.manifest.'
}
if($TestVersion -and !$TestFeed){throw 'TestVersion requires TestFeed'}
if (!$Destination) { $Destination = Join-Path $Root 'build\app' }
$Destination = [IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
if (!(Test-Path -LiteralPath 'node_modules\esbuild\package.json')) {
    npm.cmd ci --no-audit --no-fund
    if ($LASTEXITCODE) {throw 'npm ci failed'}
}
if ($Draft) {
    node tools\build-ui.mjs "$Destination\ui" --draft
} else {
    node tools\build-ui.mjs "$Destination\ui"
}
if ($LASTEXITCODE) {throw 'UI build failed'}
$exe = Join-Path $Destination '拾义.exe'
$sourceFiles = (Get-ChildItem -Path native\*.cs | Sort-Object Name | ForEach-Object FullName)
$key='native\ReleaseKey.cs'
$flags=@('/win32icon:build\shiyi.ico','/nowarn:0649')
if ($TestFeed) {
    . "$PSScriptRoot\signing.ps1"
    (Open-ShiyiSigningKey -Initialize -TestKey).Dispose()
    $key='build\qa-public.cs'
    $sourceFiles=@($sourceFiles | Where-Object {[IO.Path]::GetFileName($_) -ne 'ReleaseKey.cs'})+@($key)
    $flags+='/define:SHIYI_TEST_FEED'
    if($TestVersion){
        if($TestVersion -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid test version'}
        $version=(Get-Content package.json -Raw|ConvertFrom-Json).version
        $revision="build\qa-desktop-$TestVersion.cs"
        (Get-Content native\Desktop.cs -Raw).Replace("$version.0","$TestVersion.0")|Set-Content $revision -Encoding utf8NoBOM
        $sourceFiles=@($sourceFiles|Where-Object {[IO.Path]::GetFileName($_) -ne 'Desktop.cs'})+@($revision)
    }
}
Build-ShiyiBinary -Output $exe -Sources $sourceFiles -Extra $flags
Build-ShiyiBinary -Output "$Destination\Shiyi.Update.exe" -Sources @("updater\Worker.cs","native\ReleaseInfo.cs",$key) -Extra ($flags + @("/r:$Framework\System.IO.Compression.FileSystem.dll"))
Copy-Item -Path 'vendor\*.dll','vendor\*.txt' -Destination $Destination -Force
Copy-Item -LiteralPath 'native\App.config' -Destination "$exe.config" -Force
Copy-Item -LiteralPath 'LICENSE','NOTICE' -Destination $Destination -Force
$manual = [IO.File]::ReadAllText("$Root\docs\使用说明.md").Replace('../ui/guide/', 'ui/guide/')
[IO.File]::WriteAllText("$Destination\使用说明.md", $manual, [Text.UTF8Encoding]::new($false))
$owned=Get-ChildItem -LiteralPath $Destination -File -Recurse | ForEach-Object {$_.FullName.Substring($Destination.Length+1)} | Where-Object {$_ -notin @('files.lst','Uninstall.exe','installed.flag')} | Sort-Object
$owned | Set-Content -LiteralPath "$Destination\files.lst" -Encoding utf8NoBOM
Write-Output "Built $exe"
