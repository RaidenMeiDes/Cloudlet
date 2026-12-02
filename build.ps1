param(
    [switch]$SelfContained,
    [switch]$Zip,
    [switch]$SkipUi,
    [switch]$CI
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$isCi = $CI -or ($env:CI -eq "true") -or ($env:CI -eq "1")

if (-not $SkipUi) {
    Write-Host "==> [1/2] Building Cloudlet UI (React + Vite)..." -ForegroundColor Cyan
    Push-Location (Join-Path $root "src\AuraIsland.UI")
    try {
        pnpm install --frozen-lockfile
        if ($LASTEXITCODE -ne 0) {
            if ($isCi) { throw "pnpm install --frozen-lockfile failed in CI." }
            pnpm install
            if ($LASTEXITCODE -ne 0) { throw "pnpm install failed." }
        }
        pnpm exec tsc --noEmit
        if ($LASTEXITCODE -ne 0) { throw "UI typecheck failed." }
        pnpm build
        if ($LASTEXITCODE -ne 0) { throw "UI build failed." }
    } finally {
        Pop-Location
    }
} else {
    Write-Host "==> [1/2] Skipping UI build (-SkipUi)." -ForegroundColor Yellow
}

Write-Host "==> [2/2] Publishing Cloudlet Host (.NET 8 WPF, win-x64)..." -ForegroundColor Cyan
$csproj = Join-Path $root "src\AuraIsland.Host\AuraIsland.Host.csproj"
$outDir = if ($SelfContained) { Join-Path $root "dist\Cloudlet-standalone" } else { Join-Path $root "dist\Cloudlet" }

if (Test-Path $outDir) {
    Remove-Item $outDir -Recurse -Force
}

$selfContainedFlag = if ($SelfContained) { "true" } else { "false" }
$publishArgs = @("publish", $csproj, "-c", "Release", "-r", "win-x64", "--self-contained", $selfContainedFlag, "-o", $outDir)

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
