param(
    [switch]$Launch
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

Write-Host "==> 1/2 Compilando UI (React + Tailwind)..." -ForegroundColor Cyan
Push-Location (Join-Path $root "src\ui")
try {
    if (-not (Test-Path "node_modules")) {
        bun install
    }
    bun run build
    if ($LASTEXITCODE -ne 0) { throw "UI build failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}

Write-Host "==> 2/2 Compilando Host de escritorio (.NET 10 + WebView2)..." -ForegroundColor Cyan
$distDir = Join-Path $root "dist"
dotnet publish (Join-Path $root "src\host\ConsumeStation.Host.csproj") `
    -c Release `
    -o $distDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "Host publish failed with exit code $LASTEXITCODE" }

$exePath = Join-Path $distDir "ConsumeStation.exe"
Write-Host "==> Listo: $exePath" -ForegroundColor Green

if ($Launch) {
    Write-Host "==> Iniciando Consume Station..." -ForegroundColor Cyan
    Start-Process -FilePath $exePath
}
