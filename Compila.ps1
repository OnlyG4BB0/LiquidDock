# Compila LiquidDock con il compilatore C# incluso in Windows: non serve installare nulla.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:SystemRoot 'Microsoft.NET\FrameworkArm64\v4.0.30319' }
$md = Join-Path $env:SystemRoot 'System32\WinMetadata'
$refs = 'System.Runtime.dll','System.Runtime.WindowsRuntime.dll','System.Runtime.InteropServices.WindowsRuntime.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'System.Numerics.dll','System.Numerics.Vectors.dll' | ForEach-Object { "/r:$fw\$_" } # calcolo vettoriale per il traduttore
$refs += 'Windows.Foundation.winmd','Windows.UI.winmd','Windows.Devices.winmd','Windows.Media.winmd','Windows.ApplicationModel.winmd' | Where-Object { Test-Path "$md\$_" } | ForEach-Object { "/r:$md\$_" }
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /unsafe /codepage:65001 /utf8output /win32manifest:"$root\app.manifest" /win32icon:"$root\icona.ico" /out:"$root\LiquidDock.exe" $refs "$root\src\*.cs"
exit $LASTEXITCODE
