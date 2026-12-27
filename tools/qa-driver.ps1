$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\compiler.ps1"
$qa = Join-Path $env:TEMP 'Shiyi-UIA-QA'
New-Item -ItemType Directory -Path $qa -Force | Out-Null
Copy-Item -LiteralPath 'vendor\Interop.UIAutomationClient.dll' -Destination $qa -Force
Build-ShiyiBinary -Output "$qa\tray.exe" -Sources 'tests\Tray.cs','native\Windows.cs','native\Preferences.cs' -Console

Build-ShiyiBinary -Output "$qa\probe.exe" -Sources 'tests\Probe.cs' -Console
Build-ShiyiBinary -Output "$qa\accprobe.exe" -Sources 'native\Accessible.cs','tests\AccProbe.cs' -Console
