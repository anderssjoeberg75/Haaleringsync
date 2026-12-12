#!/usr/bin/env bash
# Kompilerar och kör enhetstesterna med Mono (Linux/macOS). På Windows: tests\run-tests.ps1
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
out="${TMPDIR:-/tmp}/HaaleSync.Tests.exe"
mcs -langversion:5 -nologo -target:exe -out:"$out" \
    -r:System.Web.Extensions.dll -r:System.Security.dll -r:System.Net.Http.dll \
    "$root/src/HaaleModels.cs" "$root/src/HaaleDailyAggregator.cs" "$root/src/RoburFormaClient.cs" "$root/src/SyncOrchestrator.cs" "$root/src/RingSelection.cs" "$root/src/AppInfo.cs" "$root/src/RingValueNormalization.cs" "$root/src/BigFrameValidator.cs" \
    "$root"/tests/*.cs
mono "$out" "$@"
