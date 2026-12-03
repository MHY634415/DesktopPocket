$ErrorActionPreference = "Stop"
$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if (-not (Test-Path $msbuild)) {
    Write-Error "MSBuild not found at $msbuild"
    exit 1
}

& $msbuild "$PSScriptRoot\DesktopPocket.csproj" /p:Configuration=Release /t:Rebuild /v:minimal
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$releaseExe = Join-Path $PSScriptRoot "bin\Release\DesktopPocket.exe"
$distDir = Join-Path $PSScriptRoot "dist"
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}
Copy-Item -Path $releaseExe -Destination (Join-Path $distDir "DesktopPocket.exe") -Force

Write-Host "Build succeeded: $releaseExe" -ForegroundColor Green
Write-Host "Dist updated: $(Join-Path $distDir 'DesktopPocket.exe')" -ForegroundColor Green
