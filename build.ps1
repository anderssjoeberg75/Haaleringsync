$ErrorActionPreference = "Stop"
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$winmd = "$env:SystemRoot\System32\WinMetadata"
$fx = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not (Test-Path $csc)) {
    throw "Hittade inte .NET Framework csc.exe vid $csc"
}

Write-Host "Kompilerar HaaleSync.exe..."
& $csc /nologo /optimize+ /target:exe /out:"$root\HaaleSync.exe" `
    /r:"$fx\System.Runtime.dll" `
    /r:"$fx\System.Runtime.WindowsRuntime.dll" `
    /r:"$fx\System.Runtime.InteropServices.WindowsRuntime.dll" `
    /r:"$fx\System.Web.Extensions.dll" `
    /r:"$winmd\Windows.Devices.winmd" `
    /r:"$winmd\Windows.Foundation.winmd" `
    /r:"$winmd\Windows.Storage.winmd" `
    "$root\src\HaaleModels.cs" `
    "$root\src\HaaleRingScan.cs" `
    "$root\src\HaaleSync.cs"

if ($LASTEXITCODE -ne 0) {
    throw "Kompileringen av HaaleSync.exe misslyckades (kod $LASTEXITCODE)"
}

Write-Host "Klart! Byggde $root\HaaleSync.exe"

Write-Host "Kompilerar HaaleSyncGui.exe..."
& $csc /nologo /optimize+ /target:winexe /out:"$root\HaaleSyncGui.exe" `
    /r:"$fx\System.Windows.Forms.dll" `
    /r:"$fx\System.Drawing.dll" `
    /r:"$fx\System.Security.dll" `
    /r:"$fx\System.Web.Extensions.dll" `
    /r:"$fx\System.Net.Http.dll" `
    "$root\src\HaaleModels.cs" `
    "$root\src\HaaleDailyAggregator.cs" `
    "$root\src\RoburFormaClient.cs" `
    "$root\src\HaaleRingScan.cs" `
    "$root\src\HaaleSyncGui.cs"

if ($LASTEXITCODE -ne 0) {
    throw "Kompileringen av HaaleSyncGui.exe misslyckades (kod $LASTEXITCODE)"
}

Write-Host "Klart! Byggde $root\HaaleSyncGui.exe"
