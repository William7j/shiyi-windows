param(
    [string]$Destination = '',
    [switch]$Draft
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\compiler.ps1"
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
Build-ShiyiBinary -Output $exe -Sources $sourceFiles -Extra '/win32icon:build\shiyi.ico'
Copy-Item -Path 'vendor\*.dll','vendor\*.txt' -Destination $Destination -Force
Copy-Item -LiteralPath 'native\App.config' -Destination "$exe.config" -Force
Copy-Item -LiteralPath 'LICENSE','NOTICE' -Destination $Destination -Force
$manual = [IO.File]::ReadAllText("$Root\docs\使用说明.md").Replace('../ui/guide/', 'ui/guide/')
[IO.File]::WriteAllText("$Destination\使用说明.md", $manual, [Text.UTF8Encoding]::new($false))
Write-Output "Built $exe"
