param(
    [string]$Version = "0.9.0",
    [string]$ProjectPath = (Resolve-Path "$PSScriptRoot\..").Path
)

$ErrorActionPreference = "Stop"

$releaseDir = Join-Path $ProjectPath "Builds\Release"
$exePath = Join-Path $releaseDir "BluffHouse.exe"
if (-not (Test-Path $exePath)) {
    throw "[PackageRelease] Release executable not found: $exePath. Run Tools/BuildRelease.ps1 first."
}

$forbidden = Get-ChildItem -Path $releaseDir -Directory -ErrorAction SilentlyContinue | Where-Object {
    $_.Name -like "*_ButDontShipItWithYourGame" -or $_.Name -like "*_DoNotShip"
}
$steamAppId = Join-Path $releaseDir "steam_appid.txt"
if (Test-Path $steamAppId) {
    throw "[PackageRelease] steam_appid.txt must never ship in a release zip: $steamAppId"
}

if ($forbidden) {
    throw "[PackageRelease] Found uncleaned DoNotShip folders in ${releaseDir}: $(($forbidden.Name) -join ', ')"
}

$zipPath = Join-Path $ProjectPath ("Builds\BluffHouse_v{0}_win64.zip" -f $Version)
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }

Write-Host "[PackageRelease] Packaging $releaseDir -> $zipPath ..."
Compress-Archive -Path "$releaseDir\*" -DestinationPath $zipPath -CompressionLevel Optimal

$zipInfo = Get-Item $zipPath
$sizeMB = [math]::Round($zipInfo.Length / 1MB, 2)
$hash = Get-FileHash -Path $zipPath -Algorithm SHA256

Write-Host "[PackageRelease] Zip Path:   $($zipInfo.FullName)"
Write-Host "[PackageRelease] Zip Size:   $($zipInfo.Length) bytes ($sizeMB MB)"
Write-Host "[PackageRelease] SHA256:     $($hash.Hash)"
