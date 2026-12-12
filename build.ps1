$ErrorActionPreference = "Stop"
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$winmd = "$env:SystemRoot\System32\WinMetadata"
$fx = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not (Test-Path $csc)) {
    throw "Hittade inte .NET Framework csc.exe vid $csc"
}

$legacyGui = Join-Path $root "HaaleSyncGui.exe"
if (Test-Path $legacyGui) {
    Remove-Item $legacyGui -Force
}

Write-Host "Kompilerar HaaleSync.exe (GUI)..."
& $csc /nologo /optimize+ /target:winexe /out:"$root\HaaleSync.exe" `
    /r:"$fx\System.Runtime.dll" `
    /r:"$fx\System.Runtime.WindowsRuntime.dll" `
    /r:"$fx\System.Runtime.InteropServices.WindowsRuntime.dll" `
    /r:"$fx\System.Windows.Forms.dll" `
    /r:"$fx\System.Drawing.dll" `
    /r:"$fx\System.Security.dll" `
    /r:"$fx\System.Web.Extensions.dll" `
    /r:"$fx\System.Net.Http.dll" `
    /r:"$winmd\Windows.Devices.winmd" `
    /r:"$winmd\Windows.Foundation.winmd" `
    /r:"$winmd\Windows.Storage.winmd" `
    "$root\src\HaaleModels.cs" `
    "$root\src\HaaleDailyAggregator.cs" `
    "$root\src\RoburFormaClient.cs" `
    "$root\src\SyncOrchestrator.cs" `
    "$root\src\RingSelection.cs" `
    "$root\src\AppInfo.cs" `
    "$root\src\RingValueNormalization.cs" `
    "$root\src\BigFrameValidator.cs" `
    "$root\src\HaaleSync.cs" `
    "$root\src\HaaleSyncGui.cs"

if ($LASTEXITCODE -ne 0) {
    throw "Kompileringen av HaaleSync.exe misslyckades (kod $LASTEXITCODE)"
}

Write-Host "Klart! Byggde $root\HaaleSync.exe"
