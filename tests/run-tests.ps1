# Kompilerar och kör enhetstesterna med .NET Frameworks inbyggda csc.exe (Windows).
# Användning: powershell -ExecutionPolicy Bypass -File .\tests\run-tests.ps1 [filter]
$ErrorActionPreference = "Stop"
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out = Join-Path $env:TEMP "HaaleSync.Tests.exe"

& $csc /nologo /target:exe /out:"$out" `
    /r:"$fx\System.Web.Extensions.dll" `
    /r:"$fx\System.Security.dll" `
    /r:"$fx\System.Net.Http.dll" `
    "$root\src\HaaleModels.cs" `
    "$root\src\HaaleDailyAggregator.cs" `
    "$root\src\RoburFormaClient.cs" `
    "$root\src\SyncOrchestrator.cs" `
    "$root\src\RingSelection.cs" `
    "$root\src\AppInfo.cs" `
    "$root\src\RingValueNormalization.cs" `
    "$root\src\BigFrameValidator.cs" `
    "$root\tests\*.cs"
if ($LASTEXITCODE -ne 0) { throw "Kompileringen av testerna misslyckades (kod $LASTEXITCODE)" }

& $out @args
exit $LASTEXITCODE
