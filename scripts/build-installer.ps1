# One-shot release pipeline:
#   1. dotnet publish self-contained single-file win-x64 build
#   2. compile installer\VSMN.iss with Inno Setup 7
param(
    [string]$Runtime = 'win-x64',
    [string]$IsccPath = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

& (Join-Path $PSScriptRoot 'publish-win-x64.ps1') -Runtime $Runtime
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $IsccPath) {
    $candidates = @(
        'C:\Program Files\Inno Setup 7\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 7\ISCC.exe'
    )
    $IsccPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $IsccPath) {
        $cmd = Get-Command iscc.exe -ErrorAction SilentlyContinue
        if ($cmd) { $IsccPath = $cmd.Source }
    }
}
if (-not $IsccPath -or -not (Test-Path $IsccPath)) {
    Write-Error 'ISCC.exe (Inno Setup 7) was not found. Install Inno Setup 7 or pass -IsccPath.'
    exit 1
}

$publishDir = Join-Path $root "artifacts\publish\$Runtime"
$outDir = Join-Path $root 'installer\Output'
New-Item -ItemType Directory -Force $outDir | Out-Null
Get-ChildItem $outDir -Filter 'VSMN_Setup_*.exe' -ErrorAction SilentlyContinue | Remove-Item -Force
$iss = Join-Path $root 'installer\VSMN.iss'

# ISCC may print harmless warnings on stderr; Windows PowerShell 5.1 would turn
# those into terminating errors under ErrorActionPreference=Stop.
$previousPreference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $IsccPath "/DBuildDir=$publishDir" "/O$outDir" $iss
$isccExit = $LASTEXITCODE
$ErrorActionPreference = $previousPreference
if ($isccExit -ne 0) { exit $isccExit }

Get-ChildItem $outDir -Filter 'VSMN_Setup_*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1 |
    ForEach-Object { Write-Host "Installer: $($_.FullName) ($([math]::Round($_.Length / 1MB, 1)) MB)" }
