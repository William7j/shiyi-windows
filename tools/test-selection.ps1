$ErrorActionPreference='Stop'
. "$PSScriptRoot\compiler.ps1"
$qa = Join-Path $env:TEMP 'Shiyi-UIA-QA'
New-Item -ItemType Directory -Path $qa -Force | Out-Null
Copy-Item -LiteralPath 'vendor\Interop.UIAutomationClient.dll' -Destination $qa -Force
Build-ShiyiBinary -Output "$qa\read.exe" -Sources 'native\Windows.cs','native\Accessible.cs','native\ChatSelection.cs','native\ChatHighlight.cs','native\Selection.cs','tests\ReadSelection.cs' -Console
python -X utf8 tests\selections.py @args
if ($LASTEXITCODE) {throw 'UIA tests failed.'}
