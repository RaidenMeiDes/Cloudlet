param(
    [switch]$SelfContained,
    [switch]$Zip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "==> [1/2] Building Cloudlet UI (React + Vite)..." -ForegroundColor Cyan
Push-Location (Join-Path $root "src\AuraIsland.UI")
try {
    pnpm install --frozen-lockfile
    if ($LASTEXITCODE -ne 0) { pnpm install }
    pnpm build
    if ($LASTEXITCODE -ne 0) { throw "UI build failed." }
} finally {
    Pop-Location
}

Write-Host "==> [2/2] Publishing Cloudlet Host (.NET 8 WPF)..." -ForegroundColor Cyan
$csproj = Join-Path $root "src\AuraIsland.Host\AuraIsland.Host.csproj"
$outDir = if ($SelfContained) { Join-Path $root "dist\Cloudlet-standalone" } else { Join-Path $root "dist\Cloudlet" }

if (Test-Path $outDir) {
    Remove-Item $outDir -Recurse -Force
}

$publishArgs = @("publish", $csproj, "-c", "Release", "-o", $outDir)
if ($SelfContained) {
    $publishArgs += @("-r", "win-x64", "--self-contained", "true")
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "Host publish failed." }

if ($Zip) {
    $zipName = if ($SelfContained) { "Cloudlet-win-x64-standalone.zip" } else { "Cloudlet-win-x64-portable.zip" }
    $zipPath = Join-Path $root "dist\$zipName"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path "$outDir\*" -DestinationPath $zipPath
    Write-Host "==> Created archive: $zipPath" -ForegroundColor Green
}

Write-Host "==> Done! Output: $outDir\Cloudlet.exe" -ForegroundColor Green
