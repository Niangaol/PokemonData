# PokemonDex one-shot test pipeline (L1 build -> L5 E2E).
# PowerShell 5.1 compatible; ASCII output only (no BOM issues).
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File tests\run_all.ps1
#   powershell -ExecutionPolicy Bypass -File tests\run_all.ps1 -SkipE2E
#
param(
    [switch]$SkipFrontend,
    [switch]$SkipSmoke,
    [switch]$SkipE2E
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

# dotnet path convention (same as tools/publish.ps1): LOCALAPPDATA SDK first
# (the dotnet on PATH may be runtime-only without SDK).
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

$script:failed = @()

function Step($name) { Write-Host "`n======== $name ========" -ForegroundColor Cyan }

function ExpectZero($stepName) {
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[FAIL] $stepName (exit $LASTEXITCODE)" -ForegroundColor Red
        $script:failed += $stepName
    } else {
        Write-Host "[OK] $stepName" -ForegroundColor Green
    }
}

# ---------------- L1: build ----------------
Step 'L1 .NET build'
& $dotnet build "$repo\PokemonDex.sln" -c Debug --nologo -v q | Out-Null
ExpectZero 'dotnet build'

# ---------------- L2: core unit tests ----------------
Step 'L2 Core unit tests (import/sync/repository/store/AI/resilience)'
& $dotnet test "$repo\src\PokemonDex.Core.Tests\PokemonDex.Core.Tests.csproj" -c Debug --nologo -v q
ExpectZero 'dotnet test Core.Tests'

# ---------------- L3+L4: damage-calc unit + API integration ----------------
Step 'L3/L4 Web tests (damage calc + in-memory API integration)'
& $dotnet test "$repo\src\PokemonDex.Web.Tests\PokemonDex.Web.Tests.csproj" -c Debug --nologo -v q
ExpectZero 'dotnet test Web.Tests'

# ---------------- L1: frontend build ----------------
$needFrontend = -not $SkipFrontend
$needSmoke = -not $SkipSmoke
$needE2E = -not $SkipE2E

if ($needFrontend) {
    Step 'L1 frontend build (vite)'
    Push-Location "$repo\web-frontend"
    npm run build
    Pop-Location
    ExpectZero 'npm run build'
}

# ---------------- L5: smoke + UI E2E (shared backend) ----------------
$pidfile = Join-Path $env:TEMP 'pokemondex-run-backend.pid'
$tmpfile = Join-Path $env:TEMP 'pokemondex-run-backend.tmpdir'
$backendStarted = $false

if ($needSmoke -or $needE2E) {
    Step 'L5 real-process tests'
    if ($needE2E) {
        # start one shared backend for both smoke(attached) and E2E
        python "$repo\tests\start_backend.py" $pidfile $tmpfile
        if ($LASTEXITCODE -eq 2) {
            Write-Host "[SKIP] port 5000 already in use - assuming a backend is already running" -ForegroundColor Yellow
        } elseif ($LASTEXITCODE -ne 0) {
            $script:failed += 'start_backend'
            Write-Host "[FAIL] start_backend (exit $LASTEXITCODE)" -ForegroundColor Red
        } else {
            $backendStarted = $true
        }
    }

    if ($needSmoke) {
        $smokeArgs = @("$repo\tests\smoke_api.py")
        if ($backendStarted) { $smokeArgs += '--attached' }
        python @smokeArgs
        ExpectZero 'smoke_api'
    }

    if ($needE2E -and ($backendStarted -or (Test-Path $pidfile))) {
        node "$repo\tests\e2e_ui.js"
        ExpectZero 'e2e_ui'
    }

    if ($backendStarted) {
        $backendPid = (Get-Content $pidfile -ErrorAction SilentlyContinue)
        if ($backendPid) {
            taskkill /PID $backendPid /T /F 2>$null | Out-Null
        }
        $tmpdir = (Get-Content $tmpfile -ErrorAction SilentlyContinue)
        if ($tmpdir -and (Test-Path $tmpdir)) { Remove-Item -Recurse -Force $tmpdir -ErrorAction SilentlyContinue }
        Remove-Item $pidfile, $tmpfile -ErrorAction SilentlyContinue
    }
}

# ---------------- summary ----------------
Write-Host "`n======== SUMMARY ========" -ForegroundColor Cyan
if ($script:failed.Count -gt 0) {
    Write-Host ("FAILED: " + ($script:failed -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host 'ALL GREEN' -ForegroundColor Green
exit 0
