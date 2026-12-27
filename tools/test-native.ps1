$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\compiler.ps1"
$qa = Join-Path $env:TEMP 'Shiyi-UIA-QA'
New-Item -ItemType Directory -Path $qa -Force | Out-Null
Copy-Item -Path 'vendor\*.dll' -Destination $qa -Force
$cs = @(Get-ChildItem native\*.cs | ForEach-Object FullName) + @('tests\NativeTests.cs')
Build-ShiyiBinary -Output "$qa\native-tests.exe" -Sources $cs -Extra '/main:NativeTests' -Console
& "$qa\native-tests.exe"
if ($LASTEXITCODE) {throw 'Native tests failed.'}
