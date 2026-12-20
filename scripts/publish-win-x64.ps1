# Publishes the self-contained single-file Windows x64 build used by the installer.
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'src\VSMN.App\VSMN.App.csproj'
$outDir = Join-Path $root "artifacts\publish\$Runtime"

if (Test-Path $outDir) { Remove-Item -Recurse -Force $outDir }

& dotnet publish $project `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Native Skia/HarfBuzz symbols and duplicate notices copied by referenced
# projects are not part of the shipped layout.
Get-ChildItem $outDir -Filter '*.pdb' -ErrorAction SilentlyContinue | Remove-Item -Force
Remove-Item (Join-Path $outDir 'LICENSE') -ErrorAction SilentlyContinue
Remove-Item (Join-Path $outDir 'Resources') -Recurse -Force -ErrorAction SilentlyContinue

$exe = Join-Path $outDir 'VSMN.exe'
if (-not (Test-Path $exe)) {
    Write-Error "Publish finished without producing $exe"
    exit 1
}
Write-Host "Published: $exe ($([math]::Round((Get-Item $exe).Length / 1MB, 1)) MB)"
